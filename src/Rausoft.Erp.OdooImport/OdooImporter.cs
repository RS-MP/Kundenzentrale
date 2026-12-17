using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.OdooImport;

/// <summary>
/// Importiert Kunden, Ansprechpartner, Adressen und Partner aus Odoo (res.partner).
/// Idempotent: Datensätze werden über die OdooId wiedererkannt und aktualisiert,
/// der Import kann während des Parallelbetriebs beliebig oft laufen.
///
/// Zuordnungsregeln (abgestimmt 2026-08-13):
/// - Eigener Kunde ist nur eine eigenständige Firma. Was Odoo als Unternehmen meldet, aber unter
///   einer Firma hängt und keine eigene Kundennummer führt (Rechnungsadresse mit USt-ID), wird
///   Adresse bzw. Ansprechpartner dieses Kunden; steht eine Nummer an mehreren eigenständigen
///   Firmen, bekommt eine sie ohne Anhang (<see cref="OdooKundenRegeln"/>, 08.12.2026).
/// - Kundennummer: x_studio_kundenr ist maßgeblich; ohne KundenNr gilt die Odoo-ID
///   (bei Kollision mit einer echten KundenNr mit Präfix "O") als vorläufige Nummer.
///   Seit 30.11.2026 vergibt die Kundenzentrale die echte Nummer und trägt sie in Odoo
///   zurück (<see cref="Kundennummern"/>); der Import nimmt die Markierung „noch nicht
///   in Odoo“ weg, sobald Odoo dieselbe Nummer führt.
/// - Namen: x_studio_vorname/x_studio_nachname; Fallback: letztes Wort des
///   Namensfelds = Nachname, Rest = Vorname.
/// - Anrede: x_studio_anrede (Mr./Ms.), Fallback x_title_custom (Mister/Madam/Frau).
/// - Betriebsart: x_studio_hosting (Shared Cloud/Private Cloud/OnPrem).
/// - Partner: x_studio_vertriebspartner; CSB = Tipp-Provision 15 %,
///   Finesolutions = Rechnungsempfänger, "Finesolutions-Direktkunde" = nur vermittelt.
/// - Rechnungs-E-Mail (x_studio_e_mail_rechnungen): Rolle Rechnungsempfang am
///   passenden Ansprechpartner, sonst eigener Sammel-Ansprechpartner.
/// - Ansprechpartner lassen sich seit 30.11.2026 in der Kundenakte anlegen und ändern
///   (<see cref="AnsprechpartnerRegeln"/>): Was hier geändert wurde und noch nicht in Odoo
///   steht, überschreibt der Import nicht; Titel, Mobilnummer, Notiz und die Rolle „Vertrag“
///   fasst er nie an. Hier angelegte Personen werden über E-Mail-Adresse bzw. Namen mit dem
///   Odoo-Kontakt verknüpft statt doppelt angelegt.
/// </summary>
public class OdooImporter(OdooClient odoo, bool dryRun, string? verbindung = null, TextWriter? ausgabe = null)
{
    private const int BatchGroesse = 1000;

    /// <summary>Bericht: Konsole, oder der Puffer der Administration (Probelauf).</summary>
    private readonly TextWriter _aus = ausgabe ?? Console.Out;

    private readonly Dictionary<int, string> _laender = [];
    private readonly Statistik _stat = new();

