using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vorgaenge;
using Rausoft.Erp.Dtos;
using static Rausoft.Erp.Api.Dienste.VorgangsHilfen;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Meine Aufgaben / mein Bereich (ANFORDERUNGEN.md, Aufgabenverwaltung): was bei mir liegt,
/// was unbesetzt im Pool meines Bereichs liegt, auf Wunsch der ganze Bereich. Vorgangsschritte
/// sind gewöhnliche Aufgaben mit Link auf den Vorgang und dessen Hinweis.
/// Zugriff: jeder aktive Mitarbeiter.
/// </summary>
[ApiController]
[Route("api/aufgaben")]
public class AufgabenController(ErpDbContext db, Dienste.AngemeldeterMitarbeiter angemeldet, Dienste.AufgabenDienst aufgaben) : ControllerBase
{
    private const int MaxZeilen = 500;

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    /// <param name="sicht">"meine" = bei mir + unbesetzt im Pool; "bereich" = alles Offene im Bereich;
    /// "vergeben" = was ich angelegt habe und bei anderen liegt, dazu Erledigtes, das ich noch nicht gesehen habe.</param>
    /// <param name="bereichId">Anderer Bereich als der eigene (z. B. Vertretung); leer = eigener.</param>
    [HttpGet]
    public async Task<ActionResult<AufgabenUebersicht>> Liste(
        [FromServices] Dienste.FreigabesperrenDienst sperren, [FromQuery] string sicht = "meine", [FromQuery] int? bereichId = null, CancellationToken ct = default)
    {
        var ich = await angemeldet.IdAsync(ct);
        var meinBereich = ich is null ? null
            : await db.Mitarbeiter.Where(m => m.Id == ich).Select(m => m.BereichId).FirstOrDefaultAsync(ct);
        var bereich = bereichId ?? meinBereich;

        var abfrage = db.Aufgaben.AsNoTracking();
        abfrage = sicht == "vergeben"
            ? abfrage.Where(a => ich != null && a.ErstelltVonId == ich && a.VorgangId == null && a.OdooId == null
                                 && a.Status != AufgabenStatus.Entfallen
                                 && ((a.Status != AufgabenStatus.Erledigt && (a.ZustaendigId == null || a.ZustaendigId != ich))
                                     || a.NeuesFuerErstellerSeit != null))
            : abfrage.Where(Aufgabe.IstOffen);
        abfrage = sicht == "vergeben" ? abfrage
            : sicht == "bereich"
            ? abfrage.Where(a => bereich != null
                                 && (a.ZustaendigBereichId == bereich
                                     || (a.ZustaendigBereichId == null && a.Zustaendig != null && a.Zustaendig.BereichId == bereich)))
            : abfrage.Where(a => (ich != null && a.ZustaendigId == ich)
                                 || (a.ZustaendigId == null && bereich != null && a.ZustaendigBereichId == bereich));

        var roh = await abfrage
            .OrderBy(a => a.Faellig == null).ThenBy(a => a.Faellig)
            .Take(MaxZeilen)
            .Select(a => new
            {
                a.Id, a.Titel, a.Art, a.Beschreibung, a.KundeId, a.Faellig, a.Wiedervorlage, a.Status,
                a.ZustaendigId, a.ZustaendigBereichId, a.VorgangId, a.Pflichtfeld, a.Bezug, a.Quelle, a.ZustaendigName, a.ErstelltVonId, a.OdooId,
                a.ErstelltAm, a.NeuesFuerErstellerSeit, a.NeuesFuerZustaendigSeit, a.VerkaufschanceId,
                ErstelltVon = a.ErstelltVon != null ? a.ErstelltVon.Anzeigename : null,
                Kunde = a.Kunde != null ? a.Kunde.Firmenname : null,
                Kundennummer = a.Kunde != null ? a.Kunde.Kundennummer : null,
                Zustaendig = a.Zustaendig != null ? a.Zustaendig.Anzeigename : null,
                PersonBereichId = a.Zustaendig != null ? a.Zustaendig.BereichId : null,
                PersonBereich = a.Zustaendig != null && a.Zustaendig.Bereich != null ? a.Zustaendig.Bereich.Name : null,
                Pool = a.ZustaendigBereich != null ? a.ZustaendigBereich.Name : null,
                Vorgang = a.Vorgang != null ? a.Vorgang.Titel : null,
                Hinweis = a.Vorgang != null ? a.Vorgang.Hinweis : null,
            })
            .ToListAsync(ct);

        // Achtung-Hinweise der Kunden dieser Aufgaben — wer die Aufgabe erledigt, muss sie sehen
        var kundenIds = roh.Select(a => a.KundeId).OfType<int>().Distinct().ToList();
        var kundenHinweise = kundenIds.Count == 0 ? null : (await db.KundenHinweise.AsNoTracking()
                .Where(h => kundenIds.Contains(h.KundeId))
                .OrderBy(h => h.ErstelltAm).ThenBy(h => h.Id)
                .Select(h => new { h.KundeId, h.Text })
                .ToListAsync(ct))
            .ToLookup(h => h.KundeId, h => h.Text);
        // Automatische Sperren (unterschriebener Vertrag fehlt) stehen vor den Hinweisen von Hand
        var kundenSperren = await sperren.TexteAsync(kundenIds, ct);
        List<string>? HinweiseZu(int? kundeId)
        {
            if (kundeId is not { } kunde)
                return null;
            var alle = kundenSperren[kunde].Concat(kundenHinweise is null ? [] : kundenHinweise[kunde]).ToList();
            return alle.Count == 0 ? null : alle;
        }

        var heute = Heute;
        var betrachter = await aufgaben.BetrachterAsync(ct);
        var verlauf = await aufgaben.VerlaufAsync(roh.Where(a => a.VorgangId == null).Select(a => a.Id).ToList(), ct);
        var zeilen = roh.Select(a =>
        {
            var lage = new AufgabenLage(a.VorgangId, a.OdooId, a.ErstelltVonId, a.ZustaendigId, a.ZustaendigBereichId, a.PersonBereichId);
            var erledigt = a.Status == AufgabenStatus.Erledigt;
            var rechte = a.VorgangId is null ? Dienste.AufgabenDienst.Rechte(lage, betrachter, erledigt) : null;
            var wartet = a.Status == AufgabenStatus.WartetAufKunden;
            var datum = wartet ? a.Wiedervorlage ?? a.Faellig : a.Faellig;
            var wartetNoch = wartet && (a.Wiedervorlage is null || a.Wiedervorlage > heute);
            return new AufgabeZeile(
                a.Id, a.Titel, a.Art, a.Beschreibung, a.KundeId, a.Kunde, a.Kundennummer,
                datum, erledigt ? AufgabenGruppen.Erledigt : AufgabenGruppen.Gruppe(datum, wartetNoch, heute),
                a.Status switch
                {
                    AufgabenStatus.Erledigt => "erledigt",
                    AufgabenStatus.InArbeit => "inarbeit",
                    AufgabenStatus.WartetAufKunden => wartetNoch ? "wartet" : "wiedervorlage",
                    AufgabenStatus.Rueckfrage => "rueckfrage",
                    AufgabenStatus.Zurueckgestellt => "zurueckgestellt",
                    _ => "offen",
                },
                a.ZustaendigId, a.Zustaendig ?? a.ZustaendigName,
                a.ZustaendigBereichId ?? a.PersonBereichId, a.Pool ?? a.PersonBereich,
                a.ZustaendigId is null && a.ZustaendigBereichId is not null,
                a.VorgangId, a.Vorgang, a.Hinweis, a.Pflichtfeld, a.Bezug,
                a.Quelle == AktivitaetsQuelle.OdooImport ? "Odoo" : "Kundenzentrale",
                rechte is { Auftrag: true } or { Steuern: true },
                rechte is { Loeschen: true },
                HinweiseZu(a.KundeId),
                rechte,
                a.ErstelltVon,
                a.VorgangId is null && a.OdooId is null ? a.ErstelltAm : null,
                a.VorgangId is null && Dienste.AufgabenDienst.NeuFuer(lage, betrachter, erledigt, a.NeuesFuerErstellerSeit, a.NeuesFuerZustaendigSeit),
                verlauf[a.Id].ToList() is { Count: > 0 } v ? v : null,
                a.VerkaufschanceId);
        })
            .OrderBy(z => AufgabenGruppen.Reihenfolge(z.Gruppe))
            .ThenBy(z => z.Faellig ?? DateOnly.MaxValue)
            .ThenBy(z => z.Kunde)
            .ToList();

        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Aktiv).OrderBy(b => b.Name)
            .Select(b => new AuswahlEintrag(b.Id, b.Name, null)).ToListAsync(ct);
        return Ok(new AufgabenUebersicht(zeilen, bereiche, ich, meinBereich, bereich));
    }

    /// <summary>Abzeichen in der Navigation: was bei mir oder unbesetzt in meinem Pool bis heute fällig ist.</summary>
    [HttpGet("zaehler")]
    public async Task<ActionResult<AufgabenZaehler>> Zaehler(CancellationToken ct)
    {
        var ich = await angemeldet.IdAsync(ct);
        if (ich is null)
            return Ok(new AufgabenZaehler(0, 0));
        var bereich = await db.Mitarbeiter.Where(m => m.Id == ich).Select(m => m.BereichId).FirstOrDefaultAsync(ct);
        var heute = Heute;
        var daten = await db.Aufgaben.AsNoTracking()
            .Where(Aufgabe.IstOffen)
            .Where(a => a.ZustaendigId == ich || (a.ZustaendigId == null && bereich != null && a.ZustaendigBereichId == bereich))
            .Select(a => a.Status == AufgabenStatus.WartetAufKunden ? a.Wiedervorlage : a.Faellig)
            .Where(d => d != null && d <= heute)
            .ToListAsync(ct);
        // Neues für mich: von mir vergeben und dort hat sich etwas getan — oder bei mir (bzw. im Pool) neu oder geändert
        var neues = await db.Aufgaben.AsNoTracking()
            .Where(a => a.VorgangId == null && a.OdooId == null && a.Status != AufgabenStatus.Entfallen)
            .CountAsync(a => (a.ErstelltVonId == ich && a.NeuesFuerErstellerSeit != null)
                             || (a.NeuesFuerZustaendigSeit != null && a.Status != AufgabenStatus.Erledigt
                                 && (a.ZustaendigId == ich || (a.ZustaendigId == null && bereich != null && a.ZustaendigBereichId == bereich))), ct);
        return Ok(new AufgabenZaehler(daten.Count, daten.Count(d => d < heute), neues));
    }

    /// <summary>Aufgabe (ohne Vorgang) selbst übernehmen — Vorgangsschritte laufen über api/vorgaenge.</summary>
    [HttpPost("{id:int}/uebernehmen")]
    public async Task<IActionResult> Uebernehmen(int id, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (aufgabe is null)
            return NotFound();
        if (aufgabe.VorgangId is not null)
            return BadRequest("Vorgangsschritte bitte über den Vorgang übernehmen.");
        if (aufgabe.Status is AufgabenStatus.Erledigt or AufgabenStatus.Entfallen)
            return BadRequest("Die Aufgabe ist schon erledigt.");
        var betrachter = await aufgaben.BetrachterAsync(ct);
        if (betrachter.Id is null)
            return BadRequest("Kein Mitarbeiter-Datensatz zum angemeldeten Konto.");
        var lage = await aufgaben.LageAsync(aufgabe, ct);
        if (aufgabe.ZustaendigId == betrachter.Id)
            return BadRequest("Die Aufgabe liegt schon bei Ihnen.");
        if (!AufgabenRegeln.DarfUebernehmen(lage, betrachter))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Übernehmen können Sie Aufgaben aus dem Pool Ihres Bereichs, von Kollegen Ihres Bereichs und selbst vergebene.");
        var von = await aufgaben.ZustaendigTextAsync(aufgabe.ZustaendigId, aufgabe.ZustaendigBereichId, aufgabe.ZustaendigName, ct);
        aufgabe.ZustaendigId = betrachter.Id;
        aufgabe.ZustaendigBereichId = null;
        aufgabe.ZustaendigName = null;
        aufgabe.Status = AufgabenStatus.InArbeit;
        if (AufgabenRegeln.IstEigene(lage))
            aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Uebernommen, $"Übernommen von {von}");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Statt zu löschen: Der Zuständige gibt die Aufgabe mit Begründung an den zurück, der sie angelegt hat.
    /// </summary>
    [HttpPost("{id:int}/zurueckgeben")]
    public async Task<IActionResult> Zurueckgeben(int id, AufgabeNotiz notiz, CancellationToken ct)
    {
        var (aufgabe, fehler) = await OffeneEigeneAsync(id, ct);
        if (aufgabe is null)
            return fehler!;
        if (TextPruefen(notiz.Text, "Bitte kurz begründen, warum die Aufgabe zurückgeht.") is { } textFehler)
            return BadRequest(textFehler);
        var betrachter = await aufgaben.BetrachterAsync(ct);
        if (!AufgabenRegeln.DarfZurueckgeben(await aufgaben.LageAsync(aufgabe, ct), betrachter))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Zurückgeben kann, bei wem die Aufgabe liegt — an den, der sie angelegt hat.");
        if (!await db.Mitarbeiter.AnyAsync(m => m.Id == aufgabe.ErstelltVonId && m.Aktiv, ct))
            return BadRequest("Wer die Aufgabe angelegt hat, ist nicht mehr aktiv — bitte an jemand anderen weitergeben.");
        aufgabe.ZustaendigId = aufgabe.ErstelltVonId;
        aufgabe.ZustaendigBereichId = null;
        aufgabe.ZustaendigName = null;
        aufgabe.Status = AufgabenStatus.Offen;
        aufgabe.NeuesFuerZustaendigSeit = null;
        aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Zurueckgegeben, notiz.Text.Trim());
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Notiz oder Rückfrage an der Aufgabe — jeder aktive Mitarbeiter, sichtbar für alle.</summary>
    [HttpPost("{id:int}/notiz")]
    public async Task<IActionResult> Notiz(int id, AufgabeNotiz notiz, CancellationToken ct)
    {
        var (aufgabe, fehler) = await OffeneEigeneAsync(id, ct);
        if (aufgabe is null)
            return fehler!;
        if (TextPruefen(notiz.Text, "Bitte einen Text eingeben.") is { } textFehler)
            return BadRequest(textFehler);
        var betrachter = await aufgaben.BetrachterAsync(ct);
        if (betrachter.Id is null)
            return BadRequest("Kein Mitarbeiter-Datensatz zum angemeldeten Konto.");
        aufgaben.Vermerken(aufgabe, betrachter, AufgabenEreignisArt.Notiz, notiz.Text.Trim());
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>„Gesehen“: nimmt das Kennzeichen „Neu“ für den Betrachter weg (auch an erledigten Aufgaben).</summary>
    [HttpPost("{id:int}/gesehen")]
    public async Task<IActionResult> Gesehen(int id, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == id && a.VorgangId == null, ct);
        if (aufgabe is null)
            return NotFound();
        aufgaben.Gesehen(aufgabe, await aufgaben.LageAsync(aufgabe, ct), await aufgaben.BetrachterAsync(ct));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private const int MaxNotiz = 4000;

    private static string? TextPruefen(string? text, string leer) =>
        string.IsNullOrWhiteSpace(text) ? leer
        : text.Length > MaxNotiz ? $"Der Text ist zu lang (höchstens {MaxNotiz} Zeichen)."
        : null;

    /// <summary>Offene, in der Kundenzentrale angelegte Aufgabe ohne Vorgang — nur an denen gibt es Notizen und Rückgaben.</summary>
    private async Task<(Aufgabe? Aufgabe, IActionResult? Fehler)> OffeneEigeneAsync(int id, CancellationToken ct)
    {
        var aufgabe = await db.Aufgaben.FirstOrDefaultAsync(a => a.Id == id && a.Status != AufgabenStatus.Entfallen, ct);
        if (aufgabe is null)
            return (null, NotFound());
        if (aufgabe.VorgangId is not null)
            return (null, BadRequest("Vorgangsschritte werden im Vorgang bearbeitet."));
        if (aufgabe.OdooId is not null)
            return (null, BadRequest("Aus Odoo übernommene Aufgaben werden in Odoo gepflegt."));
        if (aufgabe.Status == AufgabenStatus.Erledigt)
            return (null, BadRequest("Die Aufgabe ist erledigt — bitte erst wieder öffnen."));
        return (aufgabe, null);
    }
}
