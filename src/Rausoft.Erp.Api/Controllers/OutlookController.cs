using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Outlook-Anbindung, Durchstich (26.11.2026): Die Kundenzentrale bleibt bei der
/// Windows-Anmeldung. Für den Entwurf im eigenen Postfach meldet sich der Browser des
/// Mitarbeiters selbst bei Microsoft an (öffentlicher Client mit PKCE) — der Server sieht nie
/// ein Graph-Token und speichert keines. Das Add-in schickt nur Absender, Empfänger, Betreff
/// und Kennung der geöffneten Mail; gespeichert wird im Durchstich nichts.
/// </summary>
[ApiController]
[Route("api/outlook")]
public class OutlookController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, InstanzOptionen instanz) : ControllerBase
{
    private const int MaxEmpfaenger = 50;

    [HttpGet("konfiguration")]
    public async Task<ActionResult<OutlookKonfiguration>> Konfiguration(CancellationToken ct)
    {
        var w = await db.Einstellungen.AsNoTracking().Where(e => e.Schluessel.StartsWith("Outlook."))
            .ToDictionaryAsync(e => e.Schluessel, e => e.Wert, ct);
        // Beide Werte landen in einer Adresse bei Microsoft — nur echte Kennungen durchlassen
        var tenant = Guid.TryParse(w.GetValueOrDefault(EinstellungsSchluessel.OutlookTenantId), out var t) ? t.ToString() : null;
        var client = Guid.TryParse(w.GetValueOrDefault(EinstellungsSchluessel.OutlookClientId), out var c) ? c.ToString() : null;
        var ich = await IchAsync(ct);
        return Ok(new OutlookKonfiguration(
            tenant is not null && client is not null, tenant, client,
            ich?.Email is { } mail && !mail.EndsWith("@ad.lokal", StringComparison.OrdinalIgnoreCase) && !mail.EndsWith("@localhost") ? mail : null,
            ich?.Anzeigename ?? "(unbekannt)",
            instanz.Testsystem,
            // Testsystem: an den Mitarbeiter selbst, ersatzweise an die feste Umleitungsadresse
            instanz.Testsystem ? MailRegeln.TestsystemUmleitung(ich?.Email, instanz.MailUmleitung) ?? "" : null));
    }

    /// <summary>Manifest des Add-ins für diese Instanz — zum Hochladen in Outlook bzw. im M365 Admin Center.</summary>
    [HttpGet("manifest")]
    [Authorize(Policy = "Admin")]
    public IActionResult Manifest()
    {
        var basis = $"{Request.Scheme}://{Request.Host}{Request.PathBase}/";
        if (Request.Scheme != Uri.UriSchemeHttps)
            return BadRequest("Outlook lädt Add-ins nur über https — bitte die Kundenzentrale über ihre https-Adresse öffnen und das Manifest dort herunterladen.");
        return File(Encoding.UTF8.GetBytes(OutlookManifest.Erzeugen(basis, instanz.Testsystem)), "application/xml",
            instanz.Testsystem ? "kundenzentrale-test-outlook.xml" : "kundenzentrale-outlook.xml");
    }

