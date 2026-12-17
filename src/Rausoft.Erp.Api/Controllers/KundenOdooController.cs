using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// „Kunde in Odoo anlegen“ am Interessenten (MP 17.12.2026: Anfragen werden zuerst in der
/// Kundenzentrale erfasst — wird aus dem Interessenten ein Kunde, legt ein Knopf ihn in Odoo an).
/// Zwei Schritte wie bei der Website-Anfrage: Vorschau (liest aus Odoo, schreibt nichts), dann das
/// Anlegen mit der Wahl des Mitarbeiters. In Odoo entstehen Firma, Ansprechpartner und
/// Hauptansprechpartner (<see cref="AnfrageOdooAnleger"/>, Betriebsart „nur Kunde“) — keine
/// Verkaufschance, keine Aktivität: Die führt die Kundenzentrale selbst.
/// <para>
/// Geschrieben wird ausschließlich über <see cref="OdooSchreibZugang.SchreibClientAsync"/> an das
/// eingestellte Ziel. Nur beim Schreiben in die Produktiv-Datenbank wird der Interessent mit dem
/// Odoo-Kontakt verbunden (<see cref="Kunde.OdooId"/>); eine Nummer aus der Odoo-Testdatenbank
/// kommt nie an den Kunden. Fehlertexte sind feste Kategorien — Odoos Antwort steht weder in der
/// Oberfläche noch im Log.
/// </para>
/// </summary>
[ApiController]
[Route("api/kunden/{id:int}/odoo")]
public class KundenOdooController(
    ErpDbContext db, AngemeldeterMitarbeiter angemeldet, OdooSchreibZugang zugang, ILogger<KundenOdooController> log) : ControllerBase
{
    private static readonly TimeSpan AnmeldeWartezeit = TimeSpan.FromSeconds(20);

    private Task<bool> DarfAsync(CancellationToken ct) => angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin, ct);

    private ObjectResult Verboten() => StatusCode(StatusCodes.Status403Forbidden, "Kunden in Odoo anlegen dürfen Vertrieb und Admin.");

    /// <summary>Was in Odoo angelegt oder wiederverwendet würde — nur lesen.</summary>
    [HttpPost("vorschau")]
    public async Task<ActionResult<InteressentOdooVorschau>> Vorschau(int id, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var (kunde, partner, grund) = await InteressentAsync(id, verfolgen: false, ct);
        if (kunde is null || partner is null)
            return grund is null ? NotFound() : BadRequest(grund);
        var (verbindung, sperre) = await VerbindungAsync(ct);
        if (verbindung is null)
            return Conflict(sperre);

        var anfrage = AlsAnfrage(kunde, partner);
        var anleger = new AnfrageOdooAnleger(verbindung.Odoo, verbindung.Url);
        OdooAnlageLage lage;
        try
        {
            await verbindung.Odoo.AnmeldenAsync().WaitAsync(AnmeldeWartezeit, ct);
            lage = await anleger.LageAsync(anfrage, Stand(kunde, partner, verbindung));
        }
        catch (Exception ex) when (IstOdooFehler(ex))
        {
            return StatusCode(StatusCodes.Status502BadGateway, FehlerMelden(id, ex));
        }

        return new InteressentOdooVorschau(
            verbindung.Ziel.ToString(), verbindung.Kennung, verbindung.Ziel != OdooSchreibZiel.Produktiv, kunde.Firmenname,
            lage.Firmen.Select(f => new InteressentOdooFirma(f.Firma.Id, f.Firma.Name, f.Punkte, string.Join(", ", f.Gruende),
                f.Firma.HauptansprechpartnerName, anleger.KontaktLink(f.Firma.Id))).ToList(),
            lage.FirmaVorschlag,
            lage.Kontakt?.Name ?? lage.Person.NameFeld, lage.Email, lage.Kontakt is not null, lage.Kontakt?.FirmaName,
            lage.Person.AnredeVorschlag == Anrede.Keine ? null : lage.Person.AnredeVorschlag.ToString(),
            lage.Kontakt is not { HatAnrede: true } && lage.AnredeIds.Count > 0,
            OdooFirmenRegeln.FirmenDomaene(lage.Email), lage.Hinweise);
    }

    /// <summary>
    /// Legt den Interessenten in Odoo an. Läuft bewusst ohne Abbruch-Token: Schließt der Mitarbeiter
    /// das Fenster, werden die Schritte trotzdem zu Ende geführt und gespeichert.
    /// </summary>
    [HttpPost("anlegen")]
    public async Task<ActionResult<InteressentOdooErgebnis>> Anlegen(int id, InteressentOdooAnlegen daten)
    {
        if (!await DarfAsync(CancellationToken.None))
            return Verboten();
        Anrede? anrede;
        switch (daten.Anrede?.Trim().ToLowerInvariant())
        {
            case null or "": anrede = null; break;
            case "herr": anrede = Anrede.Herr; break;
            case "frau": anrede = Anrede.Frau; break;
            case "keine": anrede = Anrede.Keine; break;
            default: return BadRequest("Die Anrede muss „Herr“, „Frau“ oder „Keine“ sein.");
        }
        var (kunde, partner, grund) = await InteressentAsync(id, verfolgen: true, CancellationToken.None);
        if (kunde is null || partner is null)
            return grund is null ? NotFound() : BadRequest(grund);
        var (verbindung, sperre) = await VerbindungAsync(CancellationToken.None);
        if (verbindung is null)
            return Conflict(sperre);
        var produktiv = verbindung.Ziel == OdooSchreibZiel.Produktiv;
        // Eine vorhandene Firma in Odoo, die schon zu einem anderen Kunden gehört, wäre danach doppelt verbunden
        if (produktiv && daten.FirmaId is { } gewaehlt
            && await db.Kunden.Where(k => k.OdooId == gewaehlt && k.Id != id).Select(k => new { k.Firmenname, k.Kundennummer }).FirstOrDefaultAsync() is { } anderer)
            return Conflict($"Diese Firma in Odoo gehört schon zu „{anderer.Firmenname}“ (Nr. {anderer.Kundennummer}) — der Interessent ist vermutlich eine Dublette.");

        var wahl = new OdooAnlageWahl(daten.FirmaId, anrede, daten.HauptansprechpartnerUmstellen, null, null, [], null, null, null, null, daten.FirmaAnreichern);
        var anfrage = AlsAnfrage(kunde, partner);
        var stand = Stand(kunde, partner, verbindung);
        var anleger = new AnfrageOdooAnleger(verbindung.Odoo, verbindung.Url);
        var ich = await angemeldet.IdAsync();
        List<string> schritte = [];
        string? fehler = null;

        // Nach jedem Schritt festhalten, was in Odoo steht — ein abgebrochener Lauf setzt dort fort
        async Task SpeichernAsync()
        {
            if (!produktiv)
                return;
            kunde.OdooId = stand.FirmaId;
            if (stand.KontaktId is { } kontaktId && partner.OdooId is null
                && !await db.Ansprechpartner.AnyAsync(a => a.OdooId == kontaktId))
                partner.OdooId = kontaktId;
            await db.SaveChangesAsync();
        }

        try
        {
            await verbindung.Odoo.AnmeldenAsync().WaitAsync(AnmeldeWartezeit);
            var lage = await anleger.LageAsync(anfrage, stand);
            if (AnfrageOdooAnleger.WahlFehler(anfrage, lage, wahl, stand, nurKunde: true) is { } wahlFehler)
                return BadRequest(wahlFehler);
            schritte = await anleger.AusfuehrenAsync(anfrage, lage, wahl, stand, new Dictionary<string, string>(),
                OdooSchreibZugang.Heute(), DateTime.UtcNow, SpeichernAsync, nurKunde: true);
        }
        catch (Exception ex) when (IstOdooFehler(ex))
        {
            fehler = FehlerMelden(id, ex);
        }

        if (stand.FirmaId is { } firmaId)
        {
            db.Aktivitaeten.Add(new Aktivitaet
            {
                KundeId = kunde.Id,
                Typ = AktivitaetsTyp.System,
                Zeitpunkt = DateTime.UtcNow,
                MitarbeiterId = ich,
                Richtung = AktivitaetsRichtung.Intern,
                Betreff = produktiv
                    ? $"In Odoo als Kunde angelegt (Kontakt {firmaId})"
                    : $"In der Odoo-Testdatenbank angelegt (Kontakt {firmaId}) — nicht verbunden",
                Inhalt = string.Join("\n", schritte.DefaultIfEmpty(fehler ?? "")),
            });
            await db.SaveChangesAsync();
        }
        return new InteressentOdooErgebnis(produktiv && kunde.OdooId is not null, !produktiv, schritte, fehler,
            stand.FirmaId is { } nr ? anleger.KontaktLink(nr) : null);
    }

    /// <summary>Der Interessent mit dem Ansprechpartner, der in Odoo sein Kontakt wird — oder der Grund, warum es nicht geht.</summary>
    private async Task<(Kunde? Kunde, Ansprechpartner? Partner, string? Grund)> InteressentAsync(int id, bool verfolgen, CancellationToken ct)
    {
        var abfrage = db.Kunden.Include(k => k.Ansprechpartner).Where(k => k.Id == id);
        var kunde = await (verfolgen ? abfrage : abfrage.AsNoTracking()).FirstOrDefaultAsync(ct);
        if (kunde is null)
            return (null, null, null);
        if (kunde.Status != KundenStatus.Interessent)
            return (null, null, "In Odoo anlegen lässt sich nur ein Interessent — dieser Kunde kommt schon aus Odoo.");
        // Der Hauptansprechpartner zuerst; ohne E-Mail-Adresse lässt sich in Odoo nicht nach Dubletten suchen
        var partner = kunde.Ansprechpartner.Where(a => a.Aktiv && OdooAnlageRegeln.EmailFuerOdoo(a.Email) is not null)
            .OrderByDescending(a => a.Rollen.HasFlag(AnsprechpartnerRolle.Hauptansprechpartner)).ThenBy(a => a.Id).FirstOrDefault();
        return partner is null
            ? (null, null, "Der Interessent braucht einen Ansprechpartner mit E-Mail-Adresse — bitte in der Akte ergänzen.")
            : (kunde, partner, null);
    }

    /// <summary>Die vorhandene Odoo-Anlage arbeitet mit einer Anfrage — hier eine aus den Angaben des Interessenten, nie gespeichert.</summary>
    private static Anfrage AlsAnfrage(Kunde kunde, Ansprechpartner partner) => new()
    {
        Formular = "Interessent",
        Firma = kunde.Firmenname,
        Vorname = partner.Vorname,
        Nachname = partner.Nachname,
        Email = partner.Email,
        Telefon = partner.TelefonFestnetz ?? partner.TelefonMobil,
        EingegangenAm = DateTime.UtcNow,
        ErfasstAm = DateTime.UtcNow,
    };

    /// <summary>Was in dieser Odoo-Datenbank schon steht — nur die Produktiv-Nummern hängen am Kunden.</summary>
    private static AnfrageOdooAnlage Stand(Kunde kunde, Ansprechpartner partner, OdooSchreibZugang.SchreibVerbindung verbindung)
    {
        var produktiv = verbindung.Ziel == OdooSchreibZiel.Produktiv;
        return new AnfrageOdooAnlage
        {
            Datenbank = verbindung.Kennung, Ziel = verbindung.Ziel, BegonnenAm = DateTime.UtcNow,
            FirmaId = produktiv ? kunde.OdooId : null,
            KontaktId = produktiv ? partner.OdooId : null,
        };
    }

    private async Task<(OdooSchreibZugang.SchreibVerbindung? Verbindung, string? Sperre)> VerbindungAsync(CancellationToken ct)
    {
        if (zugang.SchreibSperre(await zugang.StandAsync(ct)) is { } aus)
            return (null, aus);
        try
        {
            return (await zugang.SchreibClientAsync(ct), null);
        }
        catch (InvalidOperationException ex)
        {
            return (null, ex.Message); // eigene Klartext-Meldung (Zugangsdaten unvollständig, abgelaufen …)
        }
    }

    private static bool IstOdooFehler(Exception ex) =>
        ex is OdooSchrittFehler or OdooFehlerException or HttpRequestException or TimeoutException
            or TaskCanceledException or System.Text.Json.JsonException
        || (ex is InvalidOperationException && ex.Message.StartsWith("Odoo-Anmeldung fehlgeschlagen"));

    /// <summary>Fester Text für die Oberfläche; ins Log gehen nur Schritt und Art des Fehlers, nie Odoos Antwort.</summary>
    private string FehlerMelden(int kundeId, Exception ex)
    {
        var schritt = (ex as OdooSchrittFehler)?.Schritt;
        log.LogWarning("Interessent {KundeId} in Odoo anlegen: {Schritt} fehlgeschlagen ({Art})",
            kundeId, schritt ?? "Anmeldung", OdooFehlerText.Art(ex));
        return schritt is null ? OdooFehlerText.Fuer(ex) : $"{schritt}: {OdooFehlerText.Fuer(ex)}";
    }
}
