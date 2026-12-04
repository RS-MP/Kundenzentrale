using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Kopf der Kundenakte (Entscheidung 23.10.2026, Mockup akte-ueberblick.html):
/// „Was lief zuletzt?" mit Wer-mit-wem, offene Aufgaben, Vereinbarungen und das
/// manuelle Erfassen von Notizen, Telefonaten und Terminen mit mehreren Teilnehmern.
/// Zugriff: jeder aktive Mitarbeiter (Fallback-Policy).
/// </summary>
[ApiController]
[Route("api/kunden")]
public class AkteController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, AufgabenDienst aufgaben) : ControllerBase
{
    private const int MaxTage = 3650;

    // --- Überblick -------------------------------------------------------------------

    [HttpGet("{id:int}/ueberblick")]
    public async Task<ActionResult<AkteUeberblick>> Ueberblick(int id, [FromQuery] int tage = 30, CancellationToken ct = default)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        tage = Math.Clamp(tage, 1, MaxTage);
        var seit = DateTime.UtcNow.Date.AddDays(-tage);

        // Kontakt = Kommunikation mit Beteiligten auf beiden Seiten (Notiz, Mail, Anruf, Termin, Aufgabe)
        var roh = await db.Aktivitaeten.AsNoTracking()
            .Where(a => a.KundeId == id && a.Zeitpunkt >= seit && a.Stufe == AktivitaetsStufe.Wesentlich
                        && (a.Typ == AktivitaetsTyp.EMail || a.Typ == AktivitaetsTyp.Notiz || a.Typ == AktivitaetsTyp.Anruf
                            || a.Typ == AktivitaetsTyp.Termin || a.Typ == AktivitaetsTyp.Aufgabe))
            .OrderByDescending(a => a.Zeitpunkt)
            .Select(a => new
            {
                a.Id, a.Zeitpunkt, a.Typ, a.Richtung, a.AutorName, a.Betreff,
                Autor = a.Mitarbeiter == null ? null : new TeilnehmerRoh(TeilnehmerSeite.Rausoft, a.MitarbeiterId, a.Mitarbeiter.Anzeigename,
                    a.Mitarbeiter.Bereich != null ? a.Mitarbeiter.Bereich.Name : null, null, null, null, null, null, null),
                Ap = a.Ansprechpartner == null ? null : new TeilnehmerRoh(TeilnehmerSeite.Kunde, null, null, null, a.AnsprechpartnerId,
                    a.Ansprechpartner.Anrede, a.Ansprechpartner.Vorname, a.Ansprechpartner.Nachname, a.Ansprechpartner.Position, null),
                Teilnehmer = a.Teilnehmer.Select(t => new TeilnehmerRoh(t.Seite, t.MitarbeiterId,
                    t.Mitarbeiter != null ? t.Mitarbeiter.Anzeigename : null,
                    t.Mitarbeiter != null && t.Mitarbeiter.Bereich != null ? t.Mitarbeiter.Bereich.Name : null,
                    t.AnsprechpartnerId,
                    t.Ansprechpartner != null ? t.Ansprechpartner.Anrede : null,
                    t.Ansprechpartner != null ? t.Ansprechpartner.Vorname : null,
                    t.Ansprechpartner != null ? t.Ansprechpartner.Nachname : null,
                    t.Ansprechpartner != null ? t.Ansprechpartner.Position : null,
                    t.Name)).ToList(),
            })
            .ToListAsync(ct);

        var rausoft = new Dictionary<string, AktePerson>();
        var kunde = new Dictionary<string, AktePerson>();
        var zellen = new Dictionary<(string, string), (int Anzahl, DateTime Zuletzt)>();
        LetzterKontakt? letzter = null;
        var letzte = new List<KontaktZeile>();
        var jePerson = new Dictionary<string, (int Anzahl, DateTime Zuletzt)>();
        var kontakte = 0;
        foreach (var a in roh)
        {
            var (r, k) = AkteTeilnehmer.Seiten(a.Autor, a.Ap, a.AutorName, a.Richtung, a.Teilnehmer);
            if (r.Count == 0 || k.Count == 0)
                continue;
            kontakte++;
            letzter ??= new LetzterKontakt(a.Zeitpunkt, ArtText(a.Typ), r, k);
            if (letzte.Count < LetzteGespraeche)
                letzte.Add(new KontaktZeile(a.Id, a.Zeitpunkt, ArtText(a.Typ), Kuerzen(a.Betreff, 160), r, k));
            foreach (var p in r) rausoft.TryAdd(p.Schluessel, p);
            foreach (var p in k)
            {
                kunde.TryAdd(p.Schluessel, p);
                // roh ist absteigend sortiert: der erste Treffer ist der jüngste
                jePerson[p.Schluessel] = jePerson.TryGetValue(p.Schluessel, out var bisher)
                    ? (bisher.Anzahl + 1, bisher.Zuletzt)
                    : (1, a.Zeitpunkt);
            }
            foreach (var pr in r)
                foreach (var pk in k)
                {
                    var schluessel = (pr.Schluessel, pk.Schluessel);
                    zellen[schluessel] = zellen.TryGetValue(schluessel, out var z)
                        ? (z.Anzahl + 1, z.Zuletzt > a.Zeitpunkt ? z.Zuletzt : a.Zeitpunkt)
                        : (1, a.Zeitpunkt);
                }
        }

        var heute = DateOnly.FromDateTime(DateTime.Now);
        // Wartet auf Kunden: maßgeblich ist die Wiedervorlage statt der Frist
        var offeneAufgaben = await db.Aufgaben.AsNoTracking()
            .Where(t => t.KundeId == id)
            .Where(Aufgabe.IstOffen)
            .Select(t => t.Status == AufgabenStatus.WartetAufKunden ? t.Wiedervorlage : t.Faellig).ToListAsync(ct);
        var vereinbarungenOffen = await db.Vereinbarungen.CountAsync(v => v.KundeId == id && !v.Erledigt, ct);