    /// <summary>Zu welchem Kunden gehört diese Mail? Nur Auskunft — der Durchstich speichert nichts.</summary>
    [HttpPost("zuordnung")]
    public async Task<ActionResult<OutlookZuordnung>> Zuordnung(OutlookMail mail, [FromServices] FreigabesperrenDienst sperren,
        [FromServices] VertragsEingangDienst vertragsEingang, [FromServices] MailUebernahmeDienst uebernahme, CancellationToken ct)
    {
        var ich = await IchAsync(ct);
        var name = ich?.Anzeigename ?? "(unbekannt)";
        if ((mail.Empfaenger?.Count ?? 0) > MaxEmpfaenger)
            return BadRequest("Zu viele Empfänger.");

        var eigene = await EigeneDomaenenAsync(ct);
        var fremde = MailZuordnung.Fremde(new[] { mail.Absender }.Concat(mail.Empfaenger ?? []), eigene);
        var perAdresse = fremde.Count == 0 ? [] : await db.Ansprechpartner.AsNoTracking()
            .Where(a => a.Aktiv && a.Email != null && fremde.Contains(a.Email))
            .Select(a => new { a.KundeId, Name = (a.Vorname + " " + a.Nachname).Trim() })
            .ToListAsync(ct);
        var perDomaene = new List<int>();
        if (perAdresse.Count == 0)
            foreach (var domaene in MailZuordnung.SuchDomaenen(fremde))
            {
                var ende = "@" + domaene;
                perDomaene.AddRange(await db.Ansprechpartner.AsNoTracking()
                    .Where(a => a.Aktiv && a.Email != null && a.Email.EndsWith(ende))
                    .Select(a => a.KundeId).Distinct().Take(20).ToListAsync(ct));
            }

        var (art, ids) = MailZuordnung.Entscheiden(fremde.Count > 0, perAdresse.Select(a => a.KundeId).ToList(), perDomaene);
        // Von Hand gewählt (MP 08.12.2026): Der Mitarbeiter weiß, wohin die Mail gehört — auch wenn Adresse und Domäne nichts finden
        if (mail.KundeId is { } gewaehlt)
        {
            if (!await db.Kunden.AsNoTracking().AnyAsync(k => k.Id == gewaehlt, ct))
                return BadRequest("Der gewählte Kunde existiert nicht mehr — bitte neu suchen.");
            art = MailZuordnung.Gewaehlt;
            ids = [gewaehlt];
        }
        // Achtung-Hinweise gehören auch ins Outlook: Wer dort antwortet, soll wissen, was am Kunden gilt
        var hinweise = ids.Count == 0 ? null : (await db.KundenHinweise.AsNoTracking().Where(h => ids.Contains(h.KundeId))
                .OrderBy(h => h.ErstelltAm).ThenBy(h => h.Id).Select(h => new { h.KundeId, h.Text }).ToListAsync(ct))
            .ToLookup(h => h.KundeId, h => h.Text);
        // … und zuerst die automatischen Sperren: unterschriebener Vertrag fehlt, also z. B. noch keine World-Check-Daten
        var kundenSperren = await sperren.TexteAsync(ids, ct);
        List<string>? HinweiseZu(int kunde)
        {
            var alle = kundenSperren[kunde].Concat(hinweise is null ? [] : hinweise[kunde]).ToList();
            return alle.Count == 0 ? null : alle;
        }
        // Verträge, deren unterschriebene Fassung fehlt: Kommt sie mit dieser Mail, lässt sie sich gleich ablegen
        var offeneVertraege = await vertragsEingang.OffeneAsync(ids, ct);
        // … und alle Vertragsakten: Ein Vertrag von vor der Kundenzentrale hat keinen Entwurf, er kommt als neues Dokument dazu
        var akten = await vertragsEingang.AktenAsync(ids, ct);
        // Steht die Mail schon in der Akte? Dann bietet das Add-in das Übernehmen nicht noch einmal an
        var schonDa = await uebernahme.SchonUebernommenAsync(ids.ToList(), mail.MessageId, ct);
        var kunden = ids.Count == 0 ? [] : (await db.Kunden.AsNoTracking().Where(k => ids.Contains(k.Id))
                .Select(k => new { k.Id, k.Firmenname, k.Kundennummer }).ToListAsync(ct))
            .Select(k => new OutlookKunde(k.Id, k.Firmenname, k.Kundennummer, perAdresse.FirstOrDefault(a => a.KundeId == k.Id)?.Name,
                HinweiseZu(k.Id),
                offeneVertraege[k.Id].Select(v => new OutlookVertrag(v.BestandteilId, v.VertragId, v.Vertragsnummer, v.Titel, v.Wartet)).ToList(),
                akten[k.Id].Select(a => new OutlookAkte(a.VertragId, a.Vertragsnummer, a.Bezeichnung,
                    VertraegeController.StatusText(a.Status), a.Wartet)).ToList(),
                schonDa.Contains(k.Id)))
            .OrderBy(k => k.Firmenname).ToList();
        return Ok(new OutlookZuordnung(name, art, kunden, art switch
        {
            MailZuordnung.Adresse => "Die Adresse gehört zu einem Ansprechpartner dieses Kunden.",
            MailZuordnung.Domaene => "Kein Ansprechpartner mit dieser Adresse — die Domäne passt zu diesem Kunden.",
            MailZuordnung.Mehrdeutig => "Mehrere Kunden kommen in Frage — bitte beim richtigen übernehmen oder unten einen anderen wählen.",
            MailZuordnung.NurEigene => "An dieser Mail sind nur eigene Adressen beteiligt. Gehört sie trotzdem zu einem Kunden, lässt er sich unten wählen.",
            MailZuordnung.Gewaehlt => perAdresse.Any(a => a.KundeId == ids[0])
                ? "Von Hand gewählt."
                : "Von Hand gewählt. Die Adresse steht bei diesem Kunden nicht als Ansprechpartner — solange sie dort fehlt, muss der Kunde bei der nächsten Mail wieder gewählt werden.",
            _ => "Kein Kunde mit dieser Adresse oder Domäne. Bitte den Kunden unten selbst wählen.",
        }, VertragsDokumentarten));
    }

