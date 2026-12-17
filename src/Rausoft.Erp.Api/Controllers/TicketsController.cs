using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Tickets;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>Für Menüpunkt und Abzeichen — offen für jeden aktiven Mitarbeiter, damit das Menü fragen kann.</summary>
[ApiController]
public class TicketZugangController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    [HttpGet("/api/tickets-zugang")]
    public async Task<ActionResult<TicketZugang>> Zugang(CancellationToken ct)
    {
        if (!await angemeldet.HatRolleAsync(MitarbeiterRolle.Support | MitarbeiterRolle.Admin, ct))
            return Ok(new TicketZugang(false, 0));
        var ich = await angemeldet.IdAsync(ct);
        var neues = await db.Tickets.AsNoTracking()
            .CountAsync(t => t.Status != TicketStatus.Erledigt && t.NeuesSeit != null && (t.ZustaendigId == null || t.ZustaendigId == ich), ct);
        return Ok(new TicketZugang(true, neues));
    }
}

/// <summary>
/// Tickets <b>lesen</b> darf jeder aktive Mitarbeiter (MP 09.12.2026): In der Kundenakte soll jeder
/// sehen, dass ein Ticket offen oder in Arbeit ist, und nachlesen können, worum es geht. Bearbeiten
/// (antworten, zuweisen, Status, Notiz) bleibt bei Support und Admin — siehe <see cref="TicketsController"/>.
/// </summary>
[ApiController]
[Route("api/tickets")]
public class TicketLesenController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, TicketPostfachDienst postfach) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<TicketDetail>> Detail(int id, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Betreff, x.Status, x.AbsenderAdresse, x.AbsenderName, x.KundeId,
                Kunde = x.Kunde != null ? x.Kunde.Firmenname : null,
                Kundennummer = x.Kunde != null ? x.Kunde.Kundennummer : null,
                x.ZustaendigId, Zustaendig = x.Zustaendig != null ? x.Zustaendig.Anzeigename : null, x.ErstelltAm, x.CcAdressen,
            }).FirstOrDefaultAsync(ct);
        if (t is null)
            return NotFound();

        // Neueste zuerst, wie in der Kundenakte (MP 09.12.2026)
        var roh = await db.TicketNachrichten.AsNoTracking().Where(n => n.TicketId == id)
            .OrderByDescending(n => n.Zeitpunkt).ThenByDescending(n => n.Id)
            .Select(n => new
            {
                n.Id, n.Art, n.Zeitpunkt, n.Von, n.VonName, n.An, n.Cc, n.Betreff, n.InhaltHtml, n.InhaltText, n.Automatisch, n.Hinweis,
                Mitarbeiter = n.Mitarbeiter != null ? n.Mitarbeiter.Anzeigename : null,
                Anhaenge = n.Anhaenge.OrderBy(a => a.Id).Select(a => new { a.Id, a.Dateiname, a.Groesse, a.ContentId }).ToList(),
            }).ToListAsync(ct);

        // Eingebettete Bilder (z. B. ein eingefügtes Bildschirmfoto) als Daten-Adresse in den Text —
        // der Rahmen im Browser lädt nichts nach
        var bildIds = roh.Where(n => n.InhaltHtml is not null && n.InhaltHtml.Contains("cid:", StringComparison.OrdinalIgnoreCase))
            .SelectMany(n => n.Anhaenge.Where(a => a.ContentId is not null && TicketRegeln.BildTyp(a.Dateiname) is not null).Select(a => a.Id))
            .ToList();
        var bilder = bildIds.Count == 0 ? [] : await db.TicketAnhaenge.AsNoTracking()
            .Where(a => bildIds.Contains(a.Id) && a.Groesse <= TicketRegeln.MaxEingebettetBytes)
            .Select(a => new { a.TicketNachrichtId, a.ContentId, a.Dateiname, a.Inhalt }).ToListAsync(ct);

        var nachrichten = roh.Select(n =>
        {
            var html = n.InhaltHtml;
            if (html is not null)
            {
                long platz = TicketRegeln.MaxEingebettetBytes;
                var eigene = bilder.Where(b => b.TicketNachrichtId == n.Id).ToList();
                html = TicketRegeln.BilderEinbetten(html, cid =>
                {
                    var bild = eigene.FirstOrDefault(b => string.Equals(b.ContentId, cid, StringComparison.OrdinalIgnoreCase));
                    if (bild is null || bild.Inhalt.LongLength > platz)
                        return null;
                    platz -= bild.Inhalt.LongLength;
                    return $"data:{TicketRegeln.BildTyp(bild.Dateiname)};base64,{Convert.ToBase64String(bild.Inhalt)}";
                });
            }
            // Nur der neue Teil ist zu sehen — die zitierten früheren Mails klappen auf Wunsch auf (MP 09.12.2026).
            // Notizen und Vermerke haben kein Zitat.
            string? zitatHtml = null, zitatText = null;
            // Der reine Text ist nur die Anzeige, wenn es keinen formatierten gibt
            var text = html is null ? n.InhaltText : null;
            var istMail = n.Art is TicketNachrichtArt.Eingehend or TicketNachrichtArt.Ausgehend;
            if (istMail && html is not null)
                (html, zitatHtml) = TicketZitat.Teilen(html);
            else if (istMail && text is not null)
                (text, zitatText) = TicketZitat.TeilenText(text);
            return new TicketNachrichtInfo(
                n.Id, n.Art.ToString().ToLowerInvariant(), n.Zeitpunkt, n.Von, n.VonName, n.An, n.Cc, n.Betreff, html, text,
                n.Mitarbeiter, n.Automatisch, n.Hinweis,
                n.Anhaenge.Select(a => new TicketAnhangInfo(a.Id, a.Dateiname, a.Groesse)).ToList(),
                zitatHtml, zitatText, TicketZitat.Vorschau(html is not null ? TicketRegeln.TextAusHtml(html) : text));
        }).ToList();

        // Frühere Tickets: derselbe Kunde, sonst derselbe Absender — „hatten wir das schon einmal?“
        var fruehere = (await db.Tickets.AsNoTracking()
                .Where(x => x.Id != id && ((t.KundeId != null && x.KundeId == t.KundeId) || x.AbsenderAdresse == t.AbsenderAdresse))
                .OrderByDescending(x => x.LetzteNachrichtAm).Take(8)
                .Select(x => new { x.Id, x.Betreff, x.Status, x.LetzteNachrichtAm, Zustaendig = x.Zustaendig != null ? x.Zustaendig.Anzeigename : null })
                .ToListAsync(ct))
            .Select(x => new TicketKurz(x.Id, TicketRegeln.Nummer(x.Id), x.Betreff, TicketRegeln.StatusSchluessel(x.Status),
                TicketRegeln.StatusText(x.Status), x.LetzteNachrichtAm, x.Zustaendig)).ToList();

        var darf = await angemeldet.HatRolleAsync(MitarbeiterRolle.Support | MitarbeiterRolle.Admin, ct);
        var bearbeiter = darf ? await TicketAbfragen.BearbeiterAsync(db, ct) : [];
        // Im Ticket gibt es nur die hier angelegten Vorlagen — keine aus Odoo (MP 09.12.2026)
        var bausteine = darf
            ? await TicketAbfragen.Vorlagen(db).AsNoTracking().OrderBy(b => b.Name)
                .Select(b => new TicketBaustein(b.Id, b.Name, b.Verwendung)).ToListAsync(ct)
            : [];
        var k = await postfach.KonfigAsync(ct);
        return Ok(new TicketDetail(
            t.Id, TicketRegeln.Nummer(t.Id), t.Betreff, TicketRegeln.StatusSchluessel(t.Status), TicketRegeln.StatusText(t.Status),
            t.AbsenderAdresse, t.AbsenderName, t.KundeId, t.Kunde, t.Kundennummer, t.ZustaendigId, t.Zustaendig, t.ErstelltAm, t.CcAdressen,
            nachrichten, bearbeiter, bausteine, fruehere, await angemeldet.IdAsync(ct), darf, k.Eingerichtet,
            darf && (await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct) || roh.All(n => n.Art != TicketNachrichtArt.Ausgehend))));
    }

    [HttpGet("anhaenge/{anhangId:int}")]
    public async Task<IActionResult> Anhang(int anhangId, CancellationToken ct)
    {
        var anhang = await db.TicketAnhaenge.AsNoTracking().Where(a => a.Id == anhangId)
            .Select(a => new { a.Dateiname, a.Inhalt }).FirstOrDefaultAsync(ct);
        // Immer als Download und nie mit einem Typ aus der Mail — der Browser führt nichts davon aus
        return anhang is null ? NotFound() : File(anhang.Inhalt, "application/octet-stream", anhang.Dateiname);
    }

    /// <summary>Für die Kundenakte: die offenen Tickets des Kunden und wie viele erledigt sind.</summary>
    [HttpGet("kunde/{kundeId:int}")]
    public async Task<ActionResult<TicketsDesKunden>> FuerKunde(int kundeId, CancellationToken ct)
    {
        var offen = (await db.Tickets.AsNoTracking()
                .Where(t => t.KundeId == kundeId && t.Status != TicketStatus.Erledigt)
                .OrderByDescending(t => t.LetzteNachrichtAm).Take(50)
                .Select(t => new { t.Id, t.Betreff, t.Status, t.LetzteNachrichtAm, Zustaendig = t.Zustaendig != null ? t.Zustaendig.Anzeigename : null })
                .ToListAsync(ct))
            .Select(t => new TicketKurz(t.Id, TicketRegeln.Nummer(t.Id), t.Betreff, TicketRegeln.StatusSchluessel(t.Status),
                TicketRegeln.StatusText(t.Status), t.LetzteNachrichtAm, t.Zustaendig)).ToList();
        var erledigt = await db.Tickets.AsNoTracking().CountAsync(t => t.KundeId == kundeId && t.Status == TicketStatus.Erledigt, ct);
        return Ok(new TicketsDesKunden(offen, erledigt));
    }
}