        // Spalten/Zeilen nach Aktivität sortiert (wer am häufigsten beteiligt ist, zuerst)
        int Gewicht(string schluessel, bool istRausoft) =>
            zellen.Where(z => (istRausoft ? z.Key.Item1 : z.Key.Item2) == schluessel).Sum(z => z.Value.Anzahl);
        return Ok(new AkteUeberblick(
            tage, kontakte, letzter,
            rausoft.Values.OrderByDescending(p => Gewicht(p.Schluessel, true)).ToList(),
            kunde.Values.OrderByDescending(p => Gewicht(p.Schluessel, false)).ToList(),
            zellen.Select(z => new GespraechsZelle(z.Key.Item1, z.Key.Item2, z.Value.Anzahl, z.Value.Zuletzt)).ToList(),
            offeneAufgaben.Count,
            offeneAufgaben.Count(f => f is not null && f < heute),
            vereinbarungenOffen,
            letzte,
            kunde.Values
                .Select(p => new PersonKontakt(p, jePerson[p.Schluessel].Anzahl, jePerson[p.Schluessel].Zuletzt,
                    zellen.Where(z => z.Key.Item2 == p.Schluessel)
                        .OrderByDescending(z => z.Value.Zuletzt).ThenByDescending(z => z.Value.Anzahl)
                        .Select(z => rausoft[z.Key.Item1]).Take(2).ToList()))
                .OrderByDescending(p => p.Zuletzt)
                .ToList()));
    }

    private const int LetzteGespraeche = 3;

    private static string ArtText(AktivitaetsTyp typ) => typ switch
    {
        AktivitaetsTyp.EMail => "E-Mail",
        AktivitaetsTyp.Anruf => "Telefonat",
        AktivitaetsTyp.Termin => "Termin",
        AktivitaetsTyp.Aufgabe => "Aufgabe",
        _ => "Notiz",
    };

    // --- Achtung-Hinweise ----------------------------------------------------------------

    /// <summary>
    /// Hinweise am Kunden, die jeder sehen muss, der mit ihm zu tun hat. Zuerst die automatischen
    /// Sperren (unterschriebener Vertrag fehlt — z. B. „World-Check-Daten noch nicht freischalten“),
    /// dann die von Hand gesetzten, ältester zuerst.
    /// </summary>
    [HttpGet("{id:int}/hinweise")]
    public async Task<ActionResult<List<KundenHinweisEintrag>>> Hinweise(int id, [FromServices] FreigabesperrenDienst sperren, CancellationToken ct)
    {
        var jetzt = DateTime.UtcNow;
        var liste = (await sperren.FuerKundenAsync([id], ct))[id]
            .Select(s => new KundenHinweisEintrag(0, s.Text, jetzt, null, s.VorgangId, s.Vorgang))
            .ToList();
        liste.AddRange(await db.KundenHinweise.AsNoTracking()
            .Where(h => h.KundeId == id)
            .OrderBy(h => h.ErstelltAm).ThenBy(h => h.Id)
            .Select(h => new KundenHinweisEintrag(h.Id, h.Text, h.ErstelltAm, h.ErstelltVon != null ? h.ErstelltVon.Anzeigename : null, null, null))
            .ToListAsync(ct));
        return Ok(liste);
    }

    /// <summary>Hinweis setzen — jeder aktive Mitarbeiter; wer es war, steht im Verlauf.</summary>
    [HttpPost("{id:int}/hinweise")]
    public async Task<ActionResult<int>> HinweisAnlegen(int id, KundenHinweisAnlegen daten, CancellationToken ct)
    {
        var text = (daten.Text ?? "").Trim();
        if (text.Length == 0)
            return BadRequest("Bitte den Hinweis eingeben.");
        if (text.Length > KundenHinweis.MaxLaenge)
            return BadRequest($"Der Hinweis ist zu lang (höchstens {KundenHinweis.MaxLaenge} Zeichen) — ein Hinweis soll auf einen Blick lesbar sein.");
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        if (await db.KundenHinweise.CountAsync(h => h.KundeId == id, ct) >= KundenHinweis.MaxJeKunde)
            return BadRequest($"Am Kunden stehen schon {KundenHinweis.MaxJeKunde} Hinweise — bitte erst einen überholten entfernen.");

        var ich = await angemeldet.IdAsync(ct);
        var hinweis = new KundenHinweis { KundeId = id, Text = text, ErstelltAm = DateTime.UtcNow, ErstelltVonId = ich };
        db.KundenHinweise.Add(hinweis);
        HinweisImVerlauf(id, ich, "Hinweis für alle gesetzt", text);
        await db.SaveChangesAsync(ct);
        return Ok(hinweis.Id);
    }

    [HttpDelete("hinweise/{hinweisId:int}")]
    public async Task<IActionResult> HinweisEntfernen(int hinweisId, CancellationToken ct)
    {
        var hinweis = await db.KundenHinweise.FirstOrDefaultAsync(h => h.Id == hinweisId, ct);
        if (hinweis is null)
            return NotFound();
        db.KundenHinweise.Remove(hinweis);
        HinweisImVerlauf(hinweis.KundeId, await angemeldet.IdAsync(ct), "Hinweis für alle entfernt", hinweis.Text);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Setzen und Entfernen stehen im Verlauf — so bleibt nachvollziehbar, wer was wann angeordnet oder aufgehoben hat.</summary>
    private void HinweisImVerlauf(int kundeId, int? mitarbeiterId, string betreff, string text) =>
        db.Aktivitaeten.Add(new Aktivitaet
        {
            KundeId = kundeId,
            Typ = AktivitaetsTyp.Notiz,
            Zeitpunkt = DateTime.UtcNow,
            MitarbeiterId = mitarbeiterId,
            Richtung = AktivitaetsRichtung.Intern,
            Betreff = betreff,
            Inhalt = text,
        });

    // --- Aufgaben ----------------------------------------------------------------------

    /// <summary>
    /// Offene Aufgaben des Kunden und die der letzten 7 Tage erledigten (zum Nachvollziehen).
    /// Vorgangsschritte erscheinen erst, wenn sie dran sind (nicht gesperrt), entfallene nie.
    /// </summary>
    [HttpGet("{id:int}/aufgaben")]
    public async Task<ActionResult<List<AufgabeEintrag>>> Aufgaben(int id, CancellationToken ct)
    {
        var grenze = DateTime.UtcNow.AddDays(-7);
        var liste = await db.Aufgaben.AsNoTracking()
            .Where(a => a.KundeId == id && a.Status != AufgabenStatus.Entfallen
                        && (a.Status != AufgabenStatus.Erledigt || a.ErledigtAm >= grenze))
            .Where(a => a.WartetAufId == null
                        || a.WartetAuf!.Status == AufgabenStatus.Erledigt || a.WartetAuf.Status == AufgabenStatus.Entfallen)
            .Select(a => new
            {
                a.Id, a.Titel, a.Art, a.Beschreibung, a.Status, a.Bezug, a.StrangSchluessel, a.Quelle, a.ErledigtAm, a.VorgangId,
                a.ErstelltVonId, a.ZustaendigId, a.OdooId, a.ZustaendigBereichId, a.ErstelltAm,
                a.NeuesFuerErstellerSeit, a.NeuesFuerZustaendigSeit,
                ErstelltVon = a.ErstelltVon != null ? a.ErstelltVon.Anzeigename : null,
                PersonBereichId = a.Zustaendig != null ? a.Zustaendig.BereichId : null,
                Faellig = a.Status == AufgabenStatus.WartetAufKunden ? a.Wiedervorlage : a.Faellig,
                Person = a.Zustaendig != null ? a.Zustaendig.Anzeigename : null,
                PersonBereich = a.Zustaendig != null && a.Zustaendig.Bereich != null ? a.Zustaendig.Bereich.Name : null,
                Pool = a.ZustaendigBereich != null ? a.ZustaendigBereich.Name : null,
                a.ZustaendigName,
            })
            .ToListAsync(ct);

        // Was im Vorgang geschrieben wurde, soll jeder in der Akte sofort sehen:
        // Hinweis und letzte Nachricht einmal je Vorgang, am ersten offenen Schritt
        var vorgangIds = liste.Where(a => a.VorgangId != null && a.Status != AufgabenStatus.Erledigt)
            .Select(a => a.VorgangId!.Value).Distinct().ToList();
        var hinweise = await db.Vorgaenge.AsNoTracking()
            .Where(v => vorgangIds.Contains(v.Id) && v.Hinweis != null)
            .ToDictionaryAsync(v => v.Id, v => v.Hinweis!, ct);
        var nachrichten = (await db.Aktivitaeten.AsNoTracking()
                .Where(a => a.VerweisTyp == AktivitaetsVerweisTyp.Vorgang && a.VerweisId != null && vorgangIds.Contains(a.VerweisId.Value)
                            && a.Inhalt != null && a.MitarbeiterId != null
                            && (a.Typ == AktivitaetsTyp.Notiz || a.Betreff.StartsWith("Schritt erledigt:")
                                || a.Betreff.StartsWith("Wartet auf Kunden")))
                .OrderByDescending(a => a.Zeitpunkt)
                .Select(a => new { VorgangId = a.VerweisId!.Value, a.Zeitpunkt, Von = a.Mitarbeiter!.Anzeigename, a.Betreff, a.Inhalt })
                .ToListAsync(ct))
            .GroupBy(n => n.VorgangId)
            .ToDictionary(g => g.Key, g => g.First());

        var betrachter = await aufgaben.BetrachterAsync(ct);
        var verlauf = await aufgaben.VerlaufAsync(liste.Where(a => a.VorgangId == null).Select(a => a.Id).ToList(), ct);
        var gezeigt = new HashSet<int>();
        return Ok(liste
            .OrderBy(a => a.Status == AufgabenStatus.Erledigt)
            .ThenBy(a => a.Faellig ?? DateOnly.MaxValue)
            .Select(a =>
            {
                var erster = a.VorgangId is { } vid && a.Status != AufgabenStatus.Erledigt && gezeigt.Add(vid);
                var n = erster ? nachrichten.GetValueOrDefault(a.VorgangId!.Value) : null;
                var lage = new AufgabenLage(a.VorgangId, a.OdooId, a.ErstelltVonId, a.ZustaendigId, a.ZustaendigBereichId, a.PersonBereichId);
                var erledigt = a.Status == AufgabenStatus.Erledigt;
                var rechte = a.VorgangId is null ? AufgabenDienst.Rechte(lage, betrachter, erledigt) : null;
                return new AufgabeEintrag(a.Id, a.Titel, a.Art, a.Beschreibung, a.Faellig,
                    a.Person ?? (a.Pool is not null ? $"Pool {a.Pool}" : a.ZustaendigName),
                    a.Person is not null ? a.PersonBereich : a.Pool,
                    a.Person is null && a.Pool is not null,
                    a.Status == AufgabenStatus.Erledigt, a.Bezug, a.StrangSchluessel,
                    a.Quelle == AktivitaetsQuelle.OdooImport ? "Odoo" : "Kundenzentrale", a.ErledigtAm,
                    a.VorgangId, a.Status == AufgabenStatus.WartetAufKunden,
                    erster ? hinweise.GetValueOrDefault(a.VorgangId!.Value) : null,
                    n is null ? null : new VorgangNachricht(n.Zeitpunkt, n.Von, n.Betreff, Kuerzen(n.Inhalt!, 400)),
                    rechte is { Auftrag: true } or { Steuern: true },
                    rechte is { Loeschen: true },
                    rechte,
                    a.ErstelltVon,
                    a.VorgangId is null && a.OdooId is null ? a.ErstelltAm : null,
                    a.VorgangId is null && AufgabenDienst.NeuFuer(lage, betrachter, erledigt, a.NeuesFuerErstellerSeit, a.NeuesFuerZustaendigSeit),
                    verlauf[a.Id].ToList() is { Count: > 0 } v ? v : null);
            })
            .ToList());
    }

    [HttpPost("{id:int}/aufgaben")]
    public async Task<ActionResult<int>> AufgabeAnlegen(int id, AufgabeAnlegen anlage, CancellationToken ct)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        if (await AufgabePruefenAsync(anlage, null, null, ct) is { } fehler)
            return BadRequest(fehler);
        var vorgang = await VorgangPruefenAsync(id, anlage.Vorgang, ct);
        var ich = await AktuellerMitarbeiterId(ct);

        var aufgabe = new Aufgabe
        {
            // Wer eine Aufgabe von jemand anderem bekommt, sieht sie als „Neu“
            NeuesFuerZustaendigSeit = anlage.ZustaendigId == ich && ich is not null ? null : DateTime.UtcNow,
            KundeId = id,
            Titel = anlage.Titel.Trim(),
            Art = ArtOderStandard(anlage.Art),
            Beschreibung = BeschreibungOderNull(anlage.Beschreibung),
            Faellig = anlage.Faellig,
            ZustaendigId = anlage.ZustaendigId,
            ZustaendigBereichId = anlage.ZustaendigBereichId,
            Bezug = vorgang?.Name,
            StrangSchluessel = vorgang?.Schluessel,
            ErstelltAm = DateTime.UtcNow,
            // Immer das angemeldete Konto — im Namen eines anderen lässt sich keine Aufgabe anlegen
            ErstelltVonId = ich,
        };
        db.Aufgaben.Add(aufgabe);
        await db.SaveChangesAsync(ct);
        return Ok(aufgabe.Id);
    }

    /// <summary>
    /// Erledigen bzw. wieder öffnen. Beim Erledigen entsteht ein Verlaufseintrag „Aufgabe erledigt".
    /// Aus Odoo übernommene Aufgaben werden nur hier erledigt — Odoo selbst bleibt unverändert.
    /// </summary>
    [HttpPut("aufgaben/{aufgabeId:int}/erledigt")]
    public async Task<IActionResult> AufgabeErledigt(int aufgabeId, ErledigtSetzen setzen, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == aufgabeId, ct);
        if (aufgabe is null)
            return NotFound();
        if (aufgabe.VorgangId is not null)
            return BadRequest("Vorgangsschritte werden im Vorgang erledigt (Pflichtfelder, Weitergabe an den nächsten Bereich).");
        var betrachter = await aufgaben.BetrachterAsync(ct);
        var lage = await aufgaben.LageAsync(aufgabe, ct);
        if (!AufgabenRegeln.DarfErledigen(lage, betrachter))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Erledigen darf, bei wem die Aufgabe liegt oder wer sie angelegt hat. Als Vertretung bitte erst übernehmen.");
        var ich = betrachter.Id;
        var eigene = AufgabenRegeln.IstEigene(lage);
        var warErledigt = aufgabe.Status == AufgabenStatus.Erledigt;
        if (setzen.Erledigt && !warErledigt)
        {
            aufgabe.Status = AufgabenStatus.Erledigt;
            aufgabe.ErledigtAm = DateTime.UtcNow;
            aufgabe.ErledigtVonId = ich;
            if (eigene)
                aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Erledigt, "Aufgabe erledigt");
            if (aufgabe.KundeId is { } kundeId)
            {
                var eintrag = new Aktivitaet
                {
                    KundeId = kundeId,
                    Typ = AktivitaetsTyp.Aufgabe,
                    Zeitpunkt = DateTime.UtcNow,
                    MitarbeiterId = ich,
                    Richtung = AktivitaetsRichtung.Intern,
                    Betreff = Kuerzen($"Aufgabe erledigt: {aufgabe.Titel}", 300),
                    Inhalt = aufgabe.Beschreibung,
                    Bezug = aufgabe.Bezug,
                    StrangSchluessel = aufgabe.StrangSchluessel,
                    StrangName = aufgabe.Bezug,
                };
                if (ich is not null)
                    eintrag.Teilnehmer.Add(new AktivitaetTeilnehmer { Seite = TeilnehmerSeite.Rausoft, MitarbeiterId = ich });
                db.Aktivitaeten.Add(eintrag);
            }
        }
        else if (!setzen.Erledigt && warErledigt)
        {
            aufgabe.Status = AufgabenStatus.Offen;
            aufgabe.ErledigtAm = null;
            aufgabe.ErledigtVonId = null;
            if (eigene)
                aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.WiederGeoeffnet, "Aufgabe wieder geöffnet");
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Eine in der Kundenzentrale angelegte Aufgabe zum Bearbeiten (<see cref="AufgabenRegeln"/>).</summary>
    [HttpGet("aufgaben/{aufgabeId:int}")]
    public async Task<ActionResult<AufgabeDetail>> AufgabeLesen(int aufgabeId, CancellationToken ct)
    {
        var a = await db.Aufgaben.AsNoTracking()
            .Where(x => x.Id == aufgabeId && x.VorgangId == null && x.OdooId == null && x.Status != AufgabenStatus.Entfallen)
            .Select(x => new
            {
                Detail = new AufgabeDetail(x.Id, x.KundeId, x.Titel, x.Art, x.Beschreibung, x.Faellig,
                    x.ZustaendigId, x.ZustaendigBereichId, x.Zustaendig != null ? x.Zustaendig.Anzeigename : x.ZustaendigName,
                    x.StrangSchluessel, x.Bezug, true, true),
                x.ErstelltVonId,
                PersonBereichId = x.Zustaendig != null ? x.Zustaendig.BereichId : null,
            })
            .FirstOrDefaultAsync(ct);
        if (a is null)
            return NotFound();
        var lage = new AufgabenLage(null, null, a.ErstelltVonId, a.Detail.ZustaendigId, a.Detail.ZustaendigBereichId, a.PersonBereichId);
        var betrachter = await aufgaben.BetrachterAsync(ct);
        return Ok(a.Detail with
        {
            DarfAuftrag = AufgabenRegeln.DarfAuftragAendern(lage, betrachter),
            DarfSteuern = AufgabenRegeln.DarfSteuern(lage, betrachter),
        });
    }

    /// <summary>
    /// Aufgabe ändern — nur offene, in der Kundenzentrale angelegte ohne Vorgang. Aus Odoo
    /// übernommene Aufgaben gleicht der Odoo-Import ab; Änderungen hier würden ihn aushebeln.
    /// </summary>
    [HttpPut("aufgaben/{aufgabeId:int}")]
    public async Task<IActionResult> AufgabeAendern(int aufgabeId, AufgabeAnlegen daten, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == aufgabeId && a.Status != AufgabenStatus.Entfallen, ct);
        if (aufgabe is null)
            return NotFound();
        if (NichtAenderbar(aufgabe) is { } grund)
            return BadRequest(grund);
        if (aufgabe.Status == AufgabenStatus.Erledigt)
            return BadRequest("Die Aufgabe ist erledigt — zum Ändern bitte erst wieder öffnen.");
        if (await AufgabePruefenAsync(daten, aufgabe.ZustaendigId, aufgabe.ZustaendigBereichId, ct) is { } fehler)
            return BadRequest(fehler);
        if (daten.Anmerkung is { Length: > MaxBeschreibung })
            return BadRequest($"Die Anmerkung ist zu lang (höchstens {MaxBeschreibung} Zeichen).");

        var titel = daten.Titel.Trim();
        var art = ArtOderStandard(daten.Art);
        var beschreibung = BeschreibungOderNull(daten.Beschreibung);
        var schluessel = string.IsNullOrWhiteSpace(daten.Vorgang) ? null : daten.Vorgang;
        var auftragGeaendert = titel != aufgabe.Titel || art != ArtOderStandard(aufgabe.Art)
                               || beschreibung != aufgabe.Beschreibung || schluessel != aufgabe.StrangSchluessel;
        var terminGeaendert = daten.Faellig != aufgabe.Faellig;
        var zustaendigGeaendert = aufgabe.ZustaendigId != daten.ZustaendigId || aufgabe.ZustaendigBereichId != daten.ZustaendigBereichId;

        // Der Auftrag gehört dem, der ihn angelegt hat; Termin und Zuständigkeit auch dem Zuständigen (AufgabenRegeln)
        var betrachter = await aufgaben.BetrachterAsync(ct);
        var lage = await aufgaben.LageAsync(aufgabe, ct);
        if (auftragGeaendert && !AufgabenRegeln.DarfAuftragAendern(lage, betrachter))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Titel, Beschreibung, Art und Vorgang ändert nur, wer die Aufgabe angelegt hat (oder ein Admin). Für eine Rückfrage bitte eine Notiz an die Aufgabe schreiben.");
        if ((terminGeaendert || zustaendigGeaendert) && !AufgabenRegeln.DarfSteuern(lage, betrachter))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Termin und Zuständigkeit ändert, bei wem die Aufgabe liegt oder wer sie angelegt hat. Als Vertretung bitte erst übernehmen.");

        // Die Anmerkung steht am ersten Eintrag, den dieses Speichern im Verlauf der Aufgabe erzeugt
        var anmerkung = string.IsNullOrWhiteSpace(daten.Anmerkung) ? null : daten.Anmerkung.Trim();
        string MitAnmerkung(string text)
        {
            if (anmerkung is null)
                return text;
            var ergebnis = $"{text}\n{anmerkung}";
            anmerkung = null;
            return ergebnis;
        }

        if (auftragGeaendert)
        {
            var teile = new List<string>();
            if (titel != aufgabe.Titel)
                teile.Add($"Titel: „{aufgabe.Titel}“ → „{titel}“");
            if (art != ArtOderStandard(aufgabe.Art))
                teile.Add($"Art: {ArtOderStandard(aufgabe.Art)} → {art}");
            if (schluessel != aufgabe.StrangSchluessel)
            {
                // Unveränderter Vorgang bleibt stehen, auch wenn er nicht mehr in der Auswahl der Akte vorkommt
                var vorgang = aufgabe.KundeId is { } kundeId ? await VorgangPruefenAsync(kundeId, schluessel, ct) : null;
                teile.Add($"Vorgang: {aufgabe.Bezug ?? "allgemein"} → {vorgang?.Name ?? "allgemein"}");
                aufgabe.Bezug = vorgang?.Name;
                aufgabe.StrangSchluessel = vorgang?.Schluessel;
            }
            if (beschreibung != aufgabe.Beschreibung)
                teile.Add(aufgabe.Beschreibung is null ? "Beschreibung ergänzt"
                    : $"Beschreibung geändert — vorher: „{Kuerzen(aufgabe.Beschreibung, 1500)}“");
            aufgabe.Titel = titel;
            aufgabe.Art = art;
            aufgabe.Beschreibung = beschreibung;
            aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.AuftragGeaendert, MitAnmerkung(string.Join("\n", teile)));
        }
        if (terminGeaendert)
        {
            var text = $"Fällig: {DatumText(aufgabe.Faellig)} → {DatumText(daten.Faellig)}";
            aufgabe.Faellig = daten.Faellig;
            aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.TerminVerschoben, MitAnmerkung(text));
        }
        if (zustaendigGeaendert)
        {
            var von = await aufgaben.ZustaendigTextAsync(aufgabe.ZustaendigId, aufgabe.ZustaendigBereichId, aufgabe.ZustaendigName, ct);
            var an = await aufgaben.ZustaendigTextAsync(daten.ZustaendigId, daten.ZustaendigBereichId, null, ct);
            aufgabe.ZustaendigId = daten.ZustaendigId;
            aufgabe.ZustaendigBereichId = daten.ZustaendigBereichId;
            aufgabe.ZustaendigName = null;
            // Wer sie in Arbeit hatte, gibt sie mit dem Wechsel ab
            if (aufgabe.Status == AufgabenStatus.InArbeit)
                aufgabe.Status = AufgabenStatus.Offen;
            // Für den neuen Zuständigen ist sie neu — es sei denn, er hat sie sich selbst gegeben
            aufgabe.NeuesFuerZustaendigSeit = null;
            aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Weitergegeben, MitAnmerkung($"Von {von} an {an}"));
        }
        if (anmerkung is not null)
            aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Notiz, anmerkung);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static string DatumText(DateOnly? datum) => datum?.ToString("dd.MM.yyyy") ?? "ohne Datum";

    /// <summary>
    /// Aufgabe löschen — nur in der Kundenzentrale angelegte ohne Vorgang; wer darf: <see cref="AufgabenRegeln"/>.
    /// Ein Verlaufseintrag „Aufgabe erledigt“ bleibt stehen — er hält fest, was passiert ist.
    /// </summary>
    [HttpDelete("aufgaben/{aufgabeId:int}")]
    public async Task<IActionResult> AufgabeLoeschen(int aufgabeId, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == aufgabeId && a.Status != AufgabenStatus.Entfallen, ct);
        if (aufgabe is null)
            return NotFound();
        if (NichtAenderbar(aufgabe) is { } grund)
            return BadRequest(grund);
        if (!AufgabenRegeln.DarfLoeschen(await aufgaben.LageAsync(aufgabe, ct), await aufgaben.BetrachterAsync(ct)))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Löschen darf nur, wer die Aufgabe angelegt hat, oder ein Admin. Wer sie nicht erledigen kann, gibt sie mit Begründung zurück.");

        db.Aufgaben.Remove(aufgabe);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static string? NichtAenderbar(Aufgabe aufgabe) =>
        aufgabe.VorgangId is not null ? "Vorgangsschritte werden im Vorgang bearbeitet."
        : aufgabe.OdooId is not null ? "Aus Odoo übernommene Aufgaben werden in Odoo geändert; der Import gleicht sie ab."
        : null;

    /// <summary>Gemeinsame Prüfung für Anlegen und Ändern; die bisherige Zuständigkeit darf bleiben, auch wenn sie deaktiviert ist.</summary>
    private async Task<string?> AufgabePruefenAsync(AufgabeAnlegen daten, int? bisherPerson, int? bisherBereich, CancellationToken ct)
    {
        var titel = daten.Titel?.Trim() ?? "";
        if (titel.Length is 0 or > 300)
            return "Die Aufgabe braucht einen Titel (höchstens 300 Zeichen).";
        if (daten.Beschreibung is { Length: > MaxBeschreibung })
            return $"Die Beschreibung ist zu lang (höchstens {MaxBeschreibung} Zeichen).";
        if (daten.ZustaendigId is null == daten.ZustaendigBereichId is null)
            return "Bitte genau eine zuständige Person oder einen Bereichs-Pool wählen.";
        if (daten.ZustaendigId is { } m && m != bisherPerson && !await db.Mitarbeiter.AnyAsync(x => x.Id == m && x.Aktiv, ct))
            return "Der gewählte Mitarbeiter existiert nicht oder ist deaktiviert.";
        if (daten.ZustaendigBereichId is { } b && b != bisherBereich && !await db.Bereiche.AnyAsync(x => x.Id == b && x.Aktiv, ct))
            return "Der gewählte Bereich existiert nicht.";
        return null;
    }

    private const int MaxBeschreibung = 4000;

    private static string ArtOderStandard(string? art) => string.IsNullOrWhiteSpace(art) ? "To-do" : Kuerzen(art.Trim(), 50);

    private static string? BeschreibungOderNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // --- Status -----------------------------------------------------------------------

    /// <summary>
    /// Kasten „Status“: Angebote, Aufträge, Rechnungen und Verträge des Kunden — je Vorgang der
    /// aktuelle Stand, die Schritte zum Aufklappen. Quelle sind die Verlaufseinträge (Verkaufs-
    /// und Rechnungs-Meilensteine aus Odoo, Vertragsereignisse der Kundenzentrale); CRM-Phasen
    /// gehören nicht dazu. Aufträge einer Abo-Kette (Erneuerung, Upsell) zählen als ein Vorgang.
    /// </summary>
    [HttpGet("{id:int}/status")]
    public async Task<ActionResult<List<AkteStatusVorgang>>> Status(int id, CancellationToken ct)
    {
        var roh = await db.Aktivitaeten.AsNoTracking()
            .Where(a => a.KundeId == id
                        && (a.Stufe == AktivitaetsStufe.Wesentlich || a.Stufe == AktivitaetsStufe.Meilenstein)
                        && (a.Typ == AktivitaetsTyp.Angebot || a.Typ == AktivitaetsTyp.Rechnung
                            || (a.Typ == AktivitaetsTyp.Vertrag && a.VerweisTyp == AktivitaetsVerweisTyp.Vertrag && a.VerweisId != null)))
            .OrderByDescending(a => a.Zeitpunkt)
            .Take(2000)
            .Select(a => new
            {
                a.Id, a.Zeitpunkt, a.Betreff, a.Typ, a.VerweisId, a.StrangSchluessel, a.StrangName, a.Bezug,
                a.OdooModell, a.OdooResId, a.AutorName,
                Mitarbeiter = a.Mitarbeiter != null ? a.Mitarbeiter.Anzeigename : null,
            })
            .ToListAsync(ct);
        if (roh.Count == 0)
            return Ok(new List<AkteStatusVorgang>());

        // Verträge: nur solche, die es noch gibt — der Entwurf wartet auf die Unterschrift
        var vertragIds = roh.Where(a => a.Typ == AktivitaetsTyp.Vertrag).Select(a => a.VerweisId!.Value).Distinct().ToList();
        var vertraege = await db.Vertraege.AsNoTracking()
            .Where(v => vertragIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Vertragsnummer, v.Status })
            .ToDictionaryAsync(v => v.Id, ct);

        // Abos: Erneuerungen und Upsells sind in Odoo eigene Aufträge — sie gehören zum selben Abo
        var abos = await db.Abos.AsNoTracking().Where(a => a.KundeId == id).ToListAsync(ct);
        var ketten = Domain.Subscriptions.AboHistorie.Bilden(abos);
        var ketteVonAuftrag = new Dictionary<int, int>();
        for (var i = 0; i < ketten.Count; i++)
            foreach (var station in ketten[i].Stationen.Where(s => s.Abo.OdooId is not null))
                ketteVonAuftrag[station.Abo.OdooId!.Value] = i;

        string Strang(string? strang, string? modell, int? resId, int eintragId) =>
            strang ?? (modell is not null && resId is not null ? $"{modell}:{resId}" : $"eintrag:{eintragId}");

        // Ein Strang (Verkauf mit seinen Rechnungen) gehört zur Abo-Kette, sobald einer seiner Aufträge dazugehört
        var ketteVonStrang = new Dictionary<string, int>();
        foreach (var a in roh.Where(a => a.Typ != AktivitaetsTyp.Vertrag && a.OdooModell == "sale.order" && a.OdooResId is not null))
            if (ketteVonAuftrag.TryGetValue(a.OdooResId!.Value, out var kette))
                ketteVonStrang[Strang(a.StrangSchluessel, a.OdooModell, a.OdooResId, a.Id)] = kette;

        // Eine Kette nur aus Angeboten (Interessent) ist noch kein Abo
        string AboName(int kette)
        {
            var k = ketten[kette];
            var nurAngebote = k.Stationen.All(s => s.Zustand is Domain.Subscriptions.AboHistorie.Zustand.AngebotOffen
                or Domain.Subscriptions.AboHistorie.Zustand.Storniert);
            return $"{(nurAngebote ? "Angebot" : "Abo")} {(k.Laufend ?? k.Stationen[0]).Abo.Nummer}";
        }

        var arten = new Dictionary<string, string>();
        var schritte = new List<AkteStatus.Schritt>();
        foreach (var a in roh)
        {
            string schluessel, name, art;
            if (a.Typ == AktivitaetsTyp.Vertrag)
            {
                if (!vertraege.TryGetValue(a.VerweisId!.Value, out var vertrag))
                    continue;
                (schluessel, name, art) = ($"vertrag:{vertrag.Id}", $"Vertrag {vertrag.Vertragsnummer}", "Vertrag");
            }
            else
            {
                var strang = Strang(a.StrangSchluessel, a.OdooModell, a.OdooResId, a.Id);
                if (ketteVonStrang.TryGetValue(strang, out var kette))
                    (schluessel, name, art) = ($"abo:{kette}", AboName(kette), "Abo");
                else
                    (schluessel, name, art) = (strang, a.StrangName ?? a.Bezug ?? (a.Typ == AktivitaetsTyp.Rechnung ? "Rechnung" : "Verkauf"),
                        a.StrangSchluessel?.StartsWith("rechnung:") == true || (a.StrangSchluessel is null && a.Typ == AktivitaetsTyp.Rechnung)
                            ? "Rechnung" : "Verkauf");
            }
            arten[schluessel] = art;
            schritte.Add(new AkteStatus.Schritt(a.Id, a.Zeitpunkt, a.Betreff,
                a.Mitarbeiter ?? Absender.Anzeigename(a.AutorName), a.Typ, schluessel, name));
        }

        return Ok(AkteStatus.Bilden(schritte).Select(v =>
        {
            var (stand, offen) = (v.Stand, v.Offen);
            if (v.Schluessel.StartsWith("vertrag:") && vertraege.TryGetValue(int.Parse(v.Schluessel["vertrag:".Length..]), out var vertrag))
            {
                // Am Vertrag zählt sein Status, nicht der letzte Handgriff („umbenannt“, „Anlage zugeordnet“)
                offen = vertrag.Status == Domain.Contracts.VertragsStatus.Entwurf;
                stand = vertrag.Status switch
                {
                    Domain.Contracts.VertragsStatus.Entwurf => "Entwurf",
                    Domain.Contracts.VertragsStatus.Aktiv => "aktiv",
                    Domain.Contracts.VertragsStatus.Gekuendigt => "gekündigt",
                    _ => "beendet",
                };
            }
            else if (v.Schluessel.StartsWith("abo:"))
            {
                // Am Abo zählt, was Odoo führt: ein offenes Erneuerungs- oder Upsell-Angebot schlägt den letzten Vermerk
                var kette = ketten[int.Parse(v.Schluessel["abo:".Length..])];
                if (kette.OffeneAngebote.FirstOrDefault() is { } angebot)
                    (stand, offen) = (angebot.Rolle switch
                    {
                        Domain.Subscriptions.AboHistorie.Rolle.Upsell => $"Upsell-Angebot {angebot.Abo.Nummer} offen",
                        Domain.Subscriptions.AboHistorie.Rolle.Erneuerung => $"Erneuerungsangebot {angebot.Abo.Nummer} offen",
                        _ => "offen",
                    }, true);
                else if (abos.Any(a => a.OdooStatus is not null))
                    offen = v.Offen && v.Schritte[0].Typ == AktivitaetsTyp.Rechnung;
            }
            return new AkteStatusVorgang(v.Schluessel, v.Name, arten[v.Schluessel], stand, v.Zeitpunkt, offen,
                v.Schritte.Select(s => new AkteStatusSchritt(s.Id, s.Zeitpunkt, AkteStatus.Kurz(s.Text, v.Name), s.Wer)).ToList());
        })
        .OrderByDescending(v => v.Offen).ThenByDescending(v => v.Zeitpunkt)
        .ToList());
    }

    // --- Vereinbarungen ---------------------------------------------------------------

    [HttpGet("{id:int}/vereinbarungen")]
    public async Task<ActionResult<List<VereinbarungEintrag>>> Vereinbarungen(int id, CancellationToken ct)
    {
        var roh = await db.Vereinbarungen.AsNoTracking()
            .Where(v => v.KundeId == id)
            .OrderBy(v => v.Erledigt).ThenByDescending(v => v.ErstelltAm)
            .Select(v => new
            {
                v.Id, v.Text, v.Erledigt, v.ErstelltAm, v.AktivitaetId,
                ErstelltVon = v.ErstelltVon != null ? v.ErstelltVon.Anzeigename : null,
                Quelle = v.Aktivitaet == null ? null : new
                {
                    v.Aktivitaet.Typ, v.Aktivitaet.Zeitpunkt, v.Aktivitaet.Betreff, v.Aktivitaet.Richtung, v.Aktivitaet.AutorName,
                    Autor = v.Aktivitaet.Mitarbeiter == null ? null : new TeilnehmerRoh(TeilnehmerSeite.Rausoft, v.Aktivitaet.MitarbeiterId,
                        v.Aktivitaet.Mitarbeiter.Anzeigename, v.Aktivitaet.Mitarbeiter.Bereich != null ? v.Aktivitaet.Mitarbeiter.Bereich.Name : null,
                        null, null, null, null, null, null),
                    Ap = v.Aktivitaet.Ansprechpartner == null ? null : new TeilnehmerRoh(TeilnehmerSeite.Kunde, null, null, null,
                        v.Aktivitaet.AnsprechpartnerId, v.Aktivitaet.Ansprechpartner.Anrede, v.Aktivitaet.Ansprechpartner.Vorname,
                        v.Aktivitaet.Ansprechpartner.Nachname, v.Aktivitaet.Ansprechpartner.Position, null),
                    Teilnehmer = v.Aktivitaet.Teilnehmer.Select(t => new TeilnehmerRoh(t.Seite, t.MitarbeiterId,
                        t.Mitarbeiter != null ? t.Mitarbeiter.Anzeigename : null,
                        t.Mitarbeiter != null && t.Mitarbeiter.Bereich != null ? t.Mitarbeiter.Bereich.Name : null,
                        t.AnsprechpartnerId,
                        t.Ansprechpartner != null ? t.Ansprechpartner.Anrede : null,
                        t.Ansprechpartner != null ? t.Ansprechpartner.Vorname : null,
                        t.Ansprechpartner != null ? t.Ansprechpartner.Nachname : null,
                        t.Ansprechpartner != null ? t.Ansprechpartner.Position : null,
                        t.Name)).ToList(),
                },
            })
            .ToListAsync(ct);
        return Ok(roh.Select(v =>
        {
            var (r, k) = v.Quelle is null
                ? ([], [])
                : AkteTeilnehmer.Seiten(v.Quelle.Autor, v.Quelle.Ap, v.Quelle.AutorName, v.Quelle.Richtung, v.Quelle.Teilnehmer);
            return new VereinbarungEintrag(v.Id, v.Text, v.Erledigt, v.ErstelltAm, v.ErstelltVon, v.AktivitaetId,
                v.Quelle is null ? null : ArtText(v.Quelle.Typ), v.Quelle?.Zeitpunkt, v.Quelle?.Betreff, r, k);
        }).ToList());
    }

    [HttpPost("{id:int}/vereinbarungen")]
    public async Task<ActionResult<int>> VereinbarungAnlegen(int id, VereinbarungAnlegen anlage, CancellationToken ct)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        var text = anlage.Text?.Trim() ?? "";
        if (text.Length is 0 or > 500)
            return BadRequest("Die Vereinbarung braucht einen Text (höchstens 500 Zeichen).");
        if (anlage.AktivitaetId is { } aid && !await db.Aktivitaeten.AnyAsync(a => a.Id == aid && a.KundeId == id, ct))
            return BadRequest("Der Verlaufseintrag gehört nicht zu diesem Kunden.");
        var v = new Vereinbarung
        {
            KundeId = id, Text = text, AktivitaetId = anlage.AktivitaetId,
            ErstelltAm = DateTime.UtcNow, ErstelltVonId = await AktuellerMitarbeiterId(ct),
        };
        db.Vereinbarungen.Add(v);
        await db.SaveChangesAsync(ct);
        return Ok(v.Id);
    }

    [HttpPut("vereinbarungen/{vereinbarungId:int}/erledigt")]
    public async Task<IActionResult> VereinbarungErledigt(int vereinbarungId, ErledigtSetzen setzen, CancellationToken ct)
    {
        var v = await db.Vereinbarungen.FirstOrDefaultAsync(x => x.Id == vereinbarungId, ct);
        if (v is null)
            return NotFound();
        if (v.Erledigt != setzen.Erledigt)
        {
            v.Erledigt = setzen.Erledigt;
            v.ErledigtAm = setzen.Erledigt ? DateTime.UtcNow : null;
            v.ErledigtVonId = setzen.Erledigt ? await AktuellerMitarbeiterId(ct) : null;
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    // --- Manuell erfassen ---------------------------------------------------------------

    [HttpGet("{id:int}/erfassung")]
    public async Task<ActionResult<ErfassungsAuswahl>> Erfassung(int id, CancellationToken ct)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        var mitarbeiter = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv).OrderBy(m => m.Anzeigename)
            .Select(m => new AuswahlEintrag(m.Id, m.Anzeigename, m.Bereich != null ? m.Bereich.Name : null)).ToListAsync(ct);
        var ansprechpartner = (await db.Ansprechpartner.AsNoTracking().Where(a => a.KundeId == id && a.Aktiv)
                .Select(a => new { a.Id, a.Anrede, a.Vorname, a.Nachname, a.Position }).ToListAsync(ct))
            .Select(a => new AuswahlEintrag(a.Id, AkteTeilnehmer.AnsprechpartnerName(a.Anrede, a.Vorname, a.Nachname),
                string.IsNullOrWhiteSpace(a.Position) ? null : a.Position))
            .OrderBy(a => a.Name).ToList();
        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Aktiv).OrderBy(b => b.Name)
            .Select(b => new AuswahlEintrag(b.Id, b.Name, null)).ToListAsync(ct);
        return Ok(new ErfassungsAuswahl(mitarbeiter, ansprechpartner, bereiche, await VorgaengeAsync(id, ct),
            await AktuellerMitarbeiterId(ct)));
    }

    [HttpPost("{id:int}/eintraege")]
    public async Task<ActionResult<int>> EintragAnlegen(int id, EintragAnlegen anlage, CancellationToken ct)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        if (!Enum.TryParse<AktivitaetsTyp>(anlage.Typ, out var typ)
            || typ is not (AktivitaetsTyp.Notiz or AktivitaetsTyp.Anruf or AktivitaetsTyp.Termin))
            return BadRequest("Art muss Notiz, Anruf oder Termin sein.");
        var betreff = anlage.Betreff?.Trim() ?? "";
        if (betreff.Length is 0 or > 300)
            return BadRequest("Der Eintrag braucht einen Betreff (höchstens 300 Zeichen).");
        if (anlage.Inhalt is { Length: > 20000 })
            return BadRequest("Der Inhalt ist zu lang (höchstens 20.000 Zeichen).");
        var vereinbarungen = (anlage.Vereinbarungen ?? []).Select(v => v?.Trim() ?? "").Where(v => v.Length > 0).ToList();
        if (vereinbarungen.Count > 20 || vereinbarungen.Any(v => v.Length > 500))
            return BadRequest("Höchstens 20 Vereinbarungen mit je 500 Zeichen.");

        var mitarbeiterIds = (anlage.MitarbeiterIds ?? []).Distinct().ToList();
        if (mitarbeiterIds.Count > 0
            && await db.Mitarbeiter.CountAsync(m => mitarbeiterIds.Contains(m.Id), ct) != mitarbeiterIds.Count)
            return BadRequest("Unbekannter Mitarbeiter in der Auswahl.");
        var ansprechpartnerIds = (anlage.AnsprechpartnerIds ?? []).Distinct().ToList();
        if (ansprechpartnerIds.Count > 0
            && await db.Ansprechpartner.CountAsync(a => ansprechpartnerIds.Contains(a.Id) && a.KundeId == id, ct) != ansprechpartnerIds.Count)
            return BadRequest("Ein gewählter Ansprechpartner gehört nicht zu diesem Kunden.");
        var vorgang = await VorgangPruefenAsync(id, anlage.Vorgang, ct);

        var ich = await AktuellerMitarbeiterId(ct);
        if (mitarbeiterIds.Count == 0 && ich is not null)
            mitarbeiterIds.Add(ich.Value);
        var zeitpunkt = DateTime.SpecifyKind(anlage.Zeitpunkt, DateTimeKind.Local).ToUniversalTime();
        if (zeitpunkt > DateTime.UtcNow.AddDays(1))
            return BadRequest("Der Zeitpunkt liegt in der Zukunft — für Geplantes bitte eine Aufgabe anlegen.");

        var eintrag = new Aktivitaet
        {
            KundeId = id,
            Typ = typ,
            Zeitpunkt = zeitpunkt,
            Richtung = typ == AktivitaetsTyp.Anruf && anlage.Richtung == "Eingehend" ? AktivitaetsRichtung.Eingehend
                : typ == AktivitaetsTyp.Anruf ? AktivitaetsRichtung.Ausgehend : AktivitaetsRichtung.Intern,
            MitarbeiterId = Autor(ich, mitarbeiterIds),
            AnsprechpartnerId = ansprechpartnerIds.Count == 1 ? ansprechpartnerIds[0] : null,
            Betreff = betreff,
            Inhalt = string.IsNullOrWhiteSpace(anlage.Inhalt) ? null : anlage.Inhalt.Trim(),
            StrangSchluessel = vorgang?.Schluessel,
            StrangName = vorgang?.Name,
            Bezug = vorgang?.Name,
        };
        eintrag.Teilnehmer.AddRange(mitarbeiterIds.Select(m => new AktivitaetTeilnehmer { Seite = TeilnehmerSeite.Rausoft, MitarbeiterId = m }));
        eintrag.Teilnehmer.AddRange(ansprechpartnerIds.Select(a => new AktivitaetTeilnehmer { Seite = TeilnehmerSeite.Kunde, AnsprechpartnerId = a }));
        db.Aktivitaeten.Add(eintrag);
        foreach (var text in vereinbarungen)
            db.Vereinbarungen.Add(new Vereinbarung
            {
                KundeId = id, Text = text, Aktivitaet = eintrag, ErstelltAm = DateTime.UtcNow, ErstelltVonId = ich,
            });
        await db.SaveChangesAsync(ct);
        return Ok(eintrag.Id);
    }

    // --- Hilfen ------------------------------------------------------------------------

    /// <summary>Autor eines manuellen Eintrags: ich, wenn ich dabei war, sonst der erste gewählte Mitarbeiter.</summary>
    private static int? Autor(int? ich, List<int> mitarbeiterIds) =>
        ich is not null && mitarbeiterIds.Contains(ich.Value) ? ich
        : mitarbeiterIds.Count > 0 ? mitarbeiterIds[0]
        : null;

    private static string Kuerzen(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    /// <summary>Vorgänge des Kunden (Stränge aus dem Verlauf), jüngste zuerst.</summary>
    private async Task<List<VorgangAuswahl>> VorgaengeAsync(int kundeId, CancellationToken ct) =>
        (await db.Aktivitaeten.AsNoTracking()
            .Where(a => a.KundeId == kundeId && a.StrangSchluessel != null && a.StrangName != null)
            .GroupBy(a => new { a.StrangSchluessel, a.StrangName })
            .Select(g => new { g.Key.StrangSchluessel, g.Key.StrangName, Zuletzt = g.Max(a => a.Zeitpunkt) })
            .ToListAsync(ct))
        .Where(g => !g.StrangSchluessel!.StartsWith("partner:"))
        .OrderByDescending(g => g.Zuletzt)
        .Select(g => new VorgangAuswahl(g.StrangSchluessel!, g.StrangName!))
        .ToList();

    private async Task<VorgangAuswahl?> VorgangPruefenAsync(int kundeId, string? schluessel, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(schluessel)
            ? null
            : (await VorgaengeAsync(kundeId, ct)).FirstOrDefault(v => v.Schluessel == schluessel);

    private Task<int?> AktuellerMitarbeiterId(CancellationToken ct) => angemeldet.IdAsync(ct);
}
