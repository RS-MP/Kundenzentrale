using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Eigene Angebote (ANFORDERUNGEN.md, „Angebot — gebaut“). Bis zum Stichtag sind es Probe-Angebote:
/// ohne S-Nummer, ohne Versand, nichts geht nach Odoo. Die Positionen rechnet beim Anlegen der
/// Server aus der aktuellen Preisliste (<see cref="Angebotskatalog"/>); danach sind Texte, Mengen
/// und Preise frei änderbar. Angebote enthalten Preise — lesen dürfen Vertrieb, Admin, Compliance
/// und Buchhaltung, anlegen und ändern Vertrieb und Admin.
/// </summary>
[ApiController]
[Route("api/eigene-angebote")]
[Authorize]
public class EigeneAngeboteController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    private Task<bool> DarfLesenAsync(CancellationToken ct) => angemeldet.HatRolleAsync(
        MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin | MitarbeiterRolle.Compliance | MitarbeiterRolle.Buchhaltung, ct);

    private Task<bool> DarfSchreibenAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin, ct);

    private ObjectResult Verboten(string text) => StatusCode(StatusCodes.Status403Forbidden, text);

    [HttpGet("/api/eigene-angebote-zugang")]
    public async Task<ActionResult<AngebotZugang>> Zugang(CancellationToken ct) =>
        Ok(new AngebotZugang(await DarfLesenAsync(ct), await DarfSchreibenAsync(ct)));

    [HttpGet]
    public async Task<ActionResult<List<AngebotListenEintrag>>> Liste([FromQuery] int? kundeId, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten("Angebote sehen Vertrieb, Admin, Compliance und Buchhaltung.");

        var abfrage = db.Angebote.AsNoTracking();
        if (kundeId is { } nurKunde)
            abfrage = abfrage.Where(a => a.KundeId == nurKunde);
        var roh = await abfrage.OrderByDescending(a => a.Id).Take(200)
            .Select(a => new
            {
                a.Id, a.Nummer, a.ProbeNr, a.KundeId, Kunde = a.Kunde!.Firmenname, a.Kunde.Kundennummer, a.Angebotsdatum, a.GueltigBis,
                Verkaeufer = a.Verkaeufer != null ? a.Verkaeufer.Anzeigename : null, a.Preisangabe, a.Steuerfall, a.Sprache,
                a.Art, a.BestelltAm,
                Positionen = a.Positionen.Select(p => new { p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate, p.Rabatt, p.RabattWert, p.RabattMonate }).ToList(),
            })
            .ToListAsync(ct);

        return Ok(roh.Select(a =>
        {
            var summen = AngebotRegeln.Summen(
                AngebotRegeln.Rechenzeilen(a.Positionen.Select(p => (p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate, p.Rabatt, p.RabattWert, p.RabattMonate))), a.Preisangabe, a.Steuerfall);
            return new AngebotListenEintrag(a.Id, AngebotRegeln.Kennung(a.Nummer, a.ProbeNr), a.KundeId, a.Kunde, a.Kundennummer,
                a.Angebotsdatum, a.GueltigBis, a.Verkaeufer, Text(a.Preisangabe), summen.Einmalig, summen.Laufend,
                a.Positionen.Count, a.Sprache, Text(a.Art), a.BestelltAm is not null);
        }).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AngebotDetail>> Detail(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten("Angebote sehen Vertrieb, Admin, Compliance und Buchhaltung.");

        var a = await db.Angebote.AsNoTracking()
            .Include(x => x.Kunde).Include(x => x.Verkaufschance).Include(x => x.ErstelltVon).Include(x => x.Positionen)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
            return NotFound();

        var positionen = a.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).ToList();
        var bezug = await BezugAsync(a, positionen, ct);
        var summen = AngebotRegeln.Summen(
            Rechenzeilen(positionen), a.Preisangabe, a.Steuerfall, bezug.Restmonate ?? a.LaufzeitMonate);
        var mitarbeiter = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv || m.Id == a.VerkaeuferId).OrderBy(m => m.Anzeigename)
            .Select(m => new AuswahlEintrag(m.Id, m.Anzeigename, m.Bereich != null ? m.Bereich.Name : null)).ToListAsync(ct);

        return Ok(new AngebotDetail(
            a.Id, AngebotRegeln.Kennung(a.Nummer, a.ProbeNr), string.IsNullOrWhiteSpace(a.Nummer),
            a.KundeId, a.Kunde!.Firmenname, a.Kunde.Kundennummer, a.VerkaufschanceId, a.Verkaufschance?.Titel,
            a.Sprache, a.Angebotsdatum, a.GueltigBis, a.VerkaeuferId, a.Kundenreferenz, a.ZahlungszielTage,
            Text(a.Steuerfall), Text(a.Preisangabe), a.MitNachschaltseiten, a.Text,
            AngebotRegeln.StandardText(a.Sprache, a.MitNachschaltseiten, a.Steuerfall, positionen.Any(p => !p.Einmalig), bezug.Text, a.LaufzeitMonate), a.PreislistenVersion,
            positionen.Select(p => new AngebotPositionDaten(
                p.KatalogSchluessel, p.Bezeichnung, p.Beschreibung, p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate,
                Text(p.Rabatt), p.RabattWert, p.RabattMonate)).ToList(),
            summen.Einmalig, summen.Laufend, summen.Jahresbetrag, summen.SteuerProzent,
            a.ErstelltAm, a.ErstelltVon?.Anzeigename, a.GeaendertAm, mitarbeiter, await DarfSchreibenAsync(ct), a.MitDeckblatt,
            Text(a.Art), a.AboId, bezug.Abo?.Nummer, bezug.Abo?.Probe == true, bezug.Abo?.NaechsteVerlaengerung,
            bezug.Restmonate, a.BestelltAm, a.LaufzeitMonate, a.Bestellnummer, a.EinmaligBerechnet));
    }

    /// <summary>
    /// Das Angebot als PDF: Deckblatt, Angebotsseite und — auf Deutsch, wenn gewählt — die
    /// Nachschaltseiten aus der aktuellen Preisliste. Erzeugt wird der gespeicherte Stand.
    /// </summary>
    [HttpGet("{id:int}/pdf")]
    public async Task<IActionResult> Pdf(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten("Angebote sehen Vertrieb, Admin, Compliance und Buchhaltung.");

        var a = await db.Angebote.AsNoTracking()
            .Include(x => x.Kunde).ThenInclude(k => k!.Adressen).Include(x => x.Verkaeufer).Include(x => x.Positionen)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
            return NotFound();

        var positionen = a.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).ToList();
        var bezug = await BezugAsync(a, positionen, ct);
        var summen = AngebotRegeln.Summen(
            Rechenzeilen(positionen), a.Preisangabe, a.Steuerfall, bezug.Restmonate ?? a.LaufzeitMonate);
        var adresse = a.Kunde!.Adressen.Where(x => x.Aktiv)
            .OrderBy(x => x.Typ == Domain.Customers.AdressTyp.Hauptsitz ? 0 : 1).ThenBy(x => x.Id).FirstOrDefault();
        var anschrift = adresse is null
            ? new List<string>()
            : new[] { adresse.Zusatz, adresse.Strasse, $"{adresse.Plz} {adresse.Ort}".Trim(), AngebotRegeln.Land(adresse.Land, a.Sprache) }
                .Where(z => !string.IsNullOrWhiteSpace(z)).Select(z => z!).ToList();
        var kennung = AngebotRegeln.Kennung(a.Nummer, a.ProbeNr);

        var pdf = AngebotPdf.Erzeugen(
            new AngebotPdfDaten(kennung, string.IsNullOrWhiteSpace(a.Nummer), a.Sprache, a.Kunde.Firmenname, anschrift,
                a.Angebotsdatum, a.GueltigBis, a.Verkaeufer?.Anzeigename, a.Kundenreferenz, a.ZahlungszielTage, a.Steuerfall,
                a.Preisangabe, a.MitNachschaltseiten,
                a.Text ?? AngebotRegeln.StandardText(a.Sprache, a.MitNachschaltseiten, a.Steuerfall, positionen.Any(p => !p.Einmalig), bezug.Text, a.LaufzeitMonate),
                // Ein Rabatt steht im PDF als eigene Zeile unter seiner Position
                positionen.SelectMany(p =>
                {
                    var zeilen = new List<AngebotPdfPosition> { new(p.KatalogSchluessel, p.Bezeichnung, p.Beschreibung, p.Menge, p.Einzelpreis, p.Einmalig) };
                    if (AngebotRegeln.RabattBetrag(p.Menge, p.Einzelpreis, p.Rabatt, p.RabattWert) is var rabatt and not 0)
                        zeilen.Add(new(null, AngebotRegeln.RabattText(a.Sprache, p.Rabatt, p.RabattWert, p.Einmalig ? null : p.RabattMonate, p.Bezeichnung), null, 1, -rabatt, p.Einmalig));
                    return zeilen;
                }).ToList(),
                summen.Einmalig, summen.Laufend, a.MitDeckblatt),
            a.MitNachschaltseiten ? await KatalogController.AktuellePreislisteAsync(db, ct) : null,
            a.Sprache == AngebotRegeln.Englisch ? new Uebersetzer(await PreislisteUebersetzungController.WoerterbuchAsync(db, ct)) : null);
        return File(pdf, "application/pdf", $"Angebot {kennung}.pdf");
    }

    /// <summary>Legt ein Angebot an — mit den Positionen aus dem Katalog oder leer, für Positionen von Hand.</summary>
    [HttpPost]
    public async Task<ActionResult<int>> Anlegen(AngebotAnlegen daten, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Angebote anlegen und ändern dürfen Vertrieb und Admin.");
        if (!await db.Kunden.AnyAsync(k => k.Id == daten.KundeId, ct))
            return BadRequest("Bitte einen Kunden wählen.");
        if (daten.VerkaufschanceId is { } chanceId
            && !await db.Verkaufschancen.AnyAsync(c => c.Id == chanceId && c.KundeId == daten.KundeId, ct))
            return BadRequest("Die Verkaufschance gehört nicht zu diesem Kunden.");

        if (daten.Sprache is not (AngebotRegeln.Deutsch or AngebotRegeln.Englisch))
            return BadRequest("Das Angebot gibt es auf Deutsch oder Englisch.");
        if (Art(daten.Art) is not { } art)
            return BadRequest("Die Art des Angebots ist unbekannt.");

        // Erweiterung und Erneuerung gehören zu einem laufenden Abo dieses Kunden. Das darf auch ein
        // Abo aus Odoo sein — als Probe-Angebot zum Durchspielen; bestellen lässt es sich dann nicht.
        Abo? abo = null;
        if (art != AngebotArt.Neu)
        {
            abo = daten.AboId is { } aboId
                ? await db.Abos.IgnoreQueryFilters().AsNoTracking().Include(a => a.Positionen)
                    .FirstOrDefaultAsync(a => a.Id == aboId && a.KundeId == daten.KundeId, ct)
                : null;
            if (abo is null)
                return BadRequest("Zu Erweiterung und Erneuerung gehört ein Abo dieses Kunden.");
            if (abo.Status != AboStatus.Laufend)
                return BadRequest("Erweitern oder erneuern lässt sich nur ein laufendes Abo.");
        }

        var heute = DateOnly.FromDateTime(DateTime.Now);
        var ich = await angemeldet.IdAsync(ct);
        var angebot = new Angebot
        {
            Art = art,
            AboId = abo?.Id,
            Kundenreferenz = abo?.Kundenreferenz,
            Preisangabe = abo is { Probe: true } ? abo.Preisangabe : AngebotPreisangabe.JeMonat,
            Steuerfall = abo is { Probe: true } ? abo.Steuerfall : AngebotSteuerfall.Inland,
            ZahlungszielTage = abo is { Probe: true, ZahlungszielTage: > 0 } ? abo.ZahlungszielTage : AngebotRegeln.StandardZahlungsziel,
            LaufzeitMonate = abo is { IntervallMonate: > 0 } ? abo.IntervallMonate : AngebotRegeln.StandardLaufzeit,
            ProbeNr = (await db.Angebote.MaxAsync(x => (int?)x.ProbeNr, ct) ?? 0) + 1,
            KundeId = daten.KundeId,
            VerkaufschanceId = daten.VerkaufschanceId,
            Sprache = daten.Sprache,
            Angebotsdatum = heute,
            GueltigBis = heute.AddDays(AngebotRegeln.StandardGueltigTage),
            VerkaeuferId = ich,
            ErstelltAm = DateTime.UtcNow,
            ErstelltVonId = ich,
            // Ein freies Angebot (altes Produkt) bekommt das Deckblatt, aber nicht die SaaS-Nachschaltseiten
            MitNachschaltseiten = daten.Auswahl is not null,
        };

        // Erneuerung: dieselben Positionen für den nächsten Zeitraum — was dann noch gilt, mit dem
        // bisherigen Preis. Ein Abo aus Odoo bringt keine Preise mit; dort steht 0 € zum Nachtragen.
        if (art == AngebotArt.Erneuerung && daten.Auswahl is null)
        {
            var stichtag = abo!.NaechsteVerlaengerung ?? heute;
            var nr0 = 0;
            foreach (var p in abo.Positionen.Where(p => AboRegeln.Gilt(p.GueltigAb, p.GueltigBis, stichtag) || p.GueltigAb > stichtag)
                         .OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id))
                angebot.Positionen.Add(new AngebotPosition
                {
                    Reihenfolge = ++nr0,
                    KatalogSchluessel = p.KatalogSchluessel,
                    Bezeichnung = p.Produkt,
                    Beschreibung = p.Beschreibung,
                    Menge = p.Menge,
                    Einzelpreis = p.Einzelpreis ?? 0m,
                    BefristetMonate = p.GueltigBis is { } letzter ? Math.Clamp(AboRegeln.MonateBis(stichtag, letzter.AddDays(1)), 1, 120) : null,
                });
        }

        if (daten.Auswahl is { } auswahl)
        {
            var preisliste = await KatalogController.AktuellePreislisteAsync(db, ct);
            if (preisliste is null)
                return BadRequest("Es ist keine Preisliste importiert — der Katalog kann nicht rechnen.");
            // Englisch: Bezeichnungen aus der Übersetzung im Wiki; was dort fehlt, bleibt deutsch und lässt sich im Angebot ändern
            var uebersetzer = daten.Sprache == AngebotRegeln.Englisch
                ? new Uebersetzer(await PreislisteUebersetzungController.WoerterbuchAsync(db, ct)) : Uebersetzer.Deutsch;
            // Erweiterung: Was der Kunde hat, liest der Server selbst aus dem Abo — danach entscheidet sich,
            // ob die Grundposition wechselt und in welche Staffel die Benutzer fallen
            var heutige = art == AngebotArt.Erweiterung
                ? abo!.Positionen.Where(p => AboRegeln.Gilt(p.GueltigAb, p.GueltigBis, heute)).ToList()
                : [];
            var bisherGrund = heutige.FirstOrDefault(p => p.KatalogSchluessel?.StartsWith("saas.") == true);
            var bisherBenutzer = heutige.Where(p => p.KatalogSchluessel == "benutzer").ToList();
            if (art == AngebotArt.Erweiterung)
                auswahl = auswahl with
                {
                    NurZusatz = true,
                    BisherGrund = bisherGrund?.KatalogSchluessel,
                    BisherBenutzer = (int)bisherBenutzer.Sum(p => p.Menge),
                };
            var ergebnis = Angebotskatalog.Berechnen(preisliste, auswahl, uebersetzer);
            if (ergebnis.Positionen.Count == 0)
                return BadRequest(ergebnis.Hinweise.FirstOrDefault() ?? "Im Katalog ist nichts markiert.");
            angebot.PreislistenVersion = preisliste.Version;
            var nr = 0;
            foreach (var p in ergebnis.Positionen)
                angebot.Positionen.Add(new AngebotPosition
                {
                    Reihenfolge = ++nr,
                    KatalogSchluessel = p.Schluessel,
                    Bezeichnung = p.Bezeichnung,
                    // Ohne festen Preis („auf Anfrage“) bleibt 0 stehen; die Seite des Angebots weist auf 0-€-Positionen hin.
                    // Kein Hinweistext in die Erläuterung — sie wird im PDF gedruckt.
                    Beschreibung = p.Zusatz,
                    Menge = p.Menge,
                    Einzelpreis = p.Einzelpreis ?? 0m,
                    Einmalig = p.Abrechnung == KatalogAbrechnung.Einmalig,
                });
        }

        // Wechsel (MP 15.12.2026: „wir brauchen den Wechsel von Volumen“): Kommt eine Grundposition oder die
        // Benutzerposition neu aufs Angebot, zieht eine Abzugsposition ab, was der Kunde dafür bisher zahlt.
        // Berechnet wird so die Differenz; mit der Bestellung endet die bisherige Position im Abo.
        if (art == AngebotArt.Erweiterung && abo is not null)
        {
            var englisch = daten.Sprache == AngebotRegeln.Englisch;
            var nrAbzug = angebot.Positionen.Count;
            foreach (var neu in angebot.Positionen.Where(p => !p.Einmalig && p.KatalogSchluessel is not null).ToList())
            {
                var familie = neu.KatalogSchluessel!.StartsWith("saas.") ? "saas." : neu.KatalogSchluessel == "benutzer" ? "benutzer" : null;
                if (familie is null)
                    continue;
                foreach (var alt in abo.Positionen.Where(p => AboRegeln.Gilt(p.GueltigAb, p.GueltigBis, heute) && p.KatalogSchluessel is not null
                             && (familie == "benutzer" ? p.KatalogSchluessel is "benutzer" or "rabatt.benutzer"
                                 : p.KatalogSchluessel.StartsWith(familie) || p.KatalogSchluessel.StartsWith("rabatt." + familie))))
                    angebot.Positionen.Add(new AngebotPosition
                    {
                        Reihenfolge = ++nrAbzug,
                        KatalogSchluessel = AngebotRegeln.AbzugPraefix + alt.KatalogSchluessel,
                        // Ein Rabatt auf die bisherige Position fällt mit ihr weg — er steht dann als positive Zeile da
                        Bezeichnung = VorgangsHilfen.Kuerzen((alt.Einzelpreis < 0 ? (englisch ? "no longer applies: " : "entfällt: ") : (englisch ? "less previous: " : "abzüglich bisher: ")) + alt.Produkt, AngebotRegeln.MaxBezeichnung),
                        Beschreibung = alt.Beschreibung,
                        Menge = alt.Menge,
                        // Ein Abo aus Odoo kennt seinen Preis hier nicht — dann steht 0 € zum Nachtragen
                        Einzelpreis = -(alt.Einzelpreis ?? 0m),
                    });
            }
        }

        db.Angebote.Add(angebot);
        await db.SaveChangesAsync(ct);
        // Zur Verkaufschance geschrieben: Station „Angebot“, und die Chance rückt in die Stufe „Angebot“
        if (angebot.VerkaufschanceId is { } zurChance)
        {
            await VerkaufschancenAutomatik.AngebotAngelegtAsync(db, zurChance, angebot.Id,
                AngebotRegeln.Kennung(angebot.Nummer, angebot.ProbeNr), await angemeldet.IdAsync(ct), ct);
            await db.SaveChangesAsync(ct);
        }
        return Ok(angebot.Id);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Speichern(int id, AngebotSpeichern daten, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Angebote anlegen und ändern dürfen Vertrieb und Admin.");
        if (Steuerfall(daten.Steuerfall) is not { } steuerfall || Preisangabe(daten.Preisangabe) is not { } preisangabe)
            return BadRequest("Steuerfall oder Preisangabe ist unbekannt.");
        var positionen = daten.Positionen ?? [];
        if (AngebotRegeln.Pruefen(daten.Sprache, daten.Angebotsdatum, daten.GueltigBis, daten.ZahlungszielTage, daten.Text,
                positionen.Select(p => ((string?)p.Bezeichnung, p.Beschreibung, p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate)).ToList())
            is { } fehler)
            return BadRequest(fehler);
        var nrRabatt = 0;
        foreach (var p in positionen)
        {
            nrRabatt++;
            if (Rabatt(p.Rabatt) is not { } rabattArt)
                return BadRequest($"Position {nrRabatt}: Die Art des Rabatts ist unbekannt.");
            if (AngebotRegeln.RabattPruefen(nrRabatt, rabattArt, p.RabattWert, p.RabattMonate, p.Einmalig) is { } rabattFehler)
                return BadRequest(rabattFehler);
        }

        var angebot = await db.Angebote.Include(a => a.Positionen).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (angebot is null)
            return NotFound();
        if (daten.LaufzeitMonate is < 1 or > AngebotRegeln.MaxLaufzeit)
            return BadRequest($"Die Laufzeit liegt zwischen 1 und {AngebotRegeln.MaxLaufzeit} Monaten.");
        if (angebot.BestelltAm is not null)
            return BadRequest("Der Kunde hat dieses Angebot bestellt — es lässt sich nicht mehr ändern.");
        if (daten.VerkaeuferId is { } verkaeufer && verkaeufer != angebot.VerkaeuferId
            && !await db.Mitarbeiter.AnyAsync(m => m.Id == verkaeufer && m.Aktiv, ct))
            return BadRequest("Den gewählten Verkäufer gibt es nicht (mehr).");

        angebot.Sprache = daten.Sprache;
        angebot.Angebotsdatum = daten.Angebotsdatum;
        angebot.GueltigBis = daten.GueltigBis;
        angebot.VerkaeuferId = daten.VerkaeuferId;
        angebot.Kundenreferenz = Leer(daten.Kundenreferenz) is { } referenz ? (referenz.Length <= 100 ? referenz : referenz[..100]) : null;
        angebot.ZahlungszielTage = daten.ZahlungszielTage;
        angebot.Steuerfall = steuerfall;
        angebot.Preisangabe = preisangabe;
        angebot.MitNachschaltseiten = daten.MitNachschaltseiten;
        angebot.MitDeckblatt = daten.MitDeckblatt;
        // Die Laufzeit wählt man am neuen Angebot; Erweiterung und Erneuerung folgen ihrem Abo
        if (angebot.Art == AngebotArt.Neu)
            angebot.LaufzeitMonate = daten.LaufzeitMonate;
        angebot.Text = Leer(daten.Text);
        angebot.GeaendertAm = DateTime.UtcNow;

        db.AngebotPositionen.RemoveRange(angebot.Positionen);
        angebot.Positionen.Clear();
        var nr = 0;
        foreach (var p in positionen)
            angebot.Positionen.Add(new AngebotPosition
            {
                Reihenfolge = ++nr,
                KatalogSchluessel = Leer(p.KatalogSchluessel),
                Bezeichnung = p.Bezeichnung.Trim(),
                Beschreibung = Leer(p.Beschreibung),
                Menge = p.Menge,
                Einzelpreis = Math.Round(p.Einzelpreis, 2, MidpointRounding.AwayFromZero),
                Einmalig = p.Einmalig,
                BefristetMonate = p.Einmalig ? null : p.BefristetMonate,
                Rabatt = p.RabattWert == 0 ? AngebotRabatt.Keiner : Rabatt(p.Rabatt) ?? AngebotRabatt.Keiner,
                RabattWert = Rabatt(p.Rabatt) is null or AngebotRabatt.Keiner ? 0 : Math.Round(p.RabattWert, 2, MidpointRounding.AwayFromZero),
                RabattMonate = p.Einmalig || p.RabattWert == 0 || Rabatt(p.Rabatt) is null or AngebotRabatt.Keiner ? null : p.RabattMonate,
            });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Löschen lässt sich nur ein Probe-Angebot — sobald es eine Nummer trägt, bleibt es.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Loeschen(int id, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Angebote anlegen und ändern dürfen Vertrieb und Admin.");
        var angebot = await db.Angebote.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (angebot is null)
            return NotFound();
        if (!string.IsNullOrWhiteSpace(angebot.Nummer))
            return BadRequest("Ein Angebot mit Nummer lässt sich nicht löschen.");
        if (angebot.BestelltAm is not null)
            return BadRequest(angebot.AboId is null
                ? "Dieses Angebot ist bestellt. Bitte zuerst die Bestellung zurücknehmen."
                : "Aus diesem Angebot ist eine Bestellung geworden. Zum Zurücknehmen das Probe-Abo löschen.");
        db.Angebote.Remove(angebot);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// „Der Kunde hat bestellt“ (ANFORDERUNGEN.md, „Abo — gebaut“). Neu: Aus den laufenden Positionen
    /// entsteht ein Probe-Abo mit der Kennung des Angebots. Erweiterung: Die Positionen kommen ab
    /// dem Beginn zum Abo. Erneuerung: Die Bestellnummer gilt für den nächsten Zeitraum, die
    /// Positionen des Angebots lösen ab der Verlängerung die bisherigen ab. Erzeugt wird der
    /// gespeicherte Stand. Nichts geht nach Odoo.
    /// </summary>
    [HttpPost("{id:int}/bestellt")]
    public async Task<ActionResult<int>> Bestellt(int id, AngebotBestellt daten, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Angebote anlegen und ändern dürfen Vertrieb und Admin.");
        var angebot = await db.Angebote.Include(a => a.Positionen).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (angebot is null)
            return NotFound();
        if (angebot.BestelltAm is not null)
            return BadRequest("Dieses Angebot ist schon bestellt.");
        var heute = DateOnly.FromDateTime(DateTime.Now);
        if (daten.Beginn < heute.AddYears(-2) || daten.Beginn > heute.AddYears(2))
            return BadRequest("Der Beginn liegt zu weit weg — bitte prüfen.");
        var laufende = angebot.Positionen.Where(p => !p.Einmalig).OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).ToList();
        var einmalige = angebot.Positionen.Count - laufende.Count;
        var bestellnummer = AbosController.Kurz(daten.Bestellnummer);
        var kennung = AngebotRegeln.Kennung(angebot.Nummer, angebot.ProbeNr);
        var ich = await angemeldet.IdAsync(ct);
        var hinweisEinmalig = einmalige > 0
            ? $"\n{einmalige} einmalige {(einmalige == 1 ? "Position gehört" : "Positionen gehören")} nicht zum Abo — sie {(einmalige == 1 ? "wird" : "werden")} einmal berechnet."
            : "";
        Abo abo;

        if (angebot.Art == AngebotArt.Neu && laufende.Count == 0)
        {
            // Einmalangebot: kein Abo — der nächste Rechnungslauf stellt die einmaligen Positionen in Rechnung
            if (einmalige == 0)
                return BadRequest("Das Angebot hat keine Positionen.");
            angebot.Bestellnummer = bestellnummer;
            angebot.BestelltAm = DateTime.UtcNow;
            if (angebot.VerkaufschanceId is { } chanceEinmal)
                await VerkaufschancenAutomatik.AngebotBestelltAsync(db, chanceEinmal, angebot.Id, kennung, ich, ct);
            await db.SaveChangesAsync(ct);
            return Ok(0);
        }

        if (angebot.Art == AngebotArt.Neu)
        {
            if (AbosController.Verlaengerung(daten.Verlaengerung) is not { } verlaengerung)
                return BadRequest("Die Verlängerung ist „automatisch“ oder „nur mit Bestellung“.");
            abo = new Abo
            {
                Probe = true,
                KundeId = angebot.KundeId,
                // Eine Nummer je Vorgang: Das Abo trägt die Kennung seines Angebots, am Stichtag die S-Nummer
                Nummer = kennung.Length <= 20 ? kennung : kennung[..20],
                Status = AboStatus.Laufend,
                IntervallMonate = angebot.LaufzeitMonate,
                Beginn = daten.Beginn,
                LaufzeitBeginn = daten.Beginn,
                NaechsteVerlaengerung = daten.Beginn.AddMonths(angebot.LaufzeitMonate),
                Auftragsdatum = heute,
                Verlaengerung = verlaengerung,
                Kundenreferenz = angebot.Kundenreferenz,
                Bestellnummer = bestellnummer,
                BestellnummerDauerhaft = verlaengerung == AboVerlaengerung.Automatisch && bestellnummer is not null && daten.BestellnummerDauerhaft,
                Preisangabe = angebot.Preisangabe,
                Steuerfall = angebot.Steuerfall,
                ZahlungszielTage = angebot.ZahlungszielTage,
                VerkaeuferId = angebot.VerkaeuferId,
                ErstelltAm = DateTime.UtcNow,
                ErstelltVonId = ich,
            };
            Uebernehmen(abo, laufende, daten.Beginn, null, angebot.Sprache);
            abo.Protokoll.Add(new AboProtokoll
            {
                Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
                Text = $"Angelegt aus Angebot {kennung} — Beginn {daten.Beginn:dd.MM.yyyy}, {laufende.Count} laufende {(laufende.Count == 1 ? "Position" : "Positionen")}" +
                       (bestellnummer is null ? "" : $", Bestellnummer {bestellnummer}{(abo.BestellnummerDauerhaft ? " (gilt dauerhaft)" : "")}") + hinweisEinmalig,
            });
            db.Abos.Add(abo);
            angebot.Abo = abo;
        }
        else
        {
            var gefunden = angebot.AboId is { } aboId
                ? await db.Abos.IgnoreQueryFilters().Include(a => a.Positionen).Include(a => a.ErneuerungsAufgabe)
                    .FirstOrDefaultAsync(a => a.Id == aboId, ct)
                : null;
            if (gefunden is null)
                return BadRequest("Das Abo zu diesem Angebot gibt es nicht mehr.");
            abo = gefunden;
            if (!abo.Probe)
                return BadRequest("Dieses Abo führt bis zur Umstellung Odoo. Das Angebot dient zum Durchspielen — bestellt wird bis dahin in Odoo.");
            if (abo.Status != AboStatus.Laufend)
                return BadRequest("Das Abo läuft nicht mehr.");

            if (angebot.Art == AngebotArt.Erweiterung)
            {
                if (laufende.Count == 0 && einmalige == 0)
                    return BadRequest("Das Angebot hat keine Positionen.");
                if (abo.NaechsteVerlaengerung is { } termin && daten.Beginn >= termin)
                    return BadRequest($"Der Beginn liegt nicht vor der Verlängerung am {termin:dd.MM.yyyy} — das wäre eine Erneuerung.");
                if (abo.Beginn is { } aboBeginn && daten.Beginn < aboBeginn)
                    return BadRequest("Der Beginn liegt vor dem Beginn des Abos.");
                // Keine halben Monate (MP 15.12.2026): Die Erweiterung gilt ab dem Beginn des Abo-Monats, in den der Tag fällt
                var ab = abo.NaechsteVerlaengerung is { } grenze ? AboRegeln.MonatsBeginn(daten.Beginn, grenze) : daten.Beginn;
                if (abo.Beginn is { } frueh && ab < frueh)
                    ab = frueh;
                // Abzugspositionen kommen nicht ins Abo: Sie beenden die Position, die sie ersetzen
                var ersetzt = new List<string>();
                foreach (var abzug in laufende.Where(p => p.KatalogSchluessel?.StartsWith(AngebotRegeln.AbzugPraefix) == true).ToList())
                {
                    laufende.Remove(abzug);
                    var schluessel = abzug.KatalogSchluessel![AngebotRegeln.AbzugPraefix.Length..];
                    foreach (var alt in abo.Positionen.Where(p => p.KatalogSchluessel == schluessel && (p.GueltigBis is null || p.GueltigBis >= ab)))
                    {
                        alt.GueltigBis = ab.AddDays(-1);
                        ersetzt.Add(alt.Produkt);
                    }
                }
                Uebernehmen(abo, laufende, ab, ab, angebot.Sprache);
                var monate = AboRegeln.Restmonate(ab, abo.NaechsteVerlaengerung, abo.IntervallMonate);
                abo.Protokoll.Add(new AboProtokoll
                {
                    Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
                    Text = $"Erweiterung (Upsell) aus Angebot {kennung} ab {ab:dd.MM.yyyy}: " +
                           string.Join(", ", laufende.Select(p => p.Bezeichnung)) +
                           (ersetzt.Count > 0 ? $" — ersetzt: {string.Join(", ", ersetzt.Distinct())}" : "") +
                           (laufende.Count > 0 ? $" — anteilig für {monate} {(monate == 1 ? "Monat" : "Monate")} bis zur Verlängerung" : "") +
                           (bestellnummer is null ? "" : $"\nBestellnummer der Erweiterung: {bestellnummer}") + hinweisEinmalig,
                });
            }
            else
            {
                if (laufende.Count == 0)
                    return BadRequest("Eine Erneuerung braucht laufende Positionen.");
                if (abo.Verlaengerung == AboVerlaengerung.NurMitBestellung && bestellnummer is null)
                    return BadRequest("Dieses Abo verlängert sich nur mit Bestellung — bitte die neue Bestellnummer des Kunden eintragen.");
                var termin = abo.NaechsteVerlaengerung ?? daten.Beginn;
                // Was bisher gilt, endet am Tag vor der Verlängerung; ab dann gelten die Positionen des Angebots
                // Was unverändert weiterläuft, bleibt einfach stehen — sonst stünde jede Position doppelt da.
                var neue = laufende.ToList();
                foreach (var p in abo.Positionen.Where(p => p.GueltigBis is null || p.GueltigBis >= termin).ToList())
                {
                    var gleich = p.GueltigBis is null
                        ? neue.FirstOrDefault(n => n.BefristetMonate is null && n.Bezeichnung == p.Produkt && n.Menge == p.Menge
                                                   && n.Einzelpreis == p.Einzelpreis && n.Beschreibung == p.Beschreibung)
                        : null;
                    if (gleich is not null)
                        neue.Remove(gleich);
                    else if (p.GueltigAb is { } ab && ab >= termin)
                        abo.Positionen.Remove(p);
                    else
                        p.GueltigBis = termin.AddDays(-1);
                }
                Uebernehmen(abo, neue, termin, termin, angebot.Sprache);
                if (bestellnummer is not null)
                {
                    if (abo.BestellnummerDauerhaft)
                        abo.Bestellnummer = bestellnummer;
                    else
                        abo.FolgeBestellnummer = bestellnummer;
                }
                AboUeberwachung.BestellungEingegangen(abo, ich);
                abo.Protokoll.Add(new AboProtokoll
                {
                    Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
                    Text = $"Erneuerung aus Angebot {kennung} für den Zeitraum ab {termin:dd.MM.yyyy}" +
                           (bestellnummer is null ? "" : $", Bestellnummer {bestellnummer}") +
                           (neue.Count == 0 ? " — Positionen unverändert" : $" — {neue.Count} {(neue.Count == 1 ? "Position" : "Positionen")} neu oder geändert") +
                           hinweisEinmalig,
                });
            }
        }

        angebot.BestelltAm = DateTime.UtcNow;
        // An der Verkaufschance nur vermerken — abgeschlossen wird sie von Hand (MP 17.12.2026)
        if (angebot.VerkaufschanceId is { } chanceBestellt)
            await VerkaufschancenAutomatik.AngebotBestelltAsync(db, chanceBestellt, angebot.Id, kennung, ich, ct);
        await db.SaveChangesAsync(ct);
        return Ok(abo.Id);
    }

    /// <summary>
    /// Nimmt die Bestellung eines Einmalangebots zurück — solange es noch auf keiner Rechnung steht.
    /// Ein Angebot mit Abo nimmt man zurück, indem man das Probe-Abo löscht.
    /// </summary>
    [HttpDelete("{id:int}/bestellt")]
    public async Task<IActionResult> BestellungZuruecknehmen(int id, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Angebote anlegen und ändern dürfen Vertrieb und Admin.");
        var angebot = await db.Angebote.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (angebot is null)
            return NotFound();
        if (angebot.BestelltAm is null)
            return BadRequest("Dieses Angebot ist nicht bestellt.");
        if (angebot.AboId is not null)
            return BadRequest("Aus diesem Angebot ist ein Abo geworden. Zum Zurücknehmen das Probe-Abo löschen.");
        if (!string.IsNullOrWhiteSpace(angebot.Nummer))
            return BadRequest("Eine Bestellung mit Angebotsnummer lässt sich nicht zurücknehmen.");
        if (angebot.EinmaligBerechnet)
            return BadRequest("Zu dieser Bestellung gibt es schon eine Rechnung — bitte zuerst den Rechnungslauf zurücknehmen oder die Rechnung stornieren.");
        angebot.BestelltAm = null;
        angebot.Bestellnummer = null;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Laufende Positionen des Angebots ins Abo; eine Befristung zählt ab <paramref name="start"/>.</summary>
    private static void Uebernehmen(Abo abo, List<AngebotPosition> laufende, DateOnly start, DateOnly? gueltigAb, string sprache)
    {
        var nr = abo.Positionen.Count == 0 ? 0 : abo.Positionen.Max(p => p.Reihenfolge);
        foreach (var p in laufende)
        {
            abo.Positionen.Add(new AboPosition
            {
                Reihenfolge = ++nr,
                KatalogSchluessel = p.KatalogSchluessel,
                Produkt = p.Bezeichnung,
                Beschreibung = p.Beschreibung,
                Menge = p.Menge,
                Einzelpreis = p.Einzelpreis,
                GueltigAb = gueltigAb,
                GueltigBis = p.BefristetMonate is { } monate ? start.AddMonths(monate).AddDays(-1) : null,
            });
            // Der Rabatt ist im Abo eine eigene negative Position — dauerhaft oder bis zu seinem Ende. So steht er
            // auf jeder Rechnung, und der Rechnungslauf rechnet ihn wie jede andere Position.
            var rabatt = AngebotRegeln.RabattBetrag(p.Menge, p.Einzelpreis, p.Rabatt, p.RabattWert);
            if (rabatt == 0)
                continue;
            abo.Positionen.Add(new AboPosition
            {
                Reihenfolge = ++nr,
                KatalogSchluessel = p.KatalogSchluessel is { } schluessel ? VorgangsHilfen.Kuerzen("rabatt." + schluessel, 120) : "rabatt",
                Produkt = AngebotRegeln.RabattText(sprache, p.Rabatt, p.RabattWert, p.RabattMonate, p.Bezeichnung),
                Menge = 1,
                Einzelpreis = -rabatt,
                GueltigAb = gueltigAb,
                GueltigBis = AngebotRegeln.RabattDauer(p.BefristetMonate, p.RabattMonate) is { } dauer ? start.AddMonths(dauer).AddDays(-1) : null,
            });
        }
    }

    /// <summary>
    /// Das Abo, auf das sich eine Erweiterung oder Erneuerung bezieht, samt dem Satz für den
    /// Standardtext. Die Erweiterung rechnet anteilig nach Monaten ab dem Angebotsdatum bis zur
    /// Verlängerung; verbindlich wird der Beginn erst mit der Bestellung.
    /// </summary>
    private async Task<(Abo? Abo, int? Restmonate, string? Text)> BezugAsync(
        Angebot a, List<AngebotPosition> positionen, CancellationToken ct)
    {
        if (a.AboId is not { } aboId)
            return (null, null, null);
        var abo = await db.Abos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == aboId, ct);
        if (abo is null || a.Art == AngebotArt.Neu)
            return (abo, null, null);
        int? restmonate = a.Art == AngebotArt.Erweiterung
            ? AboRegeln.Restmonate(a.Angebotsdatum, abo.NaechsteVerlaengerung, abo.IntervallMonate)
            : null;
        var anteilig = restmonate is { } monate
            ? AngebotRegeln.Summen(Rechenzeilen(positionen),
                a.Preisangabe, a.Steuerfall, monate).Jahresbetrag
            : 0m;
        return (abo, restmonate,
            AngebotRegeln.BezugText(a.Sprache, a.Art, abo.Nummer, abo.NaechsteVerlaengerung, restmonate ?? 0, anteilig, abo.IntervallMonate));
    }

    private static IEnumerable<(decimal Menge, decimal Einzelpreis, bool Einmalig, int? BefristetMonate)> Rechenzeilen(IEnumerable<AngebotPosition> positionen) =>
        AngebotRegeln.Rechenzeilen(positionen.Select(p => (p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate, p.Rabatt, p.RabattWert, p.RabattMonate)));

    private static string Text(AngebotRabatt r) => r switch
    {
        AngebotRabatt.Prozent => "prozent",
        AngebotRabatt.Betrag => "betrag",
        _ => "",
    };

    private static AngebotRabatt? Rabatt(string? text) => text switch
    {
        null or "" => AngebotRabatt.Keiner,
        "prozent" => AngebotRabatt.Prozent,
        "betrag" => AngebotRabatt.Betrag,
        _ => null,
    };

    internal static string Text(AngebotArt art) => art switch
    {
        AngebotArt.Erweiterung => "erweiterung",
        AngebotArt.Erneuerung => "erneuerung",
        _ => "neu",
    };

    private static AngebotArt? Art(string? text) => text switch
    {
        null or "" or "neu" => AngebotArt.Neu,
        "erweiterung" => AngebotArt.Erweiterung,
        "erneuerung" => AngebotArt.Erneuerung,
        _ => null,
    };

    private static string Text(AngebotPreisangabe p) => p == AngebotPreisangabe.JeJahr ? "jahr" : "monat";

    private static AngebotPreisangabe? Preisangabe(string? text) => text switch
    {
        "monat" => AngebotPreisangabe.JeMonat,
        "jahr" => AngebotPreisangabe.JeJahr,
        _ => null,
    };

    private static string Text(AngebotSteuerfall s) => s switch
    {
        AngebotSteuerfall.EuAusland => "eu",
        AngebotSteuerfall.Drittland => "drittland",
        _ => "inland",
    };

    private static AngebotSteuerfall? Steuerfall(string? text) => text switch
    {
        "inland" => AngebotSteuerfall.Inland,
        "eu" => AngebotSteuerfall.EuAusland,
        "drittland" => AngebotSteuerfall.Drittland,
        _ => null,
    };

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
