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
/// Abos mit Preisen, Verlängerungsart und Bestellnummer (ANFORDERUNGEN.md, „Abo — gebaut
/// 15.12.2026“). Bis zum Stichtag führt Odoo die echten Abos: Sie erscheinen hier nur zum Lesen.
/// Änderbar sind allein Probe-Abos, die aus einem Probe-Angebot entstanden sind. Nichts geht nach
/// Odoo. Abos zeigen Preise — Rechte wie bei den Angeboten; pausieren darf auch die Buchhaltung.
/// </summary>
[ApiController]
[Route("api/abos")]
[Authorize]
public class AbosController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, AboUeberwachung ueberwachung, AboEndeDienst aboEnde) : ControllerBase
{
    private const string NurLesen = "Abos sehen Vertrieb, Admin, Compliance und Buchhaltung.";
    private const string FuehrtOdoo = "Dieses Abo führt bis zur Umstellung Odoo — hier lässt es sich nicht ändern.";

    private Task<bool> DarfLesenAsync(CancellationToken ct) => angemeldet.HatRolleAsync(
        MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin | MitarbeiterRolle.Compliance | MitarbeiterRolle.Buchhaltung, ct);

    private Task<bool> DarfSchreibenAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin, ct);

    private Task<bool> DarfPausierenAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin | MitarbeiterRolle.Buchhaltung, ct);

    private ObjectResult Verboten(string text) => StatusCode(StatusCodes.Status403Forbidden, text);

    /// <summary>Laufende Abos: die hier entstandenen (Probe) und die aus Odoo importierten.</summary>
    [HttpGet]
    public async Task<ActionResult<AboListe>> Liste([FromQuery] int? kundeId, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);

        var abfrage = db.Abos.IgnoreQueryFilters().AsNoTracking().Where(a => a.Status == AboStatus.Laufend);
        if (kundeId is { } nurKunde)
            abfrage = abfrage.Where(a => a.KundeId == nurKunde);
        var roh = await abfrage
            .Select(a => new
            {
                a.Id, a.Nummer, a.Probe, a.KundeId, Kunde = a.Kunde!.Firmenname, a.Kunde.Kundennummer, a.Beginn, a.NaechsteVerlaengerung,
                a.Verlaengerung, a.Bestellnummer, a.FolgeBestellnummer, a.BestellungPausiertBis, a.Preisangabe, a.IntervallMonate, a.Ende,
                Positionen = a.Positionen.Select(p => new { p.Menge, p.Einzelpreis, p.GueltigAb, p.GueltigBis }).ToList(),
            })
            .ToListAsync(ct);

        var heute = DateOnly.FromDateTime(DateTime.Now);
        var liste = roh
            .OrderByDescending(a => a.Probe).ThenBy(a => a.NaechsteVerlaengerung ?? DateOnly.MaxValue).ThenBy(a => a.Kunde)
            .Select(a =>
            {
                var stand = AboRegeln.Stand(a.Verlaengerung, a.FolgeBestellnummer, a.NaechsteVerlaengerung, a.BestellungPausiertBis, heute, a.Ende);
                decimal? jahr = a.Positionen.Any(p => p.Einzelpreis != null) && !EndetVorher(a.Ende, a.NaechsteVerlaengerung)
                    ? AboRegeln.Zeitraumbetrag(a.Positionen.Select(p => (p.Menge, p.Einzelpreis, p.GueltigAb, p.GueltigBis)),
                        a.Preisangabe, a.NaechsteVerlaengerung ?? heute, a.IntervallMonate)
                    : null;
                return new AboListenEintrag(a.Id, a.Nummer, a.Probe, a.KundeId, a.Kunde, a.Kundennummer, a.Beginn, a.NaechsteVerlaengerung,
                    Text(a.Verlaengerung), a.Bestellnummer, Text(stand.Lage),
                    AboRegeln.StandText(stand, a.NaechsteVerlaengerung, a.BestellungPausiertBis, a.Ende), stand.Pausiert, jahr);
            }).ToList();
        return Ok(new AboListe(liste, await DarfSchreibenAsync(ct)));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<AboDetail>> Detail(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);

        var a = await db.Abos.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Kunde).Include(x => x.Verkaeufer).Include(x => x.Positionen)
            .Include(x => x.Protokoll).ThenInclude(p => p.Mitarbeiter)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null)
            return NotFound();

        var heute = DateOnly.FromDateTime(DateTime.Now);
        var stand = AboRegeln.Stand(a.Verlaengerung, a.FolgeBestellnummer, a.NaechsteVerlaengerung, a.BestellungPausiertBis, heute, a.Ende);
        var positionen = a.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).ToList();
        var mitPreisen = positionen.Any(p => p.Einzelpreis != null);
        decimal? laufend = mitPreisen
            ? positionen.Where(p => p.Einzelpreis != null && AboRegeln.Gilt(p.GueltigAb, p.GueltigBis, heute))
                .Sum(p => AngebotRegeln.Betrag(p.Menge, p.Einzelpreis!.Value))
            : null;
        var naechsterZeitraum = a.NaechsteVerlaengerung ?? heute;
        decimal? jahr = mitPreisen && !EndetVorher(a.Ende, a.NaechsteVerlaengerung)
            ? AboRegeln.Zeitraumbetrag(positionen.Select(p => (p.Menge, p.Einzelpreis, p.GueltigAb, p.GueltigBis)),
                a.Preisangabe, naechsterZeitraum, a.IntervallMonate)
            : null;
        var angebote = (await db.Angebote.AsNoTracking().Where(x => x.AboId == id).OrderByDescending(x => x.Id)
                .Select(x => new { x.Id, x.Nummer, x.ProbeNr, x.Art, x.Angebotsdatum, x.BestelltAm }).ToListAsync(ct))
            .Select(x => new AboAngebotVerweis(x.Id, AngebotRegeln.Kennung(x.Nummer, x.ProbeNr), EigeneAngeboteController.Text(x.Art),
                x.Angebotsdatum, x.BestelltAm is not null)).ToList();
        var aufgabeOffen = a.ErneuerungsAufgabeId is { } aufgabeId
            && await db.Aufgaben.AnyAsync(x => x.Id == aufgabeId && x.Status != AufgabenStatus.Erledigt && x.Status != AufgabenStatus.Entfallen, ct);

        return Ok(new AboDetail(
            a.Id, a.Nummer, a.Probe, a.KundeId, a.Kunde!.Firmenname, a.Kunde.Kundennummer, a.Status.ToString(),
            a.IntervallMonate, a.Beginn, a.NaechsteVerlaengerung, a.Ende,
            Text(a.Verlaengerung), a.Kundenreferenz, a.Bestellnummer, a.BestellnummerDauerhaft, a.FolgeBestellnummer,
            AboRegeln.BestellnummerFuer(a.Bestellnummer, a.BestellnummerDauerhaft, a.FolgeBestellnummer, a.NaechsteVerlaengerung, naechsterZeitraum),
            a.BestellungPausiertBis, Text(stand.Lage), AboRegeln.StandText(stand, a.NaechsteVerlaengerung, a.BestellungPausiertBis, a.Ende), stand.Pausiert,
            a.Preisangabe == AngebotPreisangabe.JeJahr ? "jahr" : "monat",
            a.Steuerfall switch { AngebotSteuerfall.EuAusland => "eu", AngebotSteuerfall.Drittland => "drittland", _ => "inland" },
            a.ZahlungszielTage, a.Verkaeufer?.Anzeigename,
            positionen.Select(p => new AboPositionAnsicht(p.Produkt, p.Beschreibung, p.Menge, p.Einzelpreis, p.GueltigAb, p.GueltigBis,
                AboRegeln.Gilt(p.GueltigAb, p.GueltigBis, heute), p.KatalogSchluessel)).ToList(),
            laufend, jahr, angebote,
            a.Protokoll.OrderByDescending(p => p.Zeitpunkt).ThenByDescending(p => p.Id)
                .Select(p => new AboProtokollAnsicht(p.Zeitpunkt, p.Mitarbeiter?.Anzeigename, p.Text)).ToList(),
            aufgabeOffen ? a.ErneuerungsAufgabeId : null,
            a.Probe && await DarfSchreibenAsync(ct),
            a.Probe && !stand.Pausiert && stand.Lage is AboLage.ErneuerungFaellig or AboLage.RechnungZurueckgehalten
                && await DarfPausierenAsync(ct),
            a.Status == AboStatus.Laufend && a.Ende is null && await DarfSchreibenAsync(ct),
            a.GekuendigtAm, a.KuendigungGrund, a.EndeVorgangId,
            a.EndeVorgangId is { } vorgangId ? await db.Vorgaenge.Where(v => v.Id == vorgangId).Select(v => v.Titel).FirstOrDefaultAsync(ct) : null,
            a.AbgerechnetBis));
    }

    /// <summary>Verlängerungsart und Bestellnummern eines Probe-Abos ändern; jede Änderung steht im Protokoll.</summary>
    [HttpPut("{id:int}/angaben")]
    public async Task<IActionResult> Angaben(int id, AboAngabenSpeichern daten, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Abos ändern dürfen Vertrieb und Admin.");
        if (Verlaengerung(daten.Verlaengerung) is not { } verlaengerung)
            return BadRequest("Die Verlängerung ist „automatisch“ oder „nur mit Bestellung“.");
        var abo = await db.Abos.IgnoreQueryFilters().Include(a => a.ErneuerungsAufgabe).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (abo is null)
            return NotFound();
        if (!abo.Probe)
            return BadRequest(FuehrtOdoo);

        var referenz = Kurz(daten.Kundenreferenz);
        var bestellnummer = Kurz(daten.Bestellnummer);
        // Ein Abo mit Ablaufdatum wird je Zeitraum neu bestellt — eine dauerhafte Nummer widerspräche dem
        var dauerhaft = verlaengerung == AboVerlaengerung.Automatisch && bestellnummer is not null && daten.BestellnummerDauerhaft;
        var folge = dauerhaft ? null : Kurz(daten.FolgeBestellnummer);

        var aenderungen = new List<string>();
        if (abo.Verlaengerung != verlaengerung)
            aenderungen.Add($"Verlängerung: {Anzeige(abo.Verlaengerung)} → {Anzeige(verlaengerung)}");
        if (abo.Kundenreferenz != referenz)
            aenderungen.Add($"Kundenreferenz: {abo.Kundenreferenz ?? "—"} → {referenz ?? "—"}");
        if (abo.Bestellnummer != bestellnummer)
            aenderungen.Add($"Bestellnummer: {abo.Bestellnummer ?? "—"} → {bestellnummer ?? "—"}");
        if (abo.BestellnummerDauerhaft != dauerhaft)
            aenderungen.Add(dauerhaft ? "Bestellnummer gilt dauerhaft" : "Bestellnummer gilt nur für den laufenden Zeitraum");
        if (abo.FolgeBestellnummer != folge)
            aenderungen.Add($"Bestellnummer für den nächsten Zeitraum: {abo.FolgeBestellnummer ?? "—"} → {folge ?? "—"}");
        if (aenderungen.Count == 0)
            return NoContent();

        var ich = await angemeldet.IdAsync(ct);
        var neuBestellt = abo.FolgeBestellnummer is null && folge is not null;
        abo.Verlaengerung = verlaengerung;
        abo.Kundenreferenz = referenz;
        abo.Bestellnummer = bestellnummer;
        abo.BestellnummerDauerhaft = dauerhaft;
        abo.FolgeBestellnummer = folge;
        if (neuBestellt || verlaengerung == AboVerlaengerung.Automatisch)
            AboUeberwachung.BestellungEingegangen(abo, ich);
        abo.Protokoll.Add(new AboProtokoll { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Text = string.Join("\n", aenderungen) });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// „Bestellung ist auf dem Weg“ (MP 15.12.2026): 30 Tage Ruhe — die Aufgabe rückt auf das Ende
    /// der Pause, bis dahin kommt keine Nachricht. Vertrieb, Buchhaltung oder Admin.
    /// </summary>
    [HttpPost("{id:int}/pausieren")]
    public async Task<IActionResult> Pausieren(int id, CancellationToken ct)
    {
        if (!await DarfPausierenAsync(ct))
            return Verboten("Pausieren dürfen Vertrieb, Buchhaltung und Admin.");
        var abo = await db.Abos.IgnoreQueryFilters().Include(a => a.ErneuerungsAufgabe).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (abo is null)
            return NotFound();
        if (!abo.Probe)
            return BadRequest(FuehrtOdoo);
        var heute = DateOnly.FromDateTime(DateTime.Now);
        var stand = AboRegeln.Stand(abo.Verlaengerung, abo.FolgeBestellnummer, abo.NaechsteVerlaengerung, abo.BestellungPausiertBis, heute, abo.Ende);
        if (stand.Pausiert || stand.Lage is not (AboLage.ErneuerungFaellig or AboLage.RechnungZurueckgehalten))
            return BadRequest("Hier gibt es gerade nichts zu pausieren.");

        var ich = await angemeldet.IdAsync(ct);
        var bis = heute.AddDays(AboRegeln.PauseTage);
        abo.BestellungPausiertBis = bis;
        // Nach der Pause meldet sich der Ablauf erneut, falls die Bestellung dann noch fehlt
        abo.AblaufGemeldetFuer = null;
        if (abo.ErneuerungsAufgabe is { Status: not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen) } aufgabe)
        {
            aufgabe.Ereignisse.Add(new AufgabenEreignis
            {
                Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Art = AufgabenEreignisArt.TerminVerschoben,
                Text = $"Fällig: {aufgabe.Faellig:dd.MM.yyyy} → {bis:dd.MM.yyyy} — Bestellung ist auf dem Weg, am Abo {abo.Nummer} für {AboRegeln.PauseTage} Tage pausiert",
            });
            aufgabe.Faellig = bis;
            if (aufgabe.ZustaendigId != ich)
                aufgabe.NeuesFuerZustaendigSeit = DateTime.UtcNow;
        }
        abo.Protokoll.Add(new AboProtokoll
        {
            Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
            Text = $"Pausiert bis {bis:dd.MM.yyyy} — Bestellung ist auf dem Weg",
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Kündigung eintragen — oder ein abgelaufenes Abo beenden, das nicht erneuert wird. Das Abo
    /// endet am genannten Tag; sofort entsteht der Vorgang, mit dem der Kunde in der Shared Cloud
    /// deaktiviert wird (MP 15.12.2026). Seine Schritte starten am Tag nach dem Ende.
    /// </summary>
    [HttpPost("{id:int}/kuendigung")]
    public async Task<IActionResult> Kuendigen(int id, AboKuendigen daten, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Abos ändern dürfen Vertrieb und Admin.");
        var abo = await db.Abos.IgnoreQueryFilters().Include(a => a.ErneuerungsAufgabe).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (abo is null)
            return NotFound();
        if (!abo.Probe)
            return BadRequest(FuehrtOdoo);
        if (abo.Status != AboStatus.Laufend)
            return BadRequest("Das Abo läuft nicht mehr.");
        if (abo.Ende is not null)
            return BadRequest($"Das Abo endet schon am {abo.Ende:dd.MM.yyyy}.");
        var heute = DateOnly.FromDateTime(DateTime.Now);
        if (abo.Beginn is { } beginn && daten.Ende < beginn)
            return BadRequest("Das Ende liegt vor dem Beginn des Abos.");
        if (daten.Ende > heute.AddYears(5))
            return BadRequest("Das Ende liegt zu weit weg — bitte prüfen.");
        var grund = string.IsNullOrWhiteSpace(daten.Grund) ? null : daten.Grund.Trim();
        if (grund is { Length: > 300 })
            return BadRequest("Der Grund darf höchstens 300 Zeichen lang sein.");

        var ich = await angemeldet.IdAsync(ct);
        abo.Ende = daten.Ende;
        abo.GekuendigtAm = heute;
        abo.KuendigungGrund = grund;
        abo.BestellungPausiertBis = null;
        // Ein Erneuerungsangebot braucht es nicht mehr
        if (abo.ErneuerungsAufgabe is { Status: not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen) } aufgabe)
        {
            aufgabe.Status = AufgabenStatus.Entfallen;
            aufgabe.EntfallenGrund = "entfernt";
            aufgabe.Ereignisse.Add(new AufgabenEreignis
            {
                Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Art = AufgabenEreignisArt.Notiz,
                Text = $"Entfällt: Das Abo {abo.Nummer} endet am {daten.Ende:dd.MM.yyyy}.",
            });
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var fehler = await aboEnde.VorgangAnlegenAsync(abo, daten.Ende, grund, ich, ct);
        if (fehler is not null)
            return BadRequest(fehler);
        abo.Protokoll.Add(new AboProtokoll
        {
            Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
            Text = $"Endet am {daten.Ende:dd.MM.yyyy}{(grund is null ? "" : $" — {grund}")}\nVorgang zur Deaktivierung in der Shared Cloud angelegt",
        });
        if (daten.Ende < heute)
            abo.Status = AboStatus.Beendet;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    /// <summary>Kündigung zurücknehmen: Das Abo läuft weiter, die offenen Schritte des Vorgangs entfallen.</summary>
    [HttpDelete("{id:int}/kuendigung")]
    public async Task<IActionResult> KuendigungZuruecknehmen(int id, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Abos ändern dürfen Vertrieb und Admin.");
        var abo = await db.Abos.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.Id == id, ct);
        if (abo is null)
            return NotFound();
        if (!abo.Probe)
            return BadRequest(FuehrtOdoo);
        if (abo.Ende is null)
            return BadRequest("Dieses Abo ist nicht gekündigt.");

        var ich = await angemeldet.IdAsync(ct);
        var war = abo.Ende.Value;
        await aboEnde.ZuruecknehmenAsync(abo, ich, ct);
        abo.Ende = null;
        abo.GekuendigtAm = null;
        abo.KuendigungGrund = null;
        abo.Status = AboStatus.Laufend;
        abo.Protokoll.Add(new AboProtokoll
        {
            Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
            Text = $"Kündigung zum {war:dd.MM.yyyy} zurückgenommen — das Abo läuft weiter, die offenen Schritte des Vorgangs entfallen",
        });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Die Prüfung, die im Produktivsystem stündlich läuft, auf Knopfdruck — im Testsystem läuft
    /// nichts von selbst.
    /// </summary>
    [HttpPost("pruefen")]
    public async Task<ActionResult<AboPruefErgebnis>> Pruefen(CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Die Prüfung starten dürfen Vertrieb und Admin.");
        return Ok(await ueberwachung.PruefenAsync(ct));
    }

    /// <summary>Löscht ein Probe-Abo; seine Angebote gelten danach wieder als nicht bestellt.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Loeschen(int id, CancellationToken ct)
    {
        if (!await DarfSchreibenAsync(ct))
            return Verboten("Abos ändern dürfen Vertrieb und Admin.");
        var abo = await db.Abos.IgnoreQueryFilters().Include(a => a.ErneuerungsAufgabe).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (abo is null)
            return NotFound();
        if (!abo.Probe)
            return BadRequest("Löschen lässt sich nur ein Probe-Abo.");

        foreach (var angebot in await db.Angebote.Where(a => a.AboId == id).ToListAsync(ct))
        {
            // Das Angebot, aus dem das Abo entstand, bleibt als neues Angebot stehen; Erweiterungen und Erneuerungen verlieren ihr Abo
            angebot.BestelltAm = null;
            angebot.EinmaligBerechnet = false;
            angebot.AboId = null;
            if (angebot.Art != AngebotArt.Neu)
                angebot.Art = AngebotArt.Neu;
        }
        if (abo.ErneuerungsAufgabe is { Status: not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen) } aufgabe)
        {
            aufgabe.Status = AufgabenStatus.Entfallen;
            aufgabe.EntfallenGrund = "entfernt";
        }
        // Ein Vorgang zum Ende bleibt nicht als Auftrag stehen: Seine offenen Schritte entfallen
        await aboEnde.ZuruecknehmenAsync(abo, await angemeldet.IdAsync(ct), ct);
        // Probe-Rechnungen des Abos gehen mit; ein Lauf, der dadurch leer wird, auch
        var rechnungen = await db.Rechnungen.Where(r => r.AboId == id).ToListAsync(ct);
        if (rechnungen.Any(r => !Domain.Subscriptions.Belegregeln.IstProbe(r.Nummer)))
            return BadRequest("Zu diesem Abo gibt es Rechnungen mit echter Nummer — es lässt sich nicht löschen.");
        // Gutschriften und Stornos des Abos gehören keinem Lauf — sie gehen einfach mit
        var laufIds = rechnungen.Where(r => r.RechnungslaufId != null).Select(r => r.RechnungslaufId!.Value).Distinct().ToList();
        db.Rechnungen.RemoveRange(rechnungen);
        foreach (var lauf in await db.Rechnungslaeufe.Where(l => laufIds.Contains(l.Id) && l.Rechnungen.All(r => r.AboId == id)).ToListAsync(ct))
            db.Rechnungslaeufe.Remove(lauf);
        db.Abos.Remove(abo);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Endet das Abo, bevor der nächste Zeitraum beginnt? Dann gibt es keine nächste Rechnung.</summary>
    private static bool EndetVorher(DateOnly? ende, DateOnly? naechsteVerlaengerung) =>
        ende is { } letzter && (naechsteVerlaengerung is not { } termin || letzter < termin);

    internal static string Text(AboVerlaengerung v) => v == AboVerlaengerung.NurMitBestellung ? "bestellung" : "automatisch";

    internal static AboVerlaengerung? Verlaengerung(string? text) => text switch
    {
        "automatisch" => AboVerlaengerung.Automatisch,
        "bestellung" => AboVerlaengerung.NurMitBestellung,
        _ => null,
    };

    private static string Anzeige(AboVerlaengerung v) => v == AboVerlaengerung.NurMitBestellung ? "nur mit Bestellung" : "automatisch";

    private static string Text(AboLage lage) => lage switch
    {
        AboLage.Automatisch => "automatisch",
        AboLage.NochNichtFaellig => "offen",
        AboLage.ErneuerungFaellig => "erneuerung",
        AboLage.BestellungLiegtVor => "bestellt",
        AboLage.Gekuendigt => "gekuendigt",
        _ => "zurueckgehalten",
    };

    internal static string? Kurz(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim() is { Length: > AboRegeln.MaxReferenz } lang ? lang[..AboRegeln.MaxReferenz] : text.Trim();
}