    public async Task AusfuehrenAsync()
    {
        _aus.WriteLine(dryRun
            ? "=== ODOO-IMPORT (DRY-RUN — es wird nichts gespeichert) ==="
            : "=== ODOO-IMPORT ===");

        var verbindungsZeichenfolge = ImportUmgebung.Verbindung(verbindung);
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseSqlServer(verbindungsZeichenfolge).Options;
        await using var db = new ErpDbContext(options);

        await LadeLaenderAsync();
        var firmen = await LadeAlleAsync(
            [new object[] { "is_company", "=", true }],
            ["id", "name", "active", "parent_id", "type", "x_studio_kundenr", "email", "phone", "street", "street2", "zip", "city",
             "country_id", "vat", "lang", "x_studio_hosting", "x_studio_vertriebspartner",
             "x_studio_e_mail_rechnungen", "x_studio_blocked", "x_studio_wartung",
             "x_studio_hauptansprechpartner", "x_studio_technischer_ansprechpartner"]);
        // Auch als „Unternehmen“ gemeldete Kontakte unter einer Firma (Rechnungsadresse mit USt-ID):
        // Sie werden unten wie Personen und Adressen des Kunden behandelt (OdooKundenRegeln).
        var personen = await LadeAlleAsync(
            ["|", new object[] { "is_company", "=", false }, new object[] { "parent_id", "!=", false }],
            ["id", "parent_id", "type", "street", "street2", "zip", "city", "country_id",
             .. AnsprechpartnerOdoo.LeseFelder]);
        _aus.WriteLine($"Geladen aus Odoo: {firmen.Count} Firmen, {personen.Count} Personen/Adresskinder");

        // Bestehende Datensätze für Upsert einlesen
        var kunden = await db.Kunden.Include(k => k.Ansprechpartner).Include(k => k.Adressen)
            .ToListAsync();
        var kundenNachOdooId = kunden.Where(k => k.OdooId is not null)
            .ToDictionary(k => k.OdooId!.Value);
        var partnerNachName = await db.Partner.ToDictionaryAsync(p => p.Name, StringComparer.OrdinalIgnoreCase);
        // Für die automatische Kündigungs-Erkennung (Odoo-Prozess: Kündigung = Wartungs-Haken raus)
        var kundenMitLaufendemAbo = (await db.Abos
                .Where(a => a.Status == Domain.Subscriptions.AboStatus.Laufend)
                .Select(a => a.KundeId).Distinct().ToListAsync())
            .ToHashSet();
        // Anhänge bleiben außen vor: für sie gilt der Status des Hauptvertrags, eine
        // Kündigung nur am Anhang wäre in der Oberfläche unsichtbar. Bezeichnung und
        // Zuordnung (Handpflege) fasst der Import nie an.
        var aktiveBestandsVertraege = (await db.Vertraege
                .Where(v => v.Status == Domain.Contracts.VertragsStatus.Aktiv
                    && v.HauptvertragId == null
                    && v.Notiz != null && v.Notiz.StartsWith("Bestandsimport")
                    // nur Kundenverträge — Partnerverträge haben keinen Kunden
                    && v.KundeId != null)
                .ToListAsync())
            .GroupBy(v => v.KundeId!.Value)
            .ToDictionary(g => g.Key, g => g.ToList());
        var vertraegeGekuendigt = 0;
        var vergebeneNummern = kunden.Select(k => k.Kundennummer).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // 0) Eigener Kunde oder Unterkontakt? Was Odoo als „Unternehmen“ meldet, aber unter einer
        //    Firma hängt und keine eigene Kundennummer führt, gehört zu deren Kunden.
        var firmaNachId = firmen.ToDictionary(f => f.GetProperty("id").GetInt32());
        var elternVon = new Dictionary<int, int>();
        foreach (var kontakt in firmen.Concat(personen))
        {
            if (Many2OneId(kontakt, "parent_id") is { } eltern)
                elternVon[kontakt.GetProperty("id").GetInt32()] = eltern;
        }
        var kandidaten = firmen
            .Where(f => OdooKundenRegeln.IstUnterkontakt(
                Many2OneId(f, "parent_id"), Text(f, "x_studio_kundenr"),
                Many2OneId(f, "parent_id") is { } eltern && firmaNachId.TryGetValue(eltern, out var elternFirma)
                    ? Text(elternFirma, "x_studio_kundenr") : null))
            .Select(f => f.GetProperty("id").GetInt32())
            .ToHashSet();
        // Odoo-ID des Unterkontakts → Odoo-ID der eigenständigen Firma darüber
        var unterkontaktVon = new Dictionary<int, int>();
        foreach (var id in kandidaten)
        {
            var aktuell = id;
            for (var stufe = 0; stufe < 10 && elternVon.TryGetValue(aktuell, out aktuell); stufe++)
            {
                if (firmaNachId.ContainsKey(aktuell) && !kandidaten.Contains(aktuell))
                {
                    unterkontaktVon[id] = aktuell;
                    break;
                }
            }
        }

        // Unterkontakte, die frühere Importe als eigenen Kunden angelegt haben: Leere gehen ins
        // Archiv (Notiz sagt, wozu sie gehören). Hängt hier schon etwas an ihnen, bleiben sie Kunde.
        var huellen = new List<(Kunde Kunde, int OdooId)>();
        var bisherKunden = unterkontaktVon.Keys
            .Where(id => kundenNachOdooId.TryGetValue(id, out var k) && !OdooKundenRegeln.IstAufgeraeumt(k.ArchiviertAm, k.Notiz))
            .ToList();
        var mitDaten = await KundenMitDatenAsync(db, bisherKunden.Select(id => kundenNachOdooId[id].Id).ToList());
        foreach (var id in bisherKunden)
        {
            var bisher = kundenNachOdooId[id];
            var leer = !mitDaten.Contains(bisher.Id)
                && string.IsNullOrWhiteSpace(bisher.Notiz) && bisher.Merkmale is null && bisher.Individualentwicklung is null
                && bisher.ServerId is null && bisher.KundennummerVergebenAm is null
                && bisher.Ansprechpartner.All(AnsprechpartnerRegeln.IstSammelRechnungsempfang)
                && bisher.Adressen.All(a => a.OdooId is null);
            if (leer)
            {
                huellen.Add((bisher, id));
            }
            else
            {
                unterkontaktVon.Remove(id);
                _stat.UnterkontakteBleibenKunde++;
                _stat.Warnungen.Add($"Kunde '{bisher.Kundennummer} {bisher.Firmenname}' (Odoo-Id {id}) hängt in Odoo unter einer anderen Firma, " +
                                    "hat in der Kundenzentrale aber eigene Daten — bleibt eigener Kunde, bitte klären.");
            }
        }
        var eigeneFirmen = firmen.Where(f => !unterkontaktVon.ContainsKey(f.GetProperty("id").GetInt32())).ToList();

        // 1) Partner aus x_studio_vertriebspartner
        foreach (var firma in eigeneFirmen)
        {
            var partnerName = NormalisierterPartnerName(Many2OneLabel(firma, "x_studio_vertriebspartner"));
            if (partnerName is null || partnerNachName.ContainsKey(partnerName))
                continue;

            var partner = new Partner
            {
                Name = partnerName,
                Provisionsmodell = partnerName.Equals("Finesolutions", StringComparison.OrdinalIgnoreCase)
                    ? Provisionsmodell.Vertriebspartner
                    : Provisionsmodell.TippProvision,
                ProvisionProzent = partnerName.Equals("CSB", StringComparison.OrdinalIgnoreCase) ? 15m : null,
            };
            partnerNachName[partnerName] = partner;
            db.Partner.Add(partner);
            _stat.PartnerNeu++;
        }

        // Alle KundenNr sammeln, um Kollisionen mit Odoo-ID-Fallbacks zu erkennen
        var echteKundenNummern = eigeneFirmen
            .Select(f => Text(f, "x_studio_kundenr"))
            .Where(n => n is not null)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Kundennummern, die in Odoo an mehreren eigenständigen Firmen stehen: Eine bekommt die Nummer
        // ohne Anhang (OdooKundenRegeln.Inhaber), die anderen „Nummer-OdooId“. Ist die Dublette in Odoo
        // bereinigt, zieht dieser Lauf die Nummer ohne Anhang nach.
        var kundeNachNummer = kunden.ToDictionary(k => k.Kundennummer, StringComparer.OrdinalIgnoreCase);
        var inhaberNachNummer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var gruppe in eigeneFirmen
                     .Where(f => Text(f, "x_studio_kundenr") is not null)
                     .GroupBy(f => Text(f, "x_studio_kundenr")!, StringComparer.OrdinalIgnoreCase))
        {
            var nr = gruppe.Key;
            var traeger = gruppe.Select(f =>
            {
                var id = f.GetProperty("id").GetInt32();
                return new OdooNummernTraeger(id, f.GetProperty("active").GetBoolean(),
                    kundenNachOdooId.TryGetValue(id, out var k) && k.Kundennummer.Equals(nr, StringComparison.OrdinalIgnoreCase));
            }).ToList();
            var inhaberId = OdooKundenRegeln.Inhaber(traeger);
            inhaberNachNummer[nr] = inhaberId;
            kundenNachOdooId.TryGetValue(inhaberId, out var inhaber);
            var inhaberWartet = inhaber is null || Kundennummern.DublettenBasis(inhaber.Kundennummer, inhaberId) is not null;

            // Wer die Nummer trägt, sie in Odoo aber nicht mehr führt oder dort archiviert ist, gibt sie ab.
            // Hier vergebene Nummern und Kunden ohne Odoo-Kontakt bleiben unangetastet.
            if (inhaberWartet && kundeNachNummer.TryGetValue(nr, out var halter)
                && halter.OdooId is { } halterId && halterId != inhaberId
                && halter.KundennummerVergebenAm is null
                && firmaNachId.ContainsKey(halterId) && !unterkontaktVon.ContainsKey(halterId))
            {
                if (traeger.Any(t => t.OdooId == halterId))
                    NummerSetzen(halter, Kundennummern.MitAnhang(nr, halterId),
                        $"in Odoo doppelt vergeben; ohne Anhang trägt sie „{Text(firmaNachId[inhaberId], "name")}“");
                else if (VorlaeufigeNummer(halterId) is { } vorlaeufig)
                    NummerSetzen(halter, vorlaeufig, "in Odoo steht die Nummer nicht mehr an diesem Kontakt");
            }

            if (inhaber is not null && inhaberWartet && !kundeNachNummer.ContainsKey(nr))
                NummerSetzen(inhaber, nr, traeger.Count > 1
                    ? "die andere Firma mit dieser Nummer ist in Odoo archiviert"
                    : "in Odoo nicht mehr doppelt vergeben");

            // Übrige Träger, deren Anhang noch zur alten Nummer gehört
            foreach (var t in traeger.Where(t => t.OdooId != inhaberId))
            {
                if (kundenNachOdooId.TryGetValue(t.OdooId, out var k)
                    && Kundennummern.DublettenBasis(k.Kundennummer, t.OdooId) is { } basis
                    && !basis.Equals(nr, StringComparison.OrdinalIgnoreCase)
                    && !kundeNachNummer.ContainsKey(Kundennummern.MitAnhang(nr, t.OdooId)))
                    NummerSetzen(k, Kundennummern.MitAnhang(nr, t.OdooId), "Kundennummer in Odoo geändert, dort weiterhin doppelt vergeben");
            }
        }