/// <summary>Abfragen, die Lesen und Bearbeiten gemeinsam brauchen.</summary>
public static class TicketAbfragen
{
    public const string VorlagenVerwendung = "Ticket";

    /// <summary>Antwortvorlagen des Ticketsystems: hier angelegt, Verwendung „Ticket“ — nie aus Odoo übernommene (MP 09.12.2026).</summary>
    public static IQueryable<Textbaustein> Vorlagen(ErpDbContext db) =>
        db.Textbausteine.Where(b => b.Verwendung == VorlagenVerwendung && b.OdooId == null && b.Aktiv && b.EntferntAm == null);

    /// <summary>Wem ein Ticket zugewiesen werden kann: aktive Mitarbeiter mit der Rolle Support oder Admin.</summary>
    public static Task<List<AuswahlEintrag>> BearbeiterAsync(ErpDbContext db, CancellationToken ct) =>
        db.Mitarbeiter.AsNoTracking()
            .Where(m => m.Aktiv && (m.Rollen & (MitarbeiterRolle.Support | MitarbeiterRolle.Admin)) != 0)
            .OrderBy(m => m.Anzeigename)
            .Select(m => new AuswahlEintrag(m.Id, m.Anzeigename, null)).ToListAsync(ct);
}

/// <summary>
/// Ticketsystem (ANFORDERUNGEN.md, „Ticketsystem“): Tickets aus dem Support-Postfach ansehen,
/// zuweisen, beantworten, intern notieren. Zugriff nur mit der Rolle Support oder Admin
/// (MP 07.12.2026); das Postfach selbst richtet ein Admin ein. Antworten gehen immer über das
/// Support-Postfach hinaus — im Testsystem und im Probebetrieb nie an den Kunden.
/// </summary>
[ApiController]
[Route("api/tickets")]
[Authorize(Policy = "Betrieb")]
public class TicketsController(
    ErpDbContext db, AngemeldeterMitarbeiter angemeldet, TicketPostfachDienst postfach, InstanzOptionen instanz) : ControllerBase
{
    private const int MaxZeilen = 300;
    private const int MaxTreffer = 100;
    private const int MaxAntwortHtml = 500_000;

    // --- Liste -------------------------------------------------------------------------

    /// <param name="sicht">„offen“ (alle nicht erledigten, Standard), „meine“, „pool“ (ohne Zuständigen) oder „erledigt“.</param>
    /// <param name="suche">
    /// Volltext über <b>alle</b> Tickets, auch erledigte (MP 09.12.2026: „derselbe Fehler schon vor Monaten“):
    /// Nummer, Betreff, Absender, Kunde und der Text der Mails und Notizen. Mit Suchtext zählt die Sicht nicht.
    /// </param>
    [HttpGet]
    public async Task<ActionResult<TicketListe>> Liste([FromQuery] string sicht = "offen", [FromQuery] string? suche = null, CancellationToken ct = default)
    {
        var ich = await angemeldet.IdAsync(ct);
        var alle = db.Tickets.AsNoTracking();
        var offen = alle.Where(t => t.Status != TicketStatus.Erledigt);
        var meine = await offen.CountAsync(t => t.ZustaendigId == ich, ct);
        var pool = await offen.CountAsync(t => t.ZustaendigId == null, ct);
        var offenZahl = await offen.CountAsync(ct);

        sicht = sicht is "meine" or "pool" or "erledigt" ? sicht : "offen";
        var s = suche?.Trim() is { Length: >= 2 and <= 100 } text ? text : null;
        IQueryable<Ticket> abfrage;
        if (s is not null)
        {
            var nummer = TicketRegeln.NummerAusBetreff($"[{s}]") ?? (int.TryParse(s, out var n) && n > 0 ? n : (int?)null);
            abfrage = alle.Where(t => t.Betreff.Contains(s) || t.AbsenderAdresse.Contains(s)
                                      || (t.AbsenderName != null && t.AbsenderName.Contains(s))
                                      || (t.Kunde != null && t.Kunde.Firmenname.Contains(s))
                                      || (nummer != null && t.Id == nummer)
                                      || t.Nachrichten.Any(m => m.InhaltText != null && m.InhaltText.Contains(s)))
                .OrderByDescending(t => t.LetzteNachrichtAm);
        }
        else
        {
            abfrage = (sicht switch
            {
                "meine" => offen.Where(t => t.ZustaendigId == ich),
                "pool" => offen.Where(t => t.ZustaendigId == null),
                "erledigt" => alle.Where(t => t.Status == TicketStatus.Erledigt),
                _ => offen,
            }).OrderByDescending(t => t.NeuesSeit != null).ThenByDescending(t => t.LetzteNachrichtAm);
        }

        var roh = await abfrage
            .Take(s is null ? MaxZeilen : MaxTreffer)
            .Select(t => new
            {
                t.Id, t.Betreff, t.Status, t.AbsenderAdresse, t.AbsenderName, t.KundeId,
                Kunde = t.Kunde != null ? t.Kunde.Firmenname : null,
                t.ZustaendigId, Zustaendig = t.Zustaendig != null ? t.Zustaendig.Anzeigename : null,
                t.ErstelltAm, t.LetzteNachrichtAm, t.NeuesSeit,
            })
            .ToListAsync(ct);

        // Fundstelle im Text: ein Stück um den Treffer aus der jüngsten Nachricht, die ihn enthält
        var fundstellen = new Dictionary<int, string>();
        if (s is not null && roh.Count > 0)
        {
            var ids = roh.Select(t => t.Id).ToList();
            var stuecke = await db.TicketNachrichten.AsNoTracking()
                .Where(m => ids.Contains(m.TicketId) && m.InhaltText != null && m.InhaltText.Contains(s))
                .OrderByDescending(m => m.Zeitpunkt)
                .Select(m => new
                {
                    m.TicketId,
                    Stueck = m.InhaltText!.Substring(m.InhaltText.IndexOf(s) > 70 ? m.InhaltText.IndexOf(s) - 70 : 0, 240),
                })
                .Take(400).ToListAsync(ct);
            foreach (var stueck in stuecke)
                fundstellen.TryAdd(stueck.TicketId, System.Text.RegularExpressions.Regex.Replace(stueck.Stueck, @"\s+", " ").Trim());
        }

        var zeilen = roh.Select(t => new TicketZeile(
            t.Id, TicketRegeln.Nummer(t.Id), t.Betreff, TicketRegeln.StatusSchluessel(t.Status), TicketRegeln.StatusText(t.Status),
            t.AbsenderAdresse, t.AbsenderName, t.KundeId, t.Kunde, t.ZustaendigId, t.Zustaendig, t.ErstelltAm, t.LetzteNachrichtAm,
            t.Status != TicketStatus.Erledigt && t.NeuesSeit is not null && (t.ZustaendigId is null || t.ZustaendigId == ich),
            fundstellen.GetValueOrDefault(t.Id))).ToList();

        var k = await postfach.KonfigAsync(ct);
        return Ok(new TicketListe(zeilen, s is null ? sicht : "suche", meine, pool, offenZahl, ich, k.Eingerichtet, k.LetzterAbruf, k.LetzterFehler,
            k.AbrufAktiv && !instanz.Testsystem));
    }

    /// <summary>Posteingang jetzt einlesen (läuft im Produktivsystem sonst alle zwei Minuten, im Testsystem nur so).</summary>
    [HttpPost("abrufen")]
    public async Task<ActionResult<TicketAbruf>> Abrufen(CancellationToken ct) => Ok(await postfach.AbrufenAsync(ct));

    // --- Ein Ticket --------------------------------------------------------------------

    /// <summary>Der Zuständige (im Pool: wer auch immer aus dem Support) hat das Ticket geöffnet — „Neu“ verschwindet.</summary>
    [HttpPost("{id:int}/gesehen")]
    public async Task<IActionResult> Gesehen(int id, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var ich = await angemeldet.IdAsync(ct);
        if (ticket.NeuesSeit is not null && (ticket.ZustaendigId is null || ticket.ZustaendigId == ich))
        {
            ticket.NeuesSeit = null;
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    /// <summary>Zuweisen an eine Person mit der Rolle Support/Admin — oder zurück in den Pool (ohne Person).</summary>
    [HttpPost("{id:int}/zuweisen")]
    public async Task<IActionResult> Zuweisen(int id, TicketZuweisen daten, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var ich = await IchAsync(ct);
        if (ich is null)
            return Forbid();
        if (daten.MitarbeiterId == ticket.ZustaendigId)
            return NoContent();

        string vermerk;
        if (daten.MitarbeiterId is { } zielId)
        {
            var ziel = (await BearbeiterAsync(ct)).FirstOrDefault(m => m.Id == zielId);
            if (ziel is null)
                return BadRequest("Tickets können nur Personen mit der Rolle Support oder Admin zugewiesen werden.");
            vermerk = zielId == ich.Id ? "Übernommen" : $"Zugewiesen an {ziel.Name}";
            ticket.ZustaendigId = zielId;
            if (ticket.Status == TicketStatus.Neu)
                ticket.Status = TicketStatus.InArbeit;
            // Wer ein Ticket bekommt, soll es bemerken; wer es sich selbst nimmt, hat es vor sich
            ticket.NeuesSeit = zielId == ich.Id ? null : ticket.Status == TicketStatus.Erledigt ? null : DateTime.UtcNow;
        }
        else
        {
            vermerk = "Zurück in den Pool";
            ticket.ZustaendigId = null;
        }
        Vermerken(ticket, ich.Id, vermerk);
        await db.SaveChangesAsync(ct);
        await postfach.AkteAbgleichenAsync(ticket.Id, CancellationToken.None);
        return NoContent();
    }

    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> Status(int id, TicketStatusSetzen daten, CancellationToken ct)
    {
        if (TicketRegeln.StatusAus(daten.Status) is not { } status)
            return BadRequest("Unbekannter Status.");
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var ich = await IchAsync(ct);
        if (ich is null)
            return Forbid();
        if (ticket.Status == status)
            return NoContent();
        StatusSetzen(ticket, status, ich.Id);
        // Mehrere Wechsel kurz hintereinander (durchgeklickt, verklickt): Im Verlauf steht nur der letzte (MP 09.12.2026)
        var text = $"{TicketRegeln.StatusVermerk}{TicketRegeln.StatusText(status)}";
        var letzte = await db.TicketNachrichten.Where(n => n.TicketId == id)
            .OrderByDescending(n => n.Zeitpunkt).ThenByDescending(n => n.Id).FirstOrDefaultAsync(ct);
        if (letzte is not null && TicketRegeln.StatusVermerkErsetzen(
                letzte.Art, letzte.InhaltText, letzte.MitarbeiterId == ich.Id, DateTime.UtcNow - letzte.Zeitpunkt))
            (letzte.InhaltText, letzte.Zeitpunkt) = (text, DateTime.UtcNow);
        else
            Vermerken(ticket, ich.Id, text);
        await db.SaveChangesAsync(ct);
        await postfach.AkteAbgleichenAsync(ticket.Id, CancellationToken.None);
        return NoContent();
    }

    /// <summary>Interne Notiz — steht nur im Ticket, geht nie an den Kunden.</summary>
    [HttpPost("{id:int}/notiz")]
    public async Task<IActionResult> Notiz(int id, TicketNotiz daten, CancellationToken ct)
    {
        var text = (daten.Text ?? "").Trim();
        if (text.Length == 0)
            return BadRequest("Bitte einen Text eingeben.");
        if (text.Length > TicketRegeln.MaxNotiz)
            return BadRequest($"Die Notiz ist zu lang (höchstens {TicketRegeln.MaxNotiz} Zeichen).");
        if (!await db.Tickets.AnyAsync(t => t.Id == id, ct))
            return NotFound();
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        db.TicketNachrichten.Add(new TicketNachricht
        {
            TicketId = id, Art = TicketNachrichtArt.Notiz, Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, InhaltText = text,
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Kunden von Hand zuordnen oder die Zuordnung lösen.</summary>
    [HttpPost("{id:int}/kunde")]
    public async Task<IActionResult> Kunde(int id, TicketKundeSetzen daten, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        if (daten.KundeId is { } kundeId)
        {
            var name = await db.Kunden.AsNoTracking().Where(k => k.Id == kundeId).Select(k => k.Firmenname).FirstOrDefaultAsync(ct);
            if (name is null)
                return BadRequest("Diesen Kunden gibt es nicht (mehr).");
            ticket.KundeId = kundeId;
            ticket.AnsprechpartnerId = await db.Ansprechpartner.AsNoTracking()
                .Where(a => a.KundeId == kundeId && a.Email == ticket.AbsenderAdresse)
                .OrderByDescending(a => a.Aktiv).Select(a => (int?)a.Id).FirstOrDefaultAsync(ct);
            Vermerken(ticket, ich, $"Kunde zugeordnet: {name}");
        }
        else
        {
            ticket.KundeId = null;
            ticket.AnsprechpartnerId = null;
            Vermerken(ticket, ich, "Kundenzuordnung gelöst");
        }
        await db.SaveChangesAsync(ct);
        await postfach.AkteAbgleichenAsync(ticket.Id, CancellationToken.None);
        return NoContent();
    }

    /// <summary>
    /// Ticket löschen — gedacht für Spam (MP 09.12.2026). Weg sind das Ticket mit allen Nachrichten und
    /// Anhängen, sein Eintrag in der Kundenakte und die Mails im Postfach — endgültig. Support darf löschen, solange
    /// niemand geantwortet hat; ein Ticket mit Antwort an den Kunden löscht nur ein Admin. Wer wann
    /// welches Ticket gelöscht hat, steht im Audit-Log.
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Loeschen(int id, [FromServices] ILogger<TicketsController> log, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var beantwortet = await db.TicketNachrichten.AnyAsync(n => n.TicketId == id && n.Art == TicketNachrichtArt.Ausgehend, ct);
        if (beantwortet && !await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Auf dieses Ticket wurde schon geantwortet — löschen kann es nur ein Administrator. Bitte stattdessen auf „Erledigt“ setzen.");
        var eintraege = await db.Aktivitaeten
            .Where(a => a.Typ == AktivitaetsTyp.Ticket && a.VerweisTyp == AktivitaetsVerweisTyp.Ticket && a.VerweisId == id).ToListAsync(ct);
        // Die Kennungen der Mails vor dem Löschen lesen — danach weiß niemand mehr, welche es waren
        var mails = (await db.TicketNachrichten.AsNoTracking()
                .Where(n => n.TicketId == id && n.MessageId != null && n.PostfachGeloeschtAm == null
                            && (n.Art == TicketNachrichtArt.Eingehend || n.Art == TicketNachrichtArt.Ausgehend))
                .Select(n => new { n.Art, n.MessageId }).ToListAsync(ct))
            .Select(n => (n.Art, n.MessageId!)).ToList();
        db.Aktivitaeten.RemoveRange(eintraege);
        db.Tickets.Remove(ticket);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Ticket {Ticket} gelöscht von Mitarbeiter {Mitarbeiter}", id, await angemeldet.IdAsync(ct));
        // Auch im Postfach löschen — es ist klein, und Spam soll dort nicht liegen bleiben (MP 09.12.2026).
        // Gelingt das nicht, ist das Ticket trotzdem weg; der Hinweis sagt, dass die Mail noch im Postfach liegt.
        var hinweis = await postfach.MailsLoeschenAsync(mails, CancellationToken.None);
        return hinweis is null ? NoContent() : Ok(hinweis);
    }

    /// <summary>Kundensuche für die Zuordnung von Hand.</summary>
    [HttpGet("kunden")]
    public async Task<ActionResult<List<TicketKundenTreffer>>> Kunden([FromQuery] string? suche, CancellationToken ct)
    {
        if (MailZuordnung.Suchbegriff(suche) is not { } s)
            return Ok(new List<TicketKundenTreffer>());
        return Ok(await db.Kunden.AsNoTracking()
            .Where(k => k.Firmenname.Contains(s) || (k.Kundennummer != null && k.Kundennummer.StartsWith(s)))
            .OrderBy(k => k.Firmenname).Take(MailZuordnung.MaxSuchtreffer)
            .Select(k => new TicketKundenTreffer(k.Id, k.Firmenname, k.Kundennummer)).ToListAsync(ct));
    }

    // --- Antworten ---------------------------------------------------------------------

    /// <summary>Vorbelegung des Antwortfelds: Anrede und Signatur — oder ein Textbaustein mit gefüllten Platzhaltern.</summary>
    [HttpGet("{id:int}/entwurf")]
    public async Task<ActionResult<TicketEntwurf>> Entwurf(int id, [FromQuery] int? bausteinId, CancellationToken ct)
    {
        var ticket = await db.Tickets.AsNoTracking().Include(t => t.Kunde).FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var ich = await IchAsync(ct);
        if (ich is null)
            return Forbid();
        var k = await postfach.KonfigAsync(ct);
        var ansprechpartner = ticket.AnsprechpartnerId is not { } apId ? null
            : await db.Ansprechpartner.AsNoTracking().FirstOrDefaultAsync(a => a.Id == apId, ct);
        var briefanrede = ansprechpartner?.Briefanrede() ?? MailRegeln.OhneAnrede;
        var signatur = TicketRegeln.Signatur(ich.Anzeigename, k.SignaturHtml);
        var hinweise = new List<string>();
        List<TicketAnhangInfo>? bausteinAnhaenge = null;

        string html;
        if (bausteinId is { } bId)
        {
            var baustein = await Vorlagen().AsNoTracking().Where(b => b.Id == bId)
                .Select(b => new
                {
                    b.InhaltHtml,
                    Anhaenge = b.Anhaenge.OrderBy(a => a.Dateiname).Select(a => new TicketAnhangInfo(a.Id, a.Dateiname, a.Groesse)).ToList(),
                }).FirstOrDefaultAsync(ct);
            if (baustein is null)
                return BadRequest("Diesen Textbaustein gibt es nicht (mehr).");
            var werte = MailRegeln.Werte(
                ticket.Kunde?.Firmenname ?? "", ticket.Kunde?.Kundennummer,
                ansprechpartner is null ? ticket.AbsenderName : $"{ansprechpartner.Vorname} {ansprechpartner.Nachname}".Trim(),
                ticket.AbsenderAdresse, ich.Anzeigename, k.Adresse, signatur, briefanrede);
            werte["Ticket.Nummer"] = TicketRegeln.Nummer(ticket.Id);
            werte["Ticket.Betreff"] = ticket.Betreff;
            html = MailRegeln.Fuellen(baustein.InhaltHtml, werte, html: true);
            // Setzt der Baustein die Signatur nicht selbst ein, kommt sie ans Ende
            if (!MailRegeln.EnthaeltSignatur(baustein.InhaltHtml))
                html += $"\n<p>{signatur}</p>";
            if (MailRegeln.Offene(html) is { Count: > 0 } offene)
                hinweise.Add($"Bitte noch ersetzen: {string.Join(", ", offene.Select(o => "{{" + o + "}}"))}");
            bausteinAnhaenge = baustein.Anhaenge;
        }
        else
        {
            html = TicketRegeln.LeereAntwort(briefanrede, signatur);
        }
        return Ok(new TicketEntwurf(OdooMailvorlage.Saeubern(html), ticket.AbsenderAdresse, TicketRegeln.AntwortBetreff(ticket.Betreff, ticket.Id), hinweise, bausteinAnhaenge, Umleitung(ich, k).Hinweis));
    }

    // Base64 macht aus 18 MB Anhängen rund 24 MB; dazu Luft für den Text — unter den 30 MB, die IIS ohne eigene Einstellung annimmt
    private const long MaxAntwortBytes = MailUebernahme.MaxGesamtBytes / 3 * 4 + 4_000_000;
    private const int MaxAnhaengeJeAntwort = 20;

    /// <summary>
    /// Antwort über das Support-Postfach senden — an die Empfänger aus dem Antwortformular (sie
    /// werden am Ticket gespeichert), mit eigenen Dateien und den angehakten Dateien eines
    /// Textbausteins. Danach wartet das Ticket auf den Kunden (oder ist erledigt); wer antwortet,
    /// ohne dass jemand zuständig ist, übernimmt das Ticket.
    /// </summary>
    [HttpPost("{id:int}/antworten")]
    [RequestSizeLimit(MaxAntwortBytes)]
    public async Task<ActionResult<TicketGesendet>> Antworten(int id, TicketAntwort daten, CancellationToken ct)
    {
        if ((daten.Html ?? "").Length > MaxAntwortHtml)
            return BadRequest("Der Text der Antwort ist zu groß — eingefügte Bilder bitte als Anhang mitschicken.");
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        var ich = await IchAsync(ct);
        if (ich is null)
            return Forbid();

        var html = OdooMailvorlage.Saeubern(daten.Html).Trim();
        if (TicketRegeln.TextAusHtml(html).Length == 0)
            return BadRequest("Die Antwort ist leer.");
        if (MailRegeln.Offene(html) is { Count: > 0 } offene)
            return BadRequest($"Im Text stehen noch Platzhalter: {string.Join(", ", offene.Select(o => "{{" + o + "}}"))} — bitte ersetzen oder löschen.");

        var k = await postfach.KonfigAsync(ct);
        if (!k.Eingerichtet)
            return BadRequest(TicketPostfachDienst.NichtEingerichtet);
        var (empfaengerFehler, anTicket, ccTicket) = EmpfaengerPruefen(daten.An, daten.Cc, ticket.AbsenderAdresse, k.Adresse);
        if (empfaengerFehler is not null)
            return BadRequest(empfaengerFehler);

        // Anhänge: eigene Dateien und die angehakten des Textbausteins
        var anhaenge = new List<(string Dateiname, byte[] Inhalt)>();
        foreach (var upload in daten.Anhaenge ?? [])
        {
            var name = Dateinamen.Sicher(upload.Dateiname, 200, "anhang");
            byte[] inhalt;
            try { inhalt = Convert.FromBase64String(upload.InhaltBase64 ?? ""); }
            catch (FormatException) { return BadRequest($"„{name}“ ist nicht lesbar angekommen — bitte noch einmal auswählen."); }
            if (inhalt.Length == 0)
                return BadRequest($"„{name}“ ist leer.");
            if (AnhangAbgleich.IstGesperrt(name))
                return BadRequest($"„{name}“ kann nicht gesendet werden (Dateiart nicht zugelassen).");
            anhaenge.Add((name, inhalt));
        }
        if (daten.BausteinAnhangIds is { Count: > 0 } bausteinIds)
        {
            var ausBaustein = await db.TextbausteinAnhaenge.AsNoTracking()
                .Where(a => bausteinIds.Contains(a.Id) && Vorlagen().Any(v => v.Id == a.TextbausteinId))
                .OrderBy(a => a.Id).Select(a => new { a.Dateiname, a.Inhalt }).Take(MaxAnhaengeJeAntwort + 1).ToListAsync(ct);
            anhaenge.AddRange(ausBaustein.Select(a => (a.Dateiname, a.Inhalt)));
        }
        if (anhaenge.Count > MaxAnhaengeJeAntwort)
            return BadRequest($"Zu viele Anhänge (höchstens {MaxAnhaengeJeAntwort}).");
        if (MailUebernahme.AnhaengeFehler(anhaenge.Select(a => a.Inhalt.LongLength).ToList()) is { } anhangFehler)
            return BadRequest(anhangFehler);

        var umleitung = Umleitung(ich, k);
        if (umleitung is { Aktiv: true, Adresse: null })
            return BadRequest(umleitung.Hinweis);
        var an = umleitung.Aktiv ? umleitung.Adresse! : anTicket;
        var cc = umleitung.Aktiv ? [] : TicketWeiterleitung.CcListe(ccTicket);
        var eigentlich = ccTicket is null ? anTicket : $"{anTicket} (Cc {ccTicket.Replace(";", ",")})";

        var faden = await db.TicketNachrichten.AsNoTracking()
            .Where(n => n.TicketId == id && (n.Art == TicketNachrichtArt.Eingehend || n.Art == TicketNachrichtArt.Ausgehend))
            .OrderBy(n => n.Zeitpunkt).ThenBy(n => n.Id)
            .Select(n => new { n.Id, n.Art, n.Automatisch, n.MessageId, n.Zeitpunkt, n.Von, n.VonName })
            .ToListAsync(ct);
        var letzte = faden.LastOrDefault(n => n.Art == TicketNachrichtArt.Eingehend && !n.Automatisch);
        // Ersatz-Kennungen (Mail ohne Message-ID) kennt nur die Kundenzentrale — sie gehören in keinen Kopf
        var referenzen = faden.Select(n => n.MessageId).OfType<string>()
            .Where(m => !m.StartsWith("ohne-kennung-", StringComparison.Ordinal)).TakeLast(30).ToList();
        var antwortAuf = letzte?.MessageId is { } l && referenzen.Contains(l) ? l : referenzen.LastOrDefault();

        var koerper = (umleitung.Aktiv ? TicketRegeln.UmleitungsVermerk(eigentlich, instanz.Testsystem) : "") + html;
        if (daten.MitZitat && letzte is not null)
        {
            var inhalt = await db.TicketNachrichten.AsNoTracking().Where(n => n.Id == letzte.Id)
                .Select(n => new { n.InhaltHtml, n.InhaltText }).FirstAsync(ct);
            koerper += "\n<br>\n" + TicketRegeln.Zitat(Ortszeit.VonUtc(letzte.Zeitpunkt), letzte.VonName, letzte.Von, inhalt.InhaltHtml, inhalt.InhaltText);
        }

        var betreff = TicketRegeln.AntwortBetreff(ticket.Betreff, ticket.Id);
        var kennung = TicketRegeln.NeueKennung(Guid.NewGuid(), k.Adresse);
        var (fehler, hinweis) = await postfach.SendenAsync(new TicketPostfachDienst.Ausgang(
            an, cc, betreff, koerper, TicketRegeln.TextAusHtml(koerper), kennung, antwortAuf, referenzen, anhaenge), ct);
        if (fehler is not null)
            return StatusCode(StatusCodes.Status502BadGateway, fehler);

        // Die Mail ist draußen — das Festhalten darf an einem abgebrochenen Aufruf nicht mehr scheitern
        var jetzt = DateTime.UtcNow;
        var hinweise = new[] { umleitung.Aktiv ? $"Umgeleitet: ging an {an} statt an {eigentlich}." : null, hinweis }.OfType<string>().ToList();
        await EmpfaengerSetzenAsync(ticket, anTicket, ccTicket, ich.Id, CancellationToken.None);
        ticket.Nachrichten.Add(new TicketNachricht
        {
            Art = TicketNachrichtArt.Ausgehend, Zeitpunkt = jetzt, MitarbeiterId = ich.Id,
            Von = k.Adresse, VonName = k.AbsenderName.Length > 0 ? k.AbsenderName : null,
            An = an, Cc = cc.Count > 0 ? string.Join("; ", cc) : null, Betreff = betreff,
            InhaltHtml = html, MessageId = kennung,
            Hinweis = hinweise.Count > 0 ? string.Join(" ", hinweise) : null,
            Anhaenge = anhaenge.Select(a => new TicketAnhang { Dateiname = a.Dateiname, Groesse = a.Inhalt.LongLength, Inhalt = a.Inhalt }).ToList(),
        });
        ticket.ZustaendigId ??= ich.Id;
        ticket.LetzteNachrichtAm = jetzt;
        ticket.NeuesSeit = null;
        // Nach dem Senden wartet das Ticket auf den Kunden — erledigt wird von Hand (MP 09.12.2026)
        StatusSetzen(ticket, TicketStatus.WartetAufKunde, ich.Id);
        await db.SaveChangesAsync(CancellationToken.None);
        await postfach.AkteAbgleichenAsync(ticket.Id, CancellationToken.None);
        return Ok(new TicketGesendet(cc.Count > 0 ? $"{an} (Cc {string.Join(", ", cc)})" : an, hinweise.Count > 0 ? string.Join(" ", hinweise) : null));
    }

    // --- Empfänger ---------------------------------------------------------------------

    /// <summary>Wer die Antworten bekommt: ein Empfänger (An) und beliebige weitere in Cc — z. B. wenn die erste Mail von einem Kollegen weitergeleitet wurde.</summary>
    [HttpPost("{id:int}/empfaenger")]
    public async Task<IActionResult> Empfaenger(int id, TicketEmpfaenger daten, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (ticket is null)
            return NotFound();
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        var k = await postfach.KonfigAsync(ct);
        var (fehler, an, cc) = EmpfaengerPruefen(daten.An, daten.Cc, ticket.AbsenderAdresse, k.Adresse);
        if (fehler is not null)
            return BadRequest(fehler);
        await EmpfaengerSetzenAsync(ticket, an, cc, ich, ct);
        await db.SaveChangesAsync(ct);
        await postfach.AkteAbgleichenAsync(ticket.Id, CancellationToken.None);
        return NoContent();
    }

    /// <summary>Prüft die Eingabe: genau ein gültiger Empfänger (leer = wie bisher), Cc ohne Doppelte, nie das Support-Postfach selbst.</summary>
    private static (string? Fehler, string An, string? Cc) EmpfaengerPruefen(string? anRoh, string? ccRoh, string bisherAn, string supportAdresse)
    {
        var (an, anFalsch) = MailRegeln.Adressen(string.IsNullOrWhiteSpace(anRoh) ? bisherAn : anRoh);
        if (anFalsch.Count > 0 || an.Count == 0)
            return ($"Keine gültige Empfängeradresse: {string.Join(", ", anFalsch)}", bisherAn, null);
        var (cc, ccFalsch) = MailRegeln.Adressen(ccRoh);
        if (ccFalsch.Count > 0)
            return ($"Keine gültige Adresse in Cc: {string.Join(", ", ccFalsch)}", bisherAn, null);
        // Mehrere Adressen im Feld „An“: Die erste ist der Empfänger, die übrigen gehen in Cc
        var alle = an.Skip(1).Concat(cc).ToList();
        if (alle.Count > TicketWeiterleitung.MaxCc)
            return ($"Zu viele Empfänger (höchstens {TicketWeiterleitung.MaxCc} in Cc).", bisherAn, null);
        var support = MailZuordnung.Normalisieren(supportAdresse);
        if (an[0] == support)
            return ("Das Support-Postfach selbst kann nicht Empfänger sein.", bisherAn, null);
        return (null, an[0], TicketWeiterleitung.CcText(alle, [an[0], support]));
    }

    private async Task EmpfaengerSetzenAsync(Ticket ticket, string an, string? cc, int mitarbeiterId, CancellationToken ct)
    {
        var anGeaendert = !string.Equals(ticket.AbsenderAdresse, an, StringComparison.OrdinalIgnoreCase);
        if (!anGeaendert && string.Equals(ticket.CcAdressen ?? "", cc ?? "", StringComparison.OrdinalIgnoreCase))
            return;
        if (anGeaendert)
        {
            ticket.AbsenderAdresse = an;
            // Der Name gehörte zur alten Adresse
            ticket.AbsenderName = null;
            if (ticket.KundeId is null)
                (ticket.KundeId, ticket.AnsprechpartnerId) = await postfach.KundeZuAsync(an, ct);
        }
        ticket.CcAdressen = cc;
        Vermerken(ticket, mitarbeiterId, $"Empfänger geändert: An {an}{(cc is null ? "" : $", Cc {cc.Replace(";", ",")}")}");
    }

    // --- Antwortvorlagen ---------------------------------------------------------------

    private const string VorlagenVerwendung = TicketAbfragen.VorlagenVerwendung;
    private const int MaxVorlageHtml = 200_000;

    private IQueryable<Textbaustein> Vorlagen() => TicketAbfragen.Vorlagen(db);

    /// <summary>Antwortvorlagen des Ticketsystems — Textbausteine mit der Verwendung „Ticket“; pflegen dürfen sie alle, die Tickets bearbeiten.</summary>
    [HttpGet("vorlagen")]
    public async Task<ActionResult<List<TicketVorlageZeile>>> VorlagenListe(CancellationToken ct) =>
        Ok(await Vorlagen().AsNoTracking().OrderBy(b => b.Name)
            .Select(b => new TicketVorlageZeile(b.Id, b.Name, b.GeaendertAm, b.GeaendertVon != null ? b.GeaendertVon.Anzeigename : null, b.OdooId != null))
            .ToListAsync(ct));

    [HttpGet("vorlagen/{vorlageId:int}")]
    public async Task<ActionResult<TicketVorlage>> VorlageLesen(int vorlageId, CancellationToken ct) =>
        await Vorlagen().AsNoTracking().Where(b => b.Id == vorlageId)
            .Select(b => new TicketVorlage(b.Id, b.Name, b.InhaltHtml)).FirstOrDefaultAsync(ct) is { } v ? Ok(v) : NotFound();

    [HttpPost("vorlagen")]
    public async Task<ActionResult<int>> VorlageAnlegen(TicketVorlageSpeichern daten, CancellationToken ct)
    {
        if (VorlagePruefen(daten, out var name, out var html) is { } fehler)
            return BadRequest(fehler);
        var vorlage = new Textbaustein
        {
            Name = name, InhaltHtml = html, Verwendung = VorlagenVerwendung, Aktiv = true,
            GeaendertAm = DateTime.UtcNow, GeaendertVonId = await angemeldet.IdAsync(ct),
        };
        db.Textbausteine.Add(vorlage);
        await db.SaveChangesAsync(ct);
        return Ok(vorlage.Id);
    }

    [HttpPut("vorlagen/{vorlageId:int}")]
    public async Task<IActionResult> VorlageAendern(int vorlageId, TicketVorlageSpeichern daten, CancellationToken ct)
    {
        if (VorlagePruefen(daten, out var name, out var html) is { } fehler)
            return BadRequest(fehler);
        var vorlage = await Vorlagen().FirstOrDefaultAsync(b => b.Id == vorlageId, ct);
        if (vorlage is null)
            return NotFound();
        (vorlage.Name, vorlage.InhaltHtml, vorlage.Hinweise) = (name, html, null);
        // Aus Odoo übernommen und hier geändert: Die nächste Übernahme überschreibt sie nicht mehr
        vorlage.LokalGeaendert = vorlage.OdooId is not null;
        vorlage.GeaendertAm = DateTime.UtcNow;
        vorlage.GeaendertVonId = await angemeldet.IdAsync(ct);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("vorlagen/{vorlageId:int}")]
    public async Task<IActionResult> VorlageLoeschen(int vorlageId, CancellationToken ct)
    {
        var vorlage = await Vorlagen().FirstOrDefaultAsync(b => b.Id == vorlageId, ct);
        if (vorlage is null)
            return NotFound();
        if (vorlage.OdooId is null)
        {
            db.Textbausteine.Remove(vorlage);
        }
        else
        {
            // Aus Odoo übernommen: als Merker stehen lassen, sonst käme sie bei der nächsten Übernahme wieder
            vorlage.EntferntAm = DateTime.UtcNow;
            vorlage.EntferntVonId = await angemeldet.IdAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Eine gesendete Antwort als Entwurf einer Vorlage: Anrede und Signatur werden zu Platzhaltern,
    /// der Rest bleibt stehen und wird vor dem Speichern von Hand verallgemeinert. Speichert nichts.
    /// </summary>
    [HttpGet("nachrichten/{nachrichtId:int}/als-vorlage")]
    public async Task<ActionResult<TicketVorlage>> AlsVorlage(int nachrichtId, CancellationToken ct)
    {
        var n = await db.TicketNachrichten.AsNoTracking()
            .Where(x => x.Id == nachrichtId && x.Art == TicketNachrichtArt.Ausgehend)
            .Select(x => new { x.InhaltHtml, x.Ticket!.Betreff, Mitarbeiter = x.Mitarbeiter != null ? x.Mitarbeiter.Anzeigename : null })
            .FirstOrDefaultAsync(ct);
        if (n is null)
            return NotFound();
        var k = await postfach.KonfigAsync(ct);
        return Ok(new TicketVorlage(null, VorgangsHilfen.Kuerzen(n.Betreff, 150),
            TicketRegeln.AlsVorlage(n.InhaltHtml, n.Mitarbeiter, k.SignaturHtml)));
    }

    private static string? VorlagePruefen(TicketVorlageSpeichern daten, out string name, out string html)
    {
        name = (daten.Name ?? "").Trim();
        html = "";
        if (name.Length is 0 or > 150)
            return "Die Vorlage braucht einen Namen (höchstens 150 Zeichen).";
        if ((daten.Html ?? "").Length > MaxVorlageHtml)
            return "Der Text der Vorlage ist zu groß — eingefügte Bilder bitte weglassen.";
        html = OdooMailvorlage.Saeubern(daten.Html).Trim();
        return TicketRegeln.TextAusHtml(html).Length == 0 ? "Die Vorlage ist leer." : null;
    }

    // --- Administration → Ticket-Postfach ----------------------------------------------

    [Authorize(Policy = "Admin")]
    [HttpGet("postfach")]
    public async Task<ActionResult<TicketPostfach>> Postfach([FromServices] GeheimnisDienst geheimnisse, CancellationToken ct)
    {
        var k = await postfach.KonfigAsync(ct);
        var gesetzt = (await geheimnisse.StatusAsync(ct)).Where(g => g.Schluessel == GeheimnisSchluessel.TicketsPasswort)
            .Select(g => (DateTime?)g.GesetztAm).FirstOrDefault();
        // „Gesetzt“ heißt hier auch: auf diesem System lesbar — eine Kopie aus dem Produktivsystem ist es im Testsystem nicht
        if (gesetzt is not null && await geheimnisse.HolenAsync(GeheimnisSchluessel.TicketsPasswort, ct) is null)
            gesetzt = null;
        return Ok(new TicketPostfach(k.ImapHost, k.ImapPort, k.SmtpHost, k.SmtpPort, k.Benutzer, k.Adresse, k.AbsenderName,
            k.SignaturHtml, k.OrdnerVerarbeitet, k.AbrufAktiv, k.AntwortenFreigegeben, gesetzt, k.LetzterAbruf, k.LetzterFehler, instanz.Testsystem,
            k.AufraeumTage, k.LetztesAufraeumen));
    }

    [Authorize(Policy = "Admin")]
    [HttpPut("postfach")]
    public async Task<IActionResult> PostfachSpeichern(TicketPostfachSpeichern d, [FromServices] GeheimnisDienst geheimnisse, CancellationToken ct)
    {
        string T(string? text) => (text ?? "").Trim();
        var (imap, smtp, benutzer, adresse) = (T(d.ImapHost), T(d.SmtpHost), T(d.Benutzer), T(d.Adresse).ToLowerInvariant());
        if (TicketRegeln.PostfachFehler(imap, d.ImapPort, smtp, d.SmtpPort, benutzer, adresse) is { } fehler)
            return BadRequest(fehler);
        var name = T(d.AbsenderName);
        if (name.Length > 100 || name.Any(char.IsControl))
            return BadRequest("Der Absendername ist zu lang (höchstens 100 Zeichen).");
        var ordner = T(d.OrdnerVerarbeitet) is { Length: > 0 } o ? o : TicketPostfachKonfig.StandardOrdner;
        if (ordner.Length > 60 || !ordner.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_'))
            return BadRequest("Der Ordnername darf nur Buchstaben, Ziffern, Leerzeichen, - und _ enthalten (höchstens 60 Zeichen).");
        var signatur = TicketRegeln.SignaturAufraeumen(OdooMailvorlage.Saeubern(d.SignaturHtml));
        if (signatur.Length > 3500)
            return BadRequest($"Die Support-Angaben sind auch aufgeräumt noch zu umfangreich ({signatur.Length} von höchstens 3500 Zeichen samt Formatierung) — bitte den Text markieren und „Formatierung entfernen“ wählen oder kürzen.");
        if (!string.IsNullOrEmpty(d.Passwort) && d.Passwort.Length > 500)
            return BadRequest("Das Passwort ist zu lang.");
        if (d.AufraeumTage is < 0 or > 3650)
            return BadRequest("Die Frist für das Aufräumen muss zwischen 0 (nie) und 3650 Tagen liegen.");

        await postfach.SetzenAsync(new Dictionary<string, string>
        {
            [EinstellungsSchluessel.TicketsImapHost] = imap,
            [EinstellungsSchluessel.TicketsImapPort] = d.ImapPort.ToString(),
            [EinstellungsSchluessel.TicketsSmtpHost] = smtp,
            [EinstellungsSchluessel.TicketsSmtpPort] = d.SmtpPort.ToString(),
            [EinstellungsSchluessel.TicketsBenutzer] = benutzer,
            [EinstellungsSchluessel.TicketsAdresse] = adresse,
            [EinstellungsSchluessel.TicketsAbsenderName] = name,
            [EinstellungsSchluessel.TicketsSignaturHtml] = signatur,
            [EinstellungsSchluessel.TicketsOrdnerVerarbeitet] = ordner,
            [EinstellungsSchluessel.TicketsAbrufAktiv] = d.AbrufAktiv ? "Ja" : "Nein",
            [EinstellungsSchluessel.TicketsAntwortenFreigegeben] = d.AntwortenFreigegeben ? "Ja" : "Nein",
            [EinstellungsSchluessel.TicketsAufraeumTage] = d.AufraeumTage.ToString(),
        }, ct);
        // Das Passwort wird nur geschrieben, nie zurückgegeben — und nicht getrimmt: Leerzeichen können dazugehören
        if (!string.IsNullOrEmpty(d.Passwort))
            await geheimnisse.SetzenAsync(GeheimnisSchluessel.TicketsPasswort, d.Passwort, ct);
        return NoContent();
    }

    /// <summary>Postfach jetzt aufräumen (läuft im Produktivsystem sonst einmal nachts, im Testsystem nur so).</summary>
    [Authorize(Policy = "Admin")]
    [HttpPost("postfach/aufraeumen")]
    public async Task<ActionResult<TicketAufraeumen>> PostfachAufraeumen(CancellationToken ct) => Ok(await postfach.AufraeumenAsync(ct));

    /// <summary>Anmeldung an Posteingang und Postausgang prüfen — liest und sendet nichts.</summary>
    [Authorize(Policy = "Admin")]
    [HttpPost("postfach/pruefen")]
    public async Task<ActionResult<TicketPostfachPruefung>> PostfachPruefen(CancellationToken ct) => Ok(await postfach.PruefenAsync(ct));

    // --- Hilfen ------------------------------------------------------------------------

    private sealed record UmleitungInfo(bool Aktiv, string? Adresse, string? Hinweis);

    /// <summary>
    /// Gehen Antworten an den Kunden? Im Testsystem nie: an den Mitarbeiter selbst, ersatzweise an
    /// die feste Umleitungsadresse der Instanz. Im Produktivsystem erst, wenn ein Admin „Antworten
    /// gehen an den Kunden“ eingeschaltet hat — bis dahin Probebetrieb, ebenfalls an den Mitarbeiter.
    /// </summary>
    private UmleitungInfo Umleitung(Mitarbeiter? ich, TicketPostfachKonfig k)
    {
        if (instanz.Testsystem)
        {
            var ziel = MailRegeln.TestsystemUmleitung(ich?.Email, instanz.MailUmleitung);
            return new UmleitungInfo(true, ziel, ziel is null
                ? "Testsystem: An deinem Benutzer ist keine E-Mail-Adresse hinterlegt, und es ist keine Umleitungsadresse eingetragen — es kann nichts gesendet werden."
                : $"Testsystem: Antworten gehen an {ziel}, nie an den Kunden.");
        }
        if (k.AntwortenFreigegeben)
            return new UmleitungInfo(false, null, null);
        var eigene = MailRegeln.EchteAdresse(ich?.Email);
        return new UmleitungInfo(true, eigene, eigene is null
            ? "Probebetrieb: Antworten an Kunden sind noch nicht freigegeben, und an deinem Benutzer ist keine E-Mail-Adresse hinterlegt — es kann nichts gesendet werden."
            : $"Probebetrieb: Antworten gehen an dich selbst ({eigene}), nicht an den Kunden. Freigeben kann ein Administrator unter Administration → Ticket-Postfach.");
    }

    private static void StatusSetzen(Ticket ticket, TicketStatus status, int mitarbeiterId)
    {
        ticket.Status = status;
        if (status == TicketStatus.Erledigt)
        {
            ticket.ErledigtAm = DateTime.UtcNow;
            ticket.ErledigtVonId = mitarbeiterId;
            ticket.NeuesSeit = null;
        }
        else
        {
            ticket.ErledigtAm = null;
            ticket.ErledigtVonId = null;
        }
    }

    private void Vermerken(Ticket ticket, int mitarbeiterId, string text) =>
        db.TicketNachrichten.Add(new TicketNachricht
        {
            TicketId = ticket.Id, Art = TicketNachrichtArt.Ereignis, Zeitpunkt = DateTime.UtcNow, MitarbeiterId = mitarbeiterId, InhaltText = text,
        });

    /// <summary>Wem ein Ticket zugewiesen werden kann: aktive Mitarbeiter mit der Rolle Support oder Admin.</summary>
    private Task<List<AuswahlEintrag>> BearbeiterAsync(CancellationToken ct) => TicketAbfragen.BearbeiterAsync(db, ct);

    private async Task<Mitarbeiter?> IchAsync(CancellationToken ct) =>
        await angemeldet.IdAsync(ct) is { } id ? await db.Mitarbeiter.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct) : null;
}