    /// <summary>
    /// Kundensuche für die Wahl von Hand im Add-in (MP 08.12.2026): Firmenname oder Kundennummer,
    /// ohne Archiv. Namen, die mit dem Suchtext beginnen, stehen vorn.
    /// </summary>
    [HttpGet("kunden")]
    public async Task<ActionResult<OutlookKundenSuche>> Kunden([FromQuery] string? suche, CancellationToken ct)
    {
        if (MailZuordnung.Suchbegriff(suche) is not { } s)
            return Ok(new OutlookKundenSuche([], false));
        var treffer = await db.Kunden.AsNoTracking()
            .Where(k => k.ArchiviertAm == null && (k.Firmenname.Contains(s) || k.Kundennummer.Contains(s)))
            .OrderBy(k => k.Firmenname.StartsWith(s) || k.Kundennummer == s ? 0 : 1).ThenBy(k => k.Firmenname).ThenBy(k => k.Id)
            .Take(MailZuordnung.MaxSuchtreffer + 1)
            .Select(k => new OutlookKundenTreffer(k.Id, k.Firmenname, k.Kundennummer,
                k.Adressen.Where(a => a.Typ == AdressTyp.Hauptsitz).Select(a => a.Ort).FirstOrDefault()))
            .ToListAsync(ct);
        return Ok(new OutlookKundenSuche(treffer.Take(MailZuordnung.MaxSuchtreffer).ToList(), treffer.Count > MailZuordnung.MaxSuchtreffer));
    }

    /// <summary>Dokumentarten, die ein unterschriebener Vertrag sein können — in der Reihenfolge der Kundenzentrale.</summary>
    private static readonly List<string> VertragsDokumentarten = Enum.GetValues<Domain.Contracts.BestandteilTyp>()
        .Where(Domain.Contracts.VertragsUnterschrift.Vertragstext)
        .OrderBy(Dokumentarten.Rang).Select(Dokumentarten.Name).ToList();

    /// <summary>
    /// Unterschriebenen Vertrag aus dem Anhang der geöffneten Mail ablegen (MP 27.11.2026): neue
    /// Version am Bestandteil, „Unterzeichnet am“ gesetzt, wartende Vorgangsschritte geprüft.
    /// Der Anhang kommt als Base64 vom Add-in — die Kundenzentrale greift nicht aufs Postfach zu.
    /// </summary>
    [HttpPost("vertrag-ablegen")]
    [RequestSizeLimit(MaxAnfrageBytes)]
    public async Task<ActionResult<OutlookVertragAbgelegt>> VertragAblegen(OutlookVertragAblegen daten,
        [FromServices] VertragsEingangDienst vertragsEingang, [FromServices] FreigabesperrenDienst sperren, CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return BadRequest("Für den angemeldeten Benutzer existiert kein Mitarbeiter-Datensatz.");
        byte[] inhalt;
        try
        {
            inhalt = Convert.FromBase64String(daten.InhaltBase64 ?? "");
        }
        catch (FormatException)
        {
            return BadRequest("Der Anhang kam nicht lesbar an — bitte noch einmal versuchen.");
        }

        var (fehler, ergebnis) = await vertragsEingang.AblegenAsync(
            new VertragsEingangDienst.Eingang(daten.KundeId, daten.BestandteilId, daten.UnterzeichnetAm, daten.Dateiname, inhalt,
                daten.Absender, daten.Betreff, daten.Empfangen,
                daten.VertragId, daten.NeueAkte, Dokumentarten.Wert(daten.Typ), daten.Titel), ich, ct);
        if (ergebnis is null)
            return BadRequest(fehler);
        var noch = (await sperren.FuerKundenAsync([daten.KundeId], ct))[daten.KundeId].Select(s => s.Text).ToList();
        return Ok(new OutlookVertragAbgelegt(ergebnis.VertragId, ergebnis.Vertragsnummer, ergebnis.Version, ergebnis.Dateiname,
            ergebnis.SchritteErledigt, noch, ergebnis.Titel, ergebnis.AkteNeu));
    }