        // 2) Kunden
        var kundenNachOdoo = new Dictionary<int, Kunde>();
        foreach (var firma in eigeneFirmen)
        {
            var odooId = firma.GetProperty("id").GetInt32();
            var istNeu = !kundenNachOdooId.TryGetValue(odooId, out var kunde);
            if (istNeu)
            {
                kunde = new Kunde { Kundennummer = "", Firmenname = "", OdooId = odooId };
                db.Kunden.Add(kunde);
                _stat.KundenNeu++;

                var kundenNr = Text(firma, "x_studio_kundenr");
                var nichtInhaber = kundenNr is not null
                    && inhaberNachNummer.TryGetValue(kundenNr, out var inhaberId) && inhaberId != odooId;
                if (kundenNr is null)
                {
                    // Fallback Odoo-ID; Präfix nur bei Kollision mit einer echten KundenNr
                    kundenNr = echteKundenNummern.Contains(odooId.ToString()) ? $"O{odooId}" : odooId.ToString();
                    _stat.KundenOhneNummer++;
                }
                if (nichtInhaber || vergebeneNummern.Contains(kundenNr))
                {
                    _stat.Warnungen.Add($"KundenNr '{kundenNr}' mehrfach vergeben (Odoo-Id {odooId}) — mit Suffix importiert.");
                    kundenNr = Kundennummern.MitAnhang(kundenNr, odooId);
                }
                vergebeneNummern.Add(kundenNr);
                kunde.Kundennummer = Kuerzen(kundenNr, 20)!;
            }
            else
            {
                _stat.KundenAktualisiert++;

                // Kundennummer nachziehen: Der Kunde wurde ohne KundenNr importiert (Odoo-ID als
                // Fallback) und hat sie inzwischen in Odoo bekommen. Echte Nummern bleiben unangetastet.
                var neueKundenNr = Text(firma, "x_studio_kundenr");
                if (neueKundenNr is not null && neueKundenNr.Equals(kunde!.Kundennummer, StringComparison.OrdinalIgnoreCase))
                {
                    // Die in der Kundenzentrale vergebene Nummer ist in Odoo angekommen (zurückgeschrieben
                    // oder von Hand eingetragen) — die Markierung „noch nicht in Odoo“ hat sich erledigt.
                    if (kunde.KundennummerOdooOffen)
                    {
                        kunde.KundennummerOdooOffen = false;
                        kunde.KundennummerOdooHinweis = null;
                        _stat.KundenNummerInOdooAngekommen++;
                    }
                }
                else if (neueKundenNr is not null && !Kundennummern.IstVorlaeufig(kunde!.Kundennummer, odooId, kunde.KundennummerVergebenAm)
                         // Ein verbundener Interessent („I-0007“) bekommt hier seine echte Nummer aus Odoo
                         && !Kundennummern.IstInteressent(kunde.Kundennummer))
                {
                    // Echte Nummern bleiben unangetastet — aber zwei verschiedene Nummern sind ein Fall zum Klären.
                    // Dubletten in Odoo („4711-61917“) sind schon beim ersten Import gemeldet worden.
                    if (!kunde.Kundennummer.StartsWith($"{neueKundenNr}-", StringComparison.OrdinalIgnoreCase))
                        _stat.Warnungen.Add($"Kunde '{kunde.Firmenname}' (Odoo-Id {odooId}): in Odoo steht KundenNr '{neueKundenNr}', " +
                                            $"in der Kundenzentrale '{kunde.Kundennummer}' — bitte klären.");
                }
                else if (neueKundenNr is not null)
                {
                    if (vergebeneNummern.Contains(neueKundenNr))
                    {
                        _stat.Warnungen.Add($"KundenNr '{neueKundenNr}' (Odoo-Id {odooId}) ist bereits vergeben — " +
                                            $"Kunde behält '{kunde!.Kundennummer}'.");
                    }
                    else
                    {
                        var alt = kunde!.Kundennummer;
                        vergebeneNummern.Remove(alt);
                        vergebeneNummern.Add(neueKundenNr);
                        kunde.Kundennummer = Kuerzen(neueKundenNr, 20)!;
                        _stat.KundenNummerNachgezogen++;
                        db.Aktivitaeten.Add(new Domain.Shared.Aktivitaet
                        {
                            KundeId = kunde.Id,
                            Typ = Domain.Shared.AktivitaetsTyp.System,
                            Zeitpunkt = DateTime.UtcNow,
                            Richtung = Domain.Shared.AktivitaetsRichtung.Intern,
                            Betreff = $"Kundennummer {kunde.Kundennummer} aus Odoo übernommen (vorher {alt})",
                        });
                    }
                }
                else if (neueKundenNr is null && Kundennummern.DublettenBasis(kunde!.Kundennummer, odooId) is not null
                         && VorlaeufigeNummer(odooId) is { } vorlaeufig)
                {
                    // Die Dublette wurde in Odoo bereinigt, indem die Nummer an diesem Kontakt entfernt wurde
                    NummerSetzen(kunde, vorlaeufig, "in Odoo steht an diesem Kontakt keine Kundennummer mehr");
                }
            }

            // Für Merkmal-Träger: erkennen, ob Odoo den Kunden geändert hat (→ Merkmal prüfen)
            var vorher = istNeu ? null
                : $"{kunde!.Firmenname}|{kunde.UStIdNr}|{kunde.Status}|{kunde.Betriebsart}";

            kunde!.Firmenname = Kuerzen(Text(firma, "name"), 200) ?? $"(ohne Name, Odoo {odooId})";
            kunde.UStIdNr = Kuerzen(Text(firma, "vat"), 20);
            kunde.Status = firma.GetProperty("active").GetBoolean() && !Wahr(firma, "x_studio_blocked")
                ? KundenStatus.Aktiv
                : KundenStatus.Inaktiv;
            // Kunde.Merkmale wird bewusst NICHT importiert — Merkmale (z. B. "Insolvenz")
            // werden manuell in der Kundenzentrale gepflegt und bleiben stehen,
            // bis sie bewusst geändert werden (Entscheidung 09/2026: Odoo-Stichwörter
            // enthalten zu viele fremde Informationen).

            kunde.Betriebsart = Text(firma, "x_studio_hosting") switch
            {
                "Shared Cloud" => Betriebsart.SharedCloud,
                "Private Cloud" => Betriebsart.PrivateCloud,
                "OnPrem" => Betriebsart.OnPrem,
                _ => kunde.Betriebsart,
            };

            var partnerLabel = Many2OneLabel(firma, "x_studio_vertriebspartner");
            var partnerName = NormalisierterPartnerName(partnerLabel);
            if (partnerName is not null && partnerNachName.TryGetValue(partnerName, out var partner))
            {
                kunde.VermitteltDurchPartner = partner;
                // Nur "Finesolutions" (nicht "…-Direktkunde") bekommt die Rechnung
                kunde.RechnungsempfaengerPartner =
                    partnerLabel!.Equals("Finesolutions", StringComparison.OrdinalIgnoreCase) ? partner : null;
            }

            // Odoo-Prozess: Kündigung = Wartungs-Haken entfernt. Aktive Bestandsverträge
            // ohne laufendes Abo werden dann automatisch auf Gekündigt gesetzt.
            if (!istNeu && !Wahr(firma, "x_studio_wartung")
                && !kundenMitLaufendemAbo.Contains(kunde.Id)
                && aktiveBestandsVertraege.TryGetValue(kunde.Id, out var kuendbare))
            {
                foreach (var vertrag in kuendbare.Where(v => v.Status == Domain.Contracts.VertragsStatus.Aktiv))
                {
                    vertrag.Status = Domain.Contracts.VertragsStatus.Gekuendigt;
                    db.Aktivitaeten.Add(new Domain.Shared.Aktivitaet
                    {
                        KundeId = kunde.Id,
                        Typ = Domain.Shared.AktivitaetsTyp.Vertrag,
                        Zeitpunkt = DateTime.UtcNow,
                        Richtung = Domain.Shared.AktivitaetsRichtung.Intern,
                        Betreff = $"Vertrag {vertrag.Vertragsnummer} auf Gekündigt gesetzt — Wartung in Odoo beendet (Haken entfernt)",
                        VerweisTyp = Domain.Shared.AktivitaetsVerweisTyp.Vertrag,
                        VerweisId = vertrag.Id,
                    });
                    vertraegeGekuendigt++;
                }
            }

            // Merkmal-Träger, dessen Odoo-Daten sich geändert haben → zur Prüfung markieren
            if (!istNeu && kunde.Merkmale is not null && !kunde.MerkmalePruefen
                && vorher != $"{kunde.Firmenname}|{kunde.UStIdNr}|{kunde.Status}|{kunde.Betriebsart}")
            {
                kunde.MerkmalePruefen = true;
                db.Aktivitaeten.Add(new Domain.Shared.Aktivitaet
                {
                    KundeId = kunde.Id,
                    Typ = Domain.Shared.AktivitaetsTyp.System,
                    Zeitpunkt = DateTime.UtcNow,
                    Richtung = Domain.Shared.AktivitaetsRichtung.Intern,
                    Betreff = $"Kundendaten in Odoo geändert — Merkmal „{kunde.Merkmale}“ bitte prüfen",
                });
            }

            // Hauptsitz-Adresse aus den Firmenfeldern (kein eigener Odoo-Datensatz)
            var strasse = Text(firma, "street");
            var ort = Text(firma, "city");
            if (strasse is not null && ort is not null)
            {
                var hauptsitz = kunde.Adressen.FirstOrDefault(a => a.Typ == AdressTyp.Hauptsitz && a.OdooId is null);
                if (hauptsitz is null)
                {
                    hauptsitz = new Adresse { KundeId = kunde.Id, Strasse = "", Plz = "", Ort = "", Typ = AdressTyp.Hauptsitz };
                    kunde.Adressen.Add(hauptsitz);
                    _stat.AdressenNeu++;
                }
                hauptsitz.Strasse = Kuerzen(strasse, 200)!;
                hauptsitz.Zusatz = Kuerzen(Text(firma, "street2"), 200);
                hauptsitz.Plz = Kuerzen(Text(firma, "zip"), 10) ?? "";
                hauptsitz.Ort = Kuerzen(ort, 200)!;
                hauptsitz.Land = Land(firma);
            }

            kundenNachOdoo[odooId] = kunde;
        }

