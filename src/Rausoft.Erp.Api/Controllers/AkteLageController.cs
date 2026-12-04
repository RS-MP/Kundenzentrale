using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Zahlungen;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Kundenakte als gemeinsames Lagebild (Entscheidungen MP 03.12.2026, Mockup akte-lagebild.html):
/// „Lage“ mit einer Zeile je Bereich und die Zahlungswarnung ohne Betrag. Lesen darf jeder aktive
/// Mitarbeiter — die Akte ist für Vertrieb, Technik und Buchhaltung dieselbe. Aussetzen darf nur
/// die Buchhaltung.
/// </summary>
[ApiController]
[Route("api/kunden")]
public class AkteLageController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, ZahlungslageDienst zahlungslage) : ControllerBase
{
    /// <summary>So weit zurück wird nach dem letzten Kontakt eines Bereichs gesucht.</summary>
    private const int KontaktTage = 730;
    private const int MaxKontakte = 600;

    [HttpGet("{id:int}/lage")]
    public async Task<ActionResult<List<LageZeile>>> Lage(int id, CancellationToken ct)
    {
        if (!await db.Kunden.AnyAsync(k => k.Id == id, ct))
            return NotFound();
        var heute = DateOnly.FromDateTime(DateTime.Now);

        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Aktiv).OrderBy(b => b.Name)
            .Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        var rollen = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv && m.BereichId != null)
            .Select(m => new { m.BereichId, m.Rollen }).ToListAsync(ct);
        var staende = bereiche
            .Select(b => new BereichsAufgabe.Bereichsstand(b.Name, rollen.Where(r => r.BereichId == b.Id).Select(r => r.Rollen).ToList()))
            .ToList();
        var vertrieb = BereichsAufgabe.Fuer(MitarbeiterRolle.Vertrieb, staende, "Vertrieb", "Sales");
        var buchhaltung = BereichsAufgabe.Fuer(MitarbeiterRolle.Buchhaltung, staende, "Buchhaltung", "BackOffice", "Back Office");

        // Offene Aufgaben je Bereich (Person → ihr Bereich, sonst der Pool); Vorgangsschritte erst, wenn sie dran sind
        var aufgaben = await db.Aufgaben.AsNoTracking()
            .Where(a => a.KundeId == id)
            .Where(Aufgabe.IstOffen)
            .Select(a => new
            {
                a.Titel,
                Faellig = a.Status == AufgabenStatus.WartetAufKunden ? a.Wiedervorlage : a.Faellig,
                Bereich = a.Zustaendig != null
                    ? (a.Zustaendig.Bereich != null ? a.Zustaendig.Bereich.Name : null)
                    : (a.ZustaendigBereich != null ? a.ZustaendigBereich.Name : null),
            })
            .ToListAsync(ct);

        // Offene Angebote (Erneuerung, Upsell, Neugeschäft) — Sache des Vertriebs
        var abos = await db.Abos.AsNoTracking().Where(a => a.KundeId == id).ToListAsync(ct);
        var angebote = Domain.Subscriptions.AboHistorie.Bilden(abos).SelectMany(k => k.OffeneAngebote).ToList();

        var zahlung = await zahlungslage.FuerKundeAsync(id, false, ct);

        // Letzter Kontakt je Bereich: jüngste Kommunikation, an der jemand aus dem Bereich beteiligt war
        var seit = DateTime.UtcNow.Date.AddDays(-KontaktTage);
        var kontakte = await db.Aktivitaeten.AsNoTracking()
            .Where(a => a.KundeId == id && a.Zeitpunkt >= seit && a.Stufe == AktivitaetsStufe.Wesentlich
                        && (a.Typ == AktivitaetsTyp.EMail || a.Typ == AktivitaetsTyp.Notiz || a.Typ == AktivitaetsTyp.Anruf
                            || a.Typ == AktivitaetsTyp.Termin || a.Typ == AktivitaetsTyp.Aufgabe))
            .OrderByDescending(a => a.Zeitpunkt)
            .Take(MaxKontakte)
            .Select(a => new
            {
                a.Zeitpunkt, a.Typ, a.Richtung, a.AutorName,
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
        var zuletzt = new Dictionary<string, (DateTime Am, string Art, string Wer)>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var a in kontakte)
        {
            var (r, k) = AkteTeilnehmer.Seiten(a.Autor, a.Ap, a.AutorName, a.Richtung, a.Teilnehmer);
            foreach (var gruppe in r.Where(p => p.Zusatz is not null).GroupBy(p => p.Zusatz!, StringComparer.CurrentCultureIgnoreCase))
            {
                if (zuletzt.ContainsKey(gruppe.Key))
                    continue;
                var wer = string.Join(", ", gruppe.Select(p => p.Name));
                if (k.Count > 0)
                    wer += " mit " + string.Join(", ", k.Take(2).Select(p => p.Name)) + (k.Count > 2 ? " u. a." : "");
                zuletzt[gruppe.Key] = (a.Zeitpunkt, ArtText(a.Typ), wer);
            }
        }

        var zeilen = new List<LageZeile>();
        foreach (var b in bereiche)
        {
            var teile = new List<string>();
            var kritisch = false;
            if (b.Name == buchhaltung && zahlung.Rechnungen > 0 && (zahlung.Warnen || zahlung.Ausgesetzt is not null))
            {
                teile.Add((zahlung.Rechnungen == 1 ? "1 Rechnung im Verzug" : $"{zahlung.Rechnungen} Rechnungen im Verzug")
                          + (zahlung.GemahntAm is not null ? ", gemahnt" : "")
                          + (zahlung.Ausgesetzt is not null ? " (Warnung ausgesetzt)" : ""));
                kritisch = zahlung.Warnen;
            }
            if (b.Name == vertrieb && angebote.Count > 0)
                teile.Add(angebote.Count == 1
                    ? $"{AngebotsName(angebote[0].Rolle)} {angebote[0].Abo.Nummer} offen"
                    : $"{angebote.Count} Angebote offen");
            var eigene = aufgaben.Where(a => string.Equals(a.Bereich, b.Name, StringComparison.CurrentCultureIgnoreCase))
                .OrderBy(a => a.Faellig ?? DateOnly.MaxValue).ToList();
            if (eigene.Count > 0)
            {
                var ueber = eigene.Count(a => a.Faellig is { } f && f < heute);
                teile.Add(eigene.Count == 1
                    ? $"Aufgabe{(ueber > 0 ? " überfällig" : "")}: {VorgangsHilfen.Kuerzen(eigene[0].Titel, 90)}"
                    : $"{eigene.Count} Aufgaben offen{(ueber > 0 ? $", {ueber} überfällig" : "")}");
                kritisch |= ueber > 0;
            }
            var kontakt = zuletzt.TryGetValue(b.Name, out var z) ? z : ((DateTime Am, string Art, string Wer)?)null;
            // Bereiche, die mit dem Kunden nichts zu tun haben, bleiben weg — die Zeilen sollen etwas sagen
            if (teile.Count == 0 && kontakt is null)
                continue;
            zeilen.Add(new LageZeile(b.Name, teile.Count > 0 ? string.Join(" · ", teile) : "nichts offen", kritisch,
                kontakt?.Am, kontakt?.Art, kontakt?.Wer));
        }
        return Ok(zeilen);
    }

    private static string AngebotsName(Domain.Subscriptions.AboHistorie.Rolle rolle) => rolle switch
    {
        Domain.Subscriptions.AboHistorie.Rolle.Erneuerung => "Erneuerungsangebot",
        Domain.Subscriptions.AboHistorie.Rolle.Upsell => "Upsell-Angebot",
        _ => "Angebot",
    };

    private static string ArtText(AktivitaetsTyp typ) => typ switch
    {
        AktivitaetsTyp.EMail => "E-Mail",
        AktivitaetsTyp.Anruf => "Telefonat",
        AktivitaetsTyp.Termin => "Termin",
        AktivitaetsTyp.Aufgabe => "Aufgabe",
        _ => "Notiz",
    };

    // --- Zahlungswarnung ---------------------------------------------------------------

    [HttpGet("{id:int}/zahlungswarnung")]
    public async Task<ActionResult<ZahlungswarnungInfo>> Zahlungswarnung(int id, CancellationToken ct) =>
        Ok(await zahlungslage.FuerKundeAsync(id, await DarfAussetzenAsync(ct), ct));

    /// <summary>Warnung für diesen Kunden aussetzen — die Rechnung bleibt offen, es wird nur nicht gewarnt.</summary>
    [HttpPut("{id:int}/zahlungswarnung/aussetzen")]
    [Authorize(Policy = BuchhaltungAnforderung.Policy)]
    public async Task<IActionResult> Aussetzen(int id, ZahlungAussetzen daten, CancellationToken ct)
    {
        var grund = (daten.Grund ?? "").Trim();
        if (grund.Length == 0)
            return BadRequest("Bitte einen Grund angeben — er steht für alle sichtbar in der Akte.");
        if (grund.Length > ZahlungsWarnRegel.MaxGrund)
            return BadRequest($"Der Grund ist zu lang (höchstens {ZahlungsWarnRegel.MaxGrund} Zeichen).");
        var heute = DateOnly.FromDateTime(DateTime.Now);
        if (daten.Bis is { } bis && bis < heute)
            return BadRequest("Das Datum liegt in der Vergangenheit.");
        if (!(await zahlungslage.FuerKundeAsync(id, true, ct) is { } lage && (lage.Warnen || lage.Ausgesetzt is not null)))
            return BadRequest("Für diesen Kunden gibt es gerade keine Zahlungswarnung.");

        var ich = await angemeldet.IdAsync(ct);
        var aussetzung = await db.ZahlungswarnungAussetzungen.FirstOrDefaultAsync(a => a.KundeId == id, ct);
        if (aussetzung is null)
            db.ZahlungswarnungAussetzungen.Add(aussetzung = new ZahlungswarnungAussetzung { KundeId = id, Grund = grund });
        aussetzung.Grund = grund;
        aussetzung.Bis = daten.Bis;
        aussetzung.ErstelltAm = DateTime.UtcNow;
        aussetzung.ErstelltVonId = ich;
        ImVerlauf(id, ich, "Zahlungswarnung ausgesetzt",
            $"{grund} — {(daten.Bis is { } tag ? $"bis {tag:dd.MM.yyyy}" : "bis auf Weiteres")}. Die Rechnung bleibt offen, die Akte warnt nur nicht.");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/zahlungswarnung/aussetzen")]
    [Authorize(Policy = BuchhaltungAnforderung.Policy)]
    public async Task<IActionResult> WiederWarnen(int id, CancellationToken ct)
    {
        var aussetzung = await db.ZahlungswarnungAussetzungen.FirstOrDefaultAsync(a => a.KundeId == id, ct);
        if (aussetzung is null)
            return NoContent();
        db.ZahlungswarnungAussetzungen.Remove(aussetzung);
        ImVerlauf(id, await angemeldet.IdAsync(ct), "Zahlungswarnung wieder eingeschaltet", $"Ausgesetzt war sie wegen: {aussetzung.Grund}");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private Task<bool> DarfAussetzenAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Buchhaltung | MitarbeiterRolle.Admin, ct);

    /// <summary>Aussetzen und Wiedereinschalten stehen im Verlauf — nachvollziehbar, wer es wann warum getan hat.</summary>
    private void ImVerlauf(int kundeId, int? mitarbeiterId, string betreff, string text) =>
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
}