    /// <summary>
    /// Die geöffnete Mail in den Verlauf des Kunden übernehmen (MP 04.12.2026): Text und Anhänge,
    /// je Kunde nur einmal. Alles kommt vom Add-in — die Kundenzentrale greift nicht aufs Postfach zu.
    /// </summary>
    [HttpPost("uebernehmen")]
    [RequestSizeLimit(MaxUebernahmeBytes)]
    public async Task<ActionResult<OutlookMailUebernommen>> Uebernehmen(OutlookMailUebernehmen daten,
        [FromServices] MailUebernahmeDienst uebernahme, CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return BadRequest("Für den angemeldeten Benutzer existiert kein Mitarbeiter-Datensatz.");
        if ((daten.Anhaenge?.Count ?? 0) > MailUebernahme.MaxAnhaenge)
            return BadRequest($"Zu viele Anhänge (höchstens {MailUebernahme.MaxAnhaenge}).");
        var anhaenge = new List<MailUebernahmeDienst.Anhang>();
        foreach (var a in daten.Anhaenge ?? [])
        {
            try
            {
                anhaenge.Add(new MailUebernahmeDienst.Anhang(a.Dateiname, Convert.FromBase64String(a.InhaltBase64 ?? "")));
            }
            catch (FormatException)
            {
                return BadRequest("Ein Anhang kam nicht lesbar an — bitte noch einmal versuchen.");
            }
        }

        var eingang = new MailUebernahmeDienst.Eingang(daten.KundeId, daten.Absender, daten.AbsenderName, daten.An ?? [], daten.Cc ?? [],
            daten.Betreff, daten.MessageId, daten.Empfangen, daten.Text, anhaenge, daten.Ausgelassen ?? [], daten.Html);
        var (fehler, ergebnis) = daten.NeuEinlesen
            ? await uebernahme.NeuEinlesenAsync(eingang, ct)
            : await uebernahme.UebernehmenAsync(eingang, ich, await EigeneDomaenenAsync(ct), ct);
        return ergebnis is null
            ? BadRequest(fehler)
            : Ok(new OutlookMailUebernommen(ergebnis.AktivitaetId, ergebnis.Anhaenge, ergebnis.Richtung.ToString()));
    }

    // Base64 macht aus 18 MB rund 24 MB; dazu Luft für den Mailtext — unter den 30 MB, die IIS ohne eigene Einstellung annimmt
    private const long MaxUebernahmeBytes = MailUebernahme.MaxGesamtBytes / 3 * 4 + 4_000_000;

    // Base64 macht aus 15 MB rund 20 MB; dazu etwas Luft für die übrigen Felder
    private const long MaxAnfrageBytes = Domain.Contracts.UnterschriebeneFassung.MaxBytes / 3 * 4 + 200_000;

    private async Task<Mitarbeiter?> IchAsync(CancellationToken ct) =>
        await angemeldet.IdAsync(ct) is { } id ? await db.Mitarbeiter.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct) : null;

    /// <summary>Domänen der eigenen Firma: aus den Mitarbeiter-Adressen und der Absenderadresse der Kundenzentrale.</summary>
    private async Task<List<string>> EigeneDomaenenAsync(CancellationToken ct)
    {
        var adressen = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv).Select(m => m.Email).ToListAsync(ct);
        adressen.Add(await db.Einstellungen.AsNoTracking().Where(e => e.Schluessel == EinstellungsSchluessel.MailAbsender)
            .Select(e => e.Wert).FirstOrDefaultAsync(ct) ?? "");
        return adressen.Select(MailZuordnung.Normalisieren).OfType<string>().Select(MailZuordnung.DomaeneVon)
            .Where(d => d is not ("ad.lokal" or "localhost")).Distinct().ToList();
    }
}