        // 3) Personen: Ansprechpartner (type=contact) und Adresskinder (invoice/delivery/other)
        var ansprechpartnerNachOdoo = kunden.SelectMany(k => k.Ansprechpartner)
            .Where(a => a.OdooId is not null)
            .ToDictionary(a => a.OdooId!.Value);
        var adressenNachOdoo = kunden.SelectMany(k => k.Adressen)
            .Where(a => a.OdooId is not null)
            .ToDictionary(a => a.OdooId!.Value);

        foreach (var person in personen)
        {
            var odooId = person.GetProperty("id").GetInt32();
            // Als Unternehmen gemeldet: entweder eigener Kunde (oben verarbeitet) oder Unterkontakt
            var alsFirmaGemeldet = firmaNachId.ContainsKey(odooId);
            if (alsFirmaGemeldet && !unterkontaktVon.ContainsKey(odooId))
                continue;

            // Kunde ist die nächste eigenständige Firma darüber — auch über einen Unterkontakt hinweg
            Kunde? kunde = null;
            var aktuell = odooId;
            for (var stufe = 0; stufe < 10 && kunde is null && elternVon.TryGetValue(aktuell, out aktuell); stufe++)
                kundenNachOdoo.TryGetValue(aktuell, out kunde);
            if (kunde is null)
            {
                _stat.PersonenOhneFirma++;
                continue;
            }

            var typ = Text(person, "type");
            if (alsFirmaGemeldet)
            {
                _stat.Unterkontakte++;
                // Gleicher Name wie der Kunde und keine Adressart: nichts, was der Kunde nicht schon hat
                if (typ == "contact" && string.Equals(Text(person, "name"), kunde.Firmenname, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            if (typ == "contact")
            {
                var werte = AnsprechpartnerOdoo.Lesen(person, odooId);
                if (ansprechpartnerNachOdoo.TryGetValue(odooId, out var ap))
                {
                    _stat.AnsprechpartnerAktualisiert++;
                }
                else if (AnsprechpartnerRegeln.HierVorhanden(kunde.Ansprechpartner, werte) is { } hier)
                {
                    // In der Kundenzentrale angelegt (oder aus einer Mail ergänzt) und jetzt auch in Odoo: verknüpfen statt doppeln
                    ap = hier;
                    ap.OdooId = odooId;
                    ansprechpartnerNachOdoo[odooId] = ap;
                    _stat.AnsprechpartnerVerknuepft++;
                }
                else
                {
                    ap = new Ansprechpartner { KundeId = kunde.Id, Nachname = "", OdooId = odooId };
                    kunde.Ansprechpartner.Add(ap);
                    ansprechpartnerNachOdoo[odooId] = ap;
                    _stat.AnsprechpartnerNeu++;
                }

                // Hier geänderte Felder, die noch nicht in Odoo stehen, bleiben (AnsprechpartnerRegeln)
                var offenVorher = ap.OdooOffen != AnsprechpartnerOdooFeld.Keine;
                if (AnsprechpartnerRegeln.AusOdoo(ap, werte))
                    _stat.AnsprechpartnerInOdooAngekommen++;
                else if (offenVorher)
                    _stat.AnsprechpartnerHierGeaendert++;
            }
            else
            {
                if (!adressenNachOdoo.TryGetValue(odooId, out var adresse))
                {
                    adresse = new Adresse { KundeId = kunde.Id, Strasse = "", Plz = "", Ort = "", OdooId = odooId };
                    kunde.Adressen.Add(adresse);
                    adressenNachOdoo[odooId] = adresse;
                    _stat.AdressenNeu++;
                }
                adresse.Typ = typ == "invoice" ? AdressTyp.Rechnung : AdressTyp.Sonstige;
                adresse.Strasse = Kuerzen(Text(person, "street"), 200) ?? "";
                adresse.Zusatz = Kuerzen(Text(person, "street2"), 200);
                adresse.Plz = Kuerzen(Text(person, "zip"), 10) ?? "";
                adresse.Ort = Kuerzen(Text(person, "city"), 200) ?? "";
                adresse.Land = Land(person);
                adresse.Aktiv = person.GetProperty("active").GetBoolean();
            }
        }

        // 4) Rollen aus den Firmen-Verknüpfungen + Rechnungs-E-Mail
        foreach (var firma in firmen)
        {
            if (!kundenNachOdoo.TryGetValue(firma.GetProperty("id").GetInt32(), out var kunde))
                continue;

            SetzeRolle(firma, "x_studio_hauptansprechpartner", AnsprechpartnerRolle.Hauptansprechpartner);
            SetzeRolle(firma, "x_studio_technischer_ansprechpartner", AnsprechpartnerRolle.Technik);

            var rechnungsEmail = Text(firma, "x_studio_e_mail_rechnungen");
            if (rechnungsEmail is not null)
            {
                var email = Kuerzen(rechnungsEmail, 200)!;
                var vorhanden = kunde.Ansprechpartner.FirstOrDefault(a =>
                    string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase));
                if (vorhanden is not null)
                {
                    vorhanden.Rollen |= AnsprechpartnerRolle.Rechnungsempfang;
                }
                else
                {
                    // Nur der eigene Sammel-Eintrag — nie ein hier angelegter Ansprechpartner, der die Rolle trägt
                    var sammel = kunde.Ansprechpartner.FirstOrDefault(AnsprechpartnerRegeln.IstSammelRechnungsempfang);
                    if (sammel is null)
                    {
                        kunde.Ansprechpartner.Add(new Ansprechpartner
                        {
                            KundeId = kunde.Id,
                            Anrede = Domain.Customers.Anrede.Keine,
                            Nachname = AnsprechpartnerRegeln.SammelNachname,
                            Email = email,
                            Rollen = AnsprechpartnerRolle.Rechnungsempfang,
                        });
                        _stat.RechnungsEmpfaengerNeu++;
                    }
                    else
                    {
                        sammel.Email = email;
                    }
                }
            }

            void SetzeRolle(JsonElement f, string feld, AnsprechpartnerRolle rolle)
            {
                var personId = Many2OneId(f, feld);
                if (personId is not null && ansprechpartnerNachOdoo.TryGetValue(personId.Value, out var ap))
                    ap.Rollen |= rolle;
            }
        }

        // 5) Leere Kunden, die in Wahrheit Unterkontakte sind, ins Archiv — mit Notiz, wozu sie gehören
        foreach (var (huelle, huelleOdooId) in huellen)
        {
            if (!kundenNachOdoo.TryGetValue(unterkontaktVon[huelleOdooId], out var besitzer))
                continue;
            huelle.ArchiviertAm = DateTime.UtcNow;
            huelle.Notiz = OdooKundenRegeln.NotizText(Text(firmaNachId[huelleOdooId], "type"),
                besitzer.Kundennummer, besitzer.Firmenname, DateOnly.FromDateTime(DateTime.Now));
            _stat.Aufgeraeumt.Add($"{huelle.Kundennummer} {huelle.Firmenname} → " +
                $"{OdooKundenRegeln.ArtText(Text(firmaNachId[huelleOdooId], "type"))} von {besitzer.Kundennummer} {besitzer.Firmenname}");
        }

        // Kundennummer eines bestehenden Kunden umstellen — mit Eintrag im Verlauf
        void NummerSetzen(Kunde betroffen, string neu, string grund)
        {
            var alt = betroffen.Kundennummer;
            neu = Kuerzen(neu, 20)!;
            kundeNachNummer.Remove(alt);
            vergebeneNummern.Remove(alt);
            kundeNachNummer[neu] = betroffen;
            vergebeneNummern.Add(neu);
            betroffen.Kundennummer = neu;
            _stat.KundenNummerBereinigt++;
            _stat.NummernGeaendert.Add($"{betroffen.Firmenname}: {alt} → {neu} ({grund})");
            db.Aktivitaeten.Add(new Domain.Shared.Aktivitaet
            {
                KundeId = betroffen.Id,
                Typ = Domain.Shared.AktivitaetsTyp.System,
                Zeitpunkt = DateTime.UtcNow,
                Richtung = Domain.Shared.AktivitaetsRichtung.Intern,
                Betreff = Kuerzen($"Kundennummer {neu} (vorher {alt}) — {grund}", 300)!,
            });
        }

        // Vorläufige Nummer aus der Odoo-ID; null, wenn auch die Ausweichnummer belegt ist
        string? VorlaeufigeNummer(int id)
        {
            var schlicht = id.ToString();
            if (!echteKundenNummern.Contains(schlicht) && !vergebeneNummern.Contains(schlicht))
                return schlicht;
            var ausweich = Kundennummern.Ausweichnummer(id);
            return vergebeneNummern.Contains(ausweich) ? null : ausweich;
        }

        _stat.Ausgeben(_aus);
        if (vertraegeGekuendigt > 0)
            _aus.WriteLine($"Verträge auf Gekündigt gesetzt (Wartungs-Haken in Odoo entfernt): {vertraegeGekuendigt}");

        if (dryRun)
        {
            _aus.WriteLine("DRY-RUN: keine Änderungen gespeichert.");
            return;
        }

        var geschrieben = await db.SaveChangesAsync();
        _aus.WriteLine($"Gespeichert ({geschrieben} Datensätze inkl. Audit-Log).");

        // Vorläufige Nummern (Odoo-ID) zählen nicht — neue Nummern vergibt die Kundenzentrale (Administration → Kundennummern)
        var nummern = await db.Kunden.Select(k => new { k.Kundennummer, k.OdooId, k.KundennummerOdooOffen, k.KundennummerVergebenAm }).ToListAsync();
        _aus.WriteLine($"Höchste vergebene Kundennummer: {Kundennummern.HoechsteVergebene(nummern.Select(n => (n.Kundennummer, n.OdooId)))} · " +
            $"{nummern.Count(n => Kundennummern.IstVorlaeufig(n.Kundennummer, n.OdooId, n.KundennummerVergebenAm))} Kunden noch mit vorläufiger Nummer (Odoo-ID) · " +
            $"{nummern.Count(n => n.KundennummerOdooOffen)} hier vergebene Nummern noch nicht in Odoo");
    }

    // --- Odoo-Zugriff ---------------------------------------------------------

    private async Task LadeLaenderAsync()
    {
        var laender = await odoo.AusfuehrenAsync("res.country", "search_read", [new object[] { }],
            new Dictionary<string, object> { ["fields"] = new[] { "id", "code" } });
        foreach (var land in laender.EnumerateArray())
        {
            if (land.GetProperty("code").ValueKind == JsonValueKind.String)
                _laender[land.GetProperty("id").GetInt32()] = land.GetProperty("code").GetString()!;
        }
    }

    private async Task<List<JsonElement>> LadeAlleAsync(object[] domain, string[] felder)
    {
        var alle = new List<JsonElement>();
        for (var offset = 0; ; offset += BatchGroesse)
        {
            var batch = await odoo.AusfuehrenAsync("res.partner", "search_read", [domain],
                new Dictionary<string, object>
                {
                    ["fields"] = felder,
                    ["limit"] = BatchGroesse,
                    ["offset"] = offset,
                    ["order"] = "id",
                    // auch archivierte Datensätze mitnehmen
                    ["context"] = new Dictionary<string, object> { ["active_test"] = false },
                });
            var anzahl = 0;
            foreach (var element in batch.EnumerateArray())
            {
                alle.Add(element);
                anzahl++;
            }
            if (anzahl < BatchGroesse)
                return alle;
        }
    }

    /// <summary>
    /// Welche dieser Kunden haben in der Kundenzentrale eigene Daten — irgendeine Zeile in irgendeiner
    /// Tabelle, die auf den Kunden zeigt (Verträge, Abos, Verlauf, Aufgaben, Vorgänge …)? Adressen und
    /// Ansprechpartner zählen hier nicht; die prüft der Aufrufer. Die Tabellen kommen aus dem
    /// Datenmodell, damit eine neue Tabelle nicht vergessen wird.
    /// </summary>
    private static async Task<HashSet<int>> KundenMitDatenAsync(ErpDbContext db, IReadOnlyCollection<int> kundenIds)
    {
        var mitDaten = new HashSet<int>();
        if (kundenIds.Count == 0)
            return mitDaten;
        var liste = string.Join(",", kundenIds);
        foreach (var typ in db.Model.GetEntityTypes())
        {
            if (typ.ClrType == typeof(Adresse) || typ.ClrType == typeof(Ansprechpartner) || typ.GetTableName() is not { } tabelle)
                continue;
            var schema = typ.GetSchema();
            var speicher = StoreObjectIdentifier.Table(tabelle, schema);
            foreach (var fremdschluessel in typ.GetForeignKeys()
                         .Where(f => f.PrincipalEntityType.ClrType == typeof(Kunde) && f.Properties.Count == 1))
            {
                if (fremdschluessel.Properties[0].GetColumnName(speicher) is not { } spalte)
                    continue;
                // Tabellen- und Spaltennamen stammen aus dem Datenmodell, die Ids sind Ganzzahlen — keine Eingaben von außen
                var sql = $"SELECT DISTINCT [{spalte}] AS [Value] FROM {(schema is null ? "" : $"[{schema}].")}[{tabelle}] " +
                          $"WHERE [{spalte}] IN ({liste})";
#pragma warning disable EF1002
                foreach (var id in await db.Database.SqlQueryRaw<int>(sql).ToListAsync())
#pragma warning restore EF1002
                    mitDaten.Add(id);
            }
        }
        return mitDaten;
    }

    // --- Zuordnungshelfer -----------------------------------------------------

    private string Land(JsonElement element)
    {
        var landId = Many2OneId(element, "country_id");
        return landId is not null && _laender.TryGetValue(landId.Value, out var code) ? code : "DE";
    }

    /// <summary>"Finesolutions-Direktkunde" ist kein eigener Partner, sondern Finesolutions ohne Rechnungsweg.</summary>
    private static string? NormalisierterPartnerName(string? label) =>
        label is null ? null
        : label.Equals("Finesolutions-Direktkunde", StringComparison.OrdinalIgnoreCase) ? "Finesolutions"
        : label;

    private static string? Text(JsonElement element, string feld) =>
        element.TryGetProperty(feld, out var wert) && wert.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(wert.GetString())
            ? wert.GetString()!.Trim()
            : null;

    private static bool Wahr(JsonElement element, string feld) =>
        element.TryGetProperty(feld, out var wert) && wert.ValueKind == JsonValueKind.True;

    private static int? Many2OneId(JsonElement element, string feld) =>
        element.TryGetProperty(feld, out var wert) && wert.ValueKind == JsonValueKind.Array
            ? wert[0].GetInt32()
            : null;

    private static string? Many2OneLabel(JsonElement element, string feld) =>
        element.TryGetProperty(feld, out var wert) && wert.ValueKind == JsonValueKind.Array
            ? wert[1].GetString()
            : null;

    private static string? Kuerzen(string? text, int max) =>
        text is null ? null : text.Length <= max ? text : text[..max];

    private class Statistik
    {
        public int KundenNeu, KundenAktualisiert, KundenOhneNummer, KundenNummerNachgezogen, KundenNummerInOdooAngekommen;
        public int AnsprechpartnerNeu, AnsprechpartnerAktualisiert, PersonenOhneFirma;
        public int AnsprechpartnerVerknuepft, AnsprechpartnerInOdooAngekommen, AnsprechpartnerHierGeaendert;
        public int AdressenNeu, PartnerNeu, RechnungsEmpfaengerNeu;
        public int Unterkontakte, UnterkontakteBleibenKunde, KundenNummerBereinigt;
        public List<string> Aufgeraeumt { get; } = [];
        public List<string> NummernGeaendert { get; } = [];
        public List<string> Warnungen { get; } = [];

        public void Ausgeben(TextWriter aus)
        {
            aus.WriteLine();
            aus.WriteLine($"Kunden:          {KundenNeu} neu, {KundenAktualisiert} aktualisiert " +
                $"({KundenOhneNummer} ohne KundenNr → Odoo-ID als Nummer, {KundenNummerNachgezogen} KundenNr nachgezogen, " +
                $"{KundenNummerInOdooAngekommen} hier vergebene in Odoo angekommen)");
            aus.WriteLine($"Ansprechpartner: {AnsprechpartnerNeu} neu, {AnsprechpartnerAktualisiert} aktualisiert, " +
                $"{PersonenOhneFirma} ohne zuordenbare Firma übersprungen");
            if (AnsprechpartnerVerknuepft + AnsprechpartnerInOdooAngekommen + AnsprechpartnerHierGeaendert > 0)
                aus.WriteLine($"                 {AnsprechpartnerVerknuepft} hier angelegte mit Odoo verknüpft, " +
                    $"{AnsprechpartnerInOdooAngekommen} hier geänderte in Odoo angekommen, " +
                    $"{AnsprechpartnerHierGeaendert} hier geändert und noch nicht in Odoo (nicht überschrieben)");
            aus.WriteLine($"Adressen:        {AdressenNeu} neu · Partner: {PartnerNeu} neu · " +
                $"Sammel-Rechnungsempfänger: {RechnungsEmpfaengerNeu}");
            aus.WriteLine($"Unterkontakte:   {Unterkontakte} als Unternehmen gemeldete Adressen/Ansprechpartner dem Kunden zugeordnet, " +
                $"{UnterkontakteBleibenKunde} bleiben wegen eigener Daten Kunde · Kundennummern bereinigt: {KundenNummerBereinigt}");
            if (Aufgeraeumt.Count > 0)
            {
                aus.WriteLine($"Ins Archiv gelegt (kein eigener Kunde): {Aufgeraeumt.Count}");
                foreach (var zeile in Aufgeraeumt)
                    aus.WriteLine($"  - {zeile}");
            }
            foreach (var zeile in NummernGeaendert)
                aus.WriteLine($"  Kundennummer: {zeile}");
            foreach (var warnung in Warnungen.Take(20))
                aus.WriteLine($"  WARNUNG: {warnung}");
            if (Warnungen.Count > 20)
                aus.WriteLine($"  … und {Warnungen.Count - 20} weitere Warnungen");
        }
    }
}
