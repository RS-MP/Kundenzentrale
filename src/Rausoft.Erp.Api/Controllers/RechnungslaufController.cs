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
/// Rechnungslauf im Schatten und seine Belege (ANFORDERUNGEN.md): Probe-Rechnungen, Festschreiben,
/// Gutschrift und Storno. Belege zeigen Preise — lesen dürfen Vertrieb, Admin, Compliance und
/// Buchhaltung; einen Lauf durchführen, zurücknehmen oder festschreiben, gutschreiben und
/// stornieren Buchhaltung und Admin. Nichts wird versendet, nichts geht nach Odoo.
/// </summary>
[ApiController]
[Route("api/rechnungslauf")]
[Authorize]
public class RechnungslaufController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet, RechnungslaufDienst dienst) : ControllerBase
{
    private const string NurLesen = "Rechnungen sehen Vertrieb, Admin, Compliance und Buchhaltung.";
    private const string NurLaufen = "Einen Rechnungslauf durchführen, zurücknehmen oder festschreiben dürfen Buchhaltung und Admin.";
    private const string NurBelege = "Gutschrift und Storno erstellen Buchhaltung und Admin.";

    private Task<bool> DarfLesenAsync(CancellationToken ct) => angemeldet.HatRolleAsync(
        MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin | MitarbeiterRolle.Compliance | MitarbeiterRolle.Buchhaltung, ct);

    private Task<bool> DarfLaufenAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Buchhaltung | MitarbeiterRolle.Admin, ct);

    private ObjectResult Verboten(string text) => StatusCode(StatusCodes.Status403Forbidden, text);

    [HttpGet("/api/rechnungslauf-zugang")]
    public async Task<ActionResult<RechnungZugang>> Zugang(CancellationToken ct) =>
        Ok(new RechnungZugang(await DarfLesenAsync(ct), await DarfLaufenAsync(ct)));

    /// <summary>Was der Lauf zu diesem Stichtag berechnen würde — ohne etwas zu speichern.</summary>
    [HttpGet("vorschau")]
    public async Task<ActionResult<RechnungslaufVorschau>> Vorschau([FromQuery] DateOnly stichtag, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        if (StichtagPruefen(stichtag) is { } fehler)
            return BadRequest(fehler);
        return Ok(await dienst.VorschauAsync(stichtag, ct));
    }

    [HttpPost]
    public async Task<ActionResult<int>> Starten(RechnungslaufStarten daten, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurLaufen);
        if (StichtagPruefen(daten.Stichtag) is { } fehler)
            return BadRequest(fehler);
        var (laufId, grund) = await dienst.ErzeugenAsync(daten.Stichtag, await angemeldet.IdAsync(ct), ct);
        return laufId is { } id ? Ok(id) : BadRequest(grund);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Zuruecknehmen(int id, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurLaufen);
        return await dienst.ZuruecknehmenAsync(id, await angemeldet.IdAsync(ct), ct) is { } fehler ? BadRequest(fehler) : NoContent();
    }

    /// <summary>Schreibt die Rechnungen des Laufs fest — danach korrigieren nur noch Gutschrift und Storno.</summary>
    [HttpPost("{id:int}/festschreiben")]
    public async Task<IActionResult> Festschreiben(int id, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurLaufen);
        return await dienst.FestschreibenAsync(id, await angemeldet.IdAsync(ct), ct) is { } fehler ? BadRequest(fehler) : NoContent();
    }

    /// <summary>Die bisherigen Läufe mit ihren Rechnungen, jüngster zuerst.</summary>
    [HttpGet]
    public async Task<ActionResult<List<RechnungslaufEintrag>>> Liste(CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        var laeufe = await db.Rechnungslaeufe.AsNoTracking().OrderByDescending(l => l.Id).Take(50)
            .Select(l => new
            {
                l.Id, l.Stichtag, l.ErstelltAm, ErstelltVon = l.ErstelltVon != null ? l.ErstelltVon.Anzeigename : null,
                Rechnungen = l.Rechnungen.OrderBy(r => r.Id).Select(r => new
                {
                    r.Id, r.Nummer, r.ProbeNr, r.Art, r.KundeId, Kunde = r.Kunde!.Firmenname, r.AboId, r.AboNummer, r.Rechnungsdatum,
                    r.LeistungVon, r.LeistungBis, r.Bestellnummer, r.Netto, r.Brutto, r.FestgeschriebenAm,
                }).ToList(),
            }).ToListAsync(ct);
        // Zurücknehmbar: nicht festgeschrieben, und zu keinem Abo des Laufs gibt es eine Rechnung aus einem jüngeren Lauf
        var juengster = (await db.Rechnungen.AsNoTracking().Where(r => r.AboId != null && r.RechnungslaufId != null)
                .GroupBy(r => r.AboId!.Value).Select(g => new { AboId = g.Key, Lauf = g.Max(r => r.RechnungslaufId!.Value) }).ToListAsync(ct))
            .ToDictionary(x => x.AboId, x => x.Lauf);
        var ids = laeufe.SelectMany(l => l.Rechnungen).Select(r => r.Id).ToList();
        var storniert = await StornierteAsync(ids, ct);
        return Ok(laeufe.Select(l => new RechnungslaufEintrag(l.Id, l.Stichtag, l.ErstelltAm, l.ErstelltVon, l.Rechnungen.Sum(r => r.Netto),
            l.Rechnungen.All(r => string.IsNullOrWhiteSpace(r.Nummer) && r.FestgeschriebenAm == null
                                  && (r.AboId is not { } abo || juengster.GetValueOrDefault(abo) <= l.Id)),
            l.Rechnungen.Select(r => new RechnungKurz(r.Id, RechnungslaufDienst.Kennung(r.Nummer, r.ProbeNr, r.Art), r.KundeId, r.Kunde, r.AboId, r.AboNummer,
                r.Rechnungsdatum, r.LeistungVon, r.LeistungBis, r.Bestellnummer, r.Netto, r.Brutto,
                RechnungslaufDienst.ArtText(r.Art), r.FestgeschriebenAm != null, storniert.Contains(r.Id))).ToList(),
            l.Rechnungen.All(r => r.FestgeschriebenAm != null))).ToList());
    }

    [HttpGet("/api/rechnungen/{id:int}")]
    public async Task<ActionResult<RechnungAnsicht>> Rechnung(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        var r = await MitAnschriftAsync(id, ct);
        if (r is null)
            return NotFound();
        var belege = await KurzAsync(db.Rechnungen.Where(x => x.BezugRechnungId == id), ct);
        var storniert = belege.Any(b => b.Art == "storno");
        // Rechnung ohne Abo: das Einmalangebot dahinter
        var angebotId = r.AboId is null ? r.Positionen.Select(p => p.AngebotId).FirstOrDefault(x => x != null) : null;
        var angebot = angebotId is { } aid
            ? await db.Angebote.AsNoTracking().Where(a => a.Id == aid).Select(a => new { a.Nummer, a.ProbeNr }).FirstOrDefaultAsync(ct)
            : null;
        return Ok(RechnungslaufDienst.Ansicht(r, r.Kunde!.Firmenname, r.Kunde.Kundennummer, r.Rechnungslauf?.Stichtag) with
        {
            BezugKennung = r.BezugRechnung is { } b ? RechnungslaufDienst.Kennung(b.Nummer, b.ProbeNr, b.Art) : null,
            AngebotId = angebot is null ? null : angebotId,
            AngebotKennung = angebot is null ? null : AngebotRegeln.Kennung(angebot.Nummer, angebot.ProbeNr),
            Belege = belege,
            Storniert = storniert,
            Rest = r.Art == RechnungArt.Rechnung ? Belegregeln.Rest(r.Netto, belege.Select(x => x.Netto)) : 0,
            NeuBerechnenMoeglich = r.Art == RechnungArt.Rechnung && await dienst.NeuBerechnenMoeglichAsync(r, ct),
            ERechnungFehlt = ERechnung.Pruefen(EDaten(r)),
            LeitwegId = r.Kunde.LeitwegId,
            XRechnungFehlt = r.Kunde.LeitwegId is null ? null : ERechnung.Pruefen(EDaten(r), xrechnung: true),
        });
    }

    /// <summary>Storniert eine festgeschriebene Rechnung ganz — ein eigener Beleg mit Bezug.</summary>
    [HttpPost("/api/rechnungen/{id:int}/storno")]
    public async Task<ActionResult<int>> Stornieren(int id, RechnungStornieren daten, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurBelege);
        var (beleg, fehler) = await dienst.StornierenAsync(id, daten.Grund, daten.NeuBerechnen, await angemeldet.IdAsync(ct), ct);
        return beleg is { } neu ? Ok(neu) : BadRequest(fehler);
    }

    /// <summary>Schreibt Zeilen einer festgeschriebenen Rechnung ganz oder zum Teil gut — ein eigener Beleg mit Bezug.</summary>
    [HttpPost("/api/rechnungen/{id:int}/gutschrift")]
    public async Task<ActionResult<int>> Gutschreiben(int id, RechnungGutschreiben daten, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurBelege);
        var (beleg, fehler) = await dienst.GutschreibenAsync(id, daten.Grund, daten.Zeilen, await angemeldet.IdAsync(ct), ct);
        return beleg is { } neu ? Ok(neu) : BadRequest(fehler);
    }

    /// <summary>Sprache des Belegs — änderbar, bis er festgeschrieben ist.</summary>
    [HttpPut("/api/rechnungen/{id:int}/sprache")]
    public async Task<IActionResult> Sprache(int id, RechnungSpracheDaten daten, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurLaufen);
        if (daten.Sprache is not (AngebotRegeln.Deutsch or AngebotRegeln.Englisch))
            return BadRequest("Die Sprache ist „de“ oder „en“.");
        var r = await db.Rechnungen.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
            return NotFound();
        if (r.FestgeschriebenAm is not null)
            return BadRequest("Der Beleg ist festgeschrieben — die Sprache lässt sich nicht mehr ändern.");
        r.Sprache = daten.Sprache;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Löscht die Probe-Rechnung zu einem Einmalangebot samt ihren Belegen — zum Aufräumen nach dem Durchspielen.</summary>
    [HttpDelete("/api/rechnungen/{id:int}")]
    public async Task<IActionResult> ProbeLoeschen(int id, CancellationToken ct)
    {
        if (!await DarfLaufenAsync(ct))
            return Verboten(NurLaufen);
        return await dienst.ProbeLoeschenAsync(id, ct) is { } fehler ? BadRequest(fehler) : NoContent();
    }

    /// <summary>Der Beleg als PDF — wie die Angebotsseite, ohne Deckblatt und Nachschaltseiten; deutsch oder englisch.</summary>
    [HttpGet("/api/rechnungen/{id:int}/pdf")]
    public async Task<IActionResult> Pdf(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        var r = await MitAnschriftAsync(id, ct);
        if (r is null)
            return NotFound();
        var adresse = Rechnungsanschrift(r);
        var anschrift = adresse is null
            ? new List<string>()
            : new[] { adresse.Zusatz, adresse.Strasse, $"{adresse.Plz} {adresse.Ort}".Trim(), AngebotRegeln.Land(adresse.Land, r.Sprache) }
                .Where(z => !string.IsNullOrWhiteSpace(z)).Select(z => z!).ToList();
        var probe = Belegregeln.IstProbe(r.Nummer);
        // ZUGFeRD: Das XML kommt ins PDF, sobald alle Pflichtangaben da sind — sonst bleibt es ein einfaches PDF
        var eDaten = EDaten(r);
        var pdf = AngebotPdf.RechnungErzeugen(new RechnungPdfDaten(
            r.Art, r.Sprache, ImPdf(r), probe, r.Kunde.Firmenname, r.Kunde.Kundennummer, anschrift, r.AboNummer,
            r.Rechnungsdatum, r.LeistungVon, r.LeistungBis, r.Bestellnummer, r.Kundenreferenz, r.ZahlungszielTage,
            r.Rechnungsdatum.AddDays(r.ZahlungszielTage), r.Steuerfall, r.Netto, r.SteuerProzent, r.Steuer, r.Brutto,
            r.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).Select(p => new RechnungPdfPosition(
                p.Bezeichnung, p.Beschreibung, p.Menge, p.Einzelpreis, p.Preisangabe, p.Art == RechnungZeile.Einmalig,
                p.Art == RechnungZeile.Gutschrift, p.Monate, p.Von, p.Bis, p.Betrag)).ToList(),
            r.BezugRechnung is { } b ? ImPdf(b) : null, r.BezugRechnung?.Rechnungsdatum, r.Grund, r.Kunde.UStIdNr),
            ERechnung.Pruefen(eDaten).Count == 0 ? ERechnung.Erzeugen(eDaten) : null);
        return File(pdf, "application/pdf", $"{RechnungslaufDienst.Kennung(r.Nummer, r.ProbeNr, r.Art)}.pdf");
    }

    /// <summary>Das Rechnungs-XML der E-Rechnung (EN 16931) allein — dasselbe, das im PDF steckt.</summary>
    [HttpGet("/api/rechnungen/{id:int}/xml")]
    public async Task<IActionResult> Xml(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        var r = await MitAnschriftAsync(id, ct);
        if (r is null)
            return NotFound();
        var daten = EDaten(r);
        if (ERechnung.Pruefen(daten) is { Count: > 0 } fehlt)
            return BadRequest("Für die E-Rechnung fehlt noch etwas: " + string.Join(" ", fehlt));
        return File(ERechnung.Erzeugen(daten), "application/xml", $"{RechnungslaufDienst.Kennung(r.Nummer, r.ProbeNr, r.Art)}.xml");
    }

    /// <summary>
    /// Die Rechnung als XRechnung: reines XML für Behörden, die das verlangen. Braucht die Leitweg-ID
    /// am Kunden und einen Ansprechpartner für den Rechnungsempfang mit E-Mail-Adresse.
    /// </summary>
    [HttpGet("/api/rechnungen/{id:int}/xrechnung")]
    public async Task<IActionResult> XRechnung(int id, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        var r = await MitAnschriftAsync(id, ct);
        if (r is null)
            return NotFound();
        var daten = EDaten(r);
        if (ERechnung.Pruefen(daten, xrechnung: true) is { Count: > 0 } fehlt)
            return BadRequest("Für die XRechnung fehlt noch etwas: " + string.Join(" ", fehlt));
        return File(ERechnung.Erzeugen(daten, xrechnung: true), "application/xml", $"{RechnungslaufDienst.Kennung(r.Nummer, r.ProbeNr, r.Art)}-xrechnung.xml");
    }

    private Task<Rechnung?> MitAnschriftAsync(int id, CancellationToken ct) =>
        db.Rechnungen.AsNoTracking().Include(x => x.Kunde).ThenInclude(k => k!.Adressen).Include(x => x.Kunde).ThenInclude(k => k!.Ansprechpartner)
            .Include(x => x.Positionen)
            .Include(x => x.Rechnungslauf).Include(x => x.FestgeschriebenVon).Include(x => x.BezugRechnung)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

    /// <summary>Rechnungsanschrift, wenn es eine gibt — sonst der Hauptsitz.</summary>
    private static Domain.Customers.Adresse? Rechnungsanschrift(Rechnung r) =>
        r.Kunde!.Adressen.Where(x => x.Aktiv)
            .OrderBy(x => x.Typ == Domain.Customers.AdressTyp.Rechnung ? 0 : x.Typ == Domain.Customers.AdressTyp.Hauptsitz ? 1 : 2).ThenBy(x => x.Id).FirstOrDefault();

    /// <summary>Auf PDF und im XML steht der Titel davor („Rechnung Probe 7“) — die Kennung „Probe-Rechnung 7“ wäre dort doppelt.</summary>
    private static string ImPdf(Rechnung x) => string.IsNullOrWhiteSpace(x.Nummer) ? $"Probe {x.ProbeNr}" : x.Nummer;

    private static ERechnungDaten EDaten(Rechnung r)
    {
        var a = Rechnungsanschrift(r);
        return new ERechnungDaten(
            r.Art, ImPdf(r), r.Rechnungsdatum, r.Kunde!.Firmenname, r.Kunde.Kundennummer, a?.Strasse, a?.Zusatz, a?.Plz, a?.Ort, a?.Land, r.Kunde.UStIdNr,
            r.Bestellnummer, r.AboNummer, r.LeistungVon, r.LeistungBis, r.ZahlungszielTage, r.Rechnungsdatum.AddDays(r.ZahlungszielTage),
            r.Steuerfall, r.SteuerProzent, r.Netto, r.Steuer, r.Brutto,
            r.BezugRechnung is { } b ? ImPdf(b) : null, r.BezugRechnung?.Rechnungsdatum, r.Grund,
            r.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id)
                .Select(p => new ERechnungZeile(p.Bezeichnung, p.Beschreibung, p.Menge, p.Betrag, p.Von, p.Bis)).ToList(),
            r.Kunde.LeitwegId,
            // XRechnung verlangt eine elektronische Adresse des Käufers: der Ansprechpartner für den
            // Rechnungsempfang, sonst der Hauptansprechpartner
            r.Kunde.Ansprechpartner
                .Where(p => p.Aktiv && !string.IsNullOrWhiteSpace(p.Email)
                            && (p.Rollen & (Domain.Customers.AnsprechpartnerRolle.Rechnungsempfang | Domain.Customers.AnsprechpartnerRolle.Hauptansprechpartner)) != 0)
                .OrderByDescending(p => p.Rollen.HasFlag(Domain.Customers.AnsprechpartnerRolle.Rechnungsempfang)).ThenBy(p => p.Id)
                .Select(p => p.Email).FirstOrDefault());
    }

    /// <summary>Belege eines Abos oder eines Kunden, jüngste zuerst — für die Seite des Abos und die Kundenakte.</summary>
    [HttpGet("/api/rechnungen")]
    public async Task<ActionResult<List<RechnungKurz>>> ZumAbo([FromQuery] int? aboId, [FromQuery] int? kundeId, CancellationToken ct)
    {
        if (!await DarfLesenAsync(ct))
            return Verboten(NurLesen);
        if (aboId is null && kundeId is null)
            return BadRequest("Bitte ein Abo oder einen Kunden nennen.");
        return Ok(await KurzAsync(db.Rechnungen.Where(r => (aboId == null || r.AboId == aboId) && (kundeId == null || r.KundeId == kundeId)), ct));
    }

    private async Task<List<RechnungKurz>> KurzAsync(IQueryable<Rechnung> abfrage, CancellationToken ct)
    {
        var liste = await abfrage.AsNoTracking().OrderByDescending(r => r.Id).Take(100)
            .Select(r => new
            {
                r.Id, r.Nummer, r.ProbeNr, r.Art, r.KundeId, Kunde = r.Kunde!.Firmenname, r.AboId, r.AboNummer, r.Rechnungsdatum, r.LeistungVon,
                r.LeistungBis, r.Bestellnummer, r.Netto, r.Brutto, r.FestgeschriebenAm,
                BezugNummer = r.BezugRechnung != null ? r.BezugRechnung.Nummer : null,
                BezugProbeNr = r.BezugRechnung != null ? (int?)r.BezugRechnung.ProbeNr : null,
            })
            .ToListAsync(ct);
        var storniert = await StornierteAsync(liste.Select(r => r.Id).ToList(), ct);
        return liste.Select(r => new RechnungKurz(r.Id, RechnungslaufDienst.Kennung(r.Nummer, r.ProbeNr, r.Art), r.KundeId, r.Kunde, r.AboId, r.AboNummer,
            r.Rechnungsdatum, r.LeistungVon, r.LeistungBis, r.Bestellnummer, r.Netto, r.Brutto,
            RechnungslaufDienst.ArtText(r.Art), r.FestgeschriebenAm != null, storniert.Contains(r.Id),
            r.BezugProbeNr is { } nr ? RechnungslaufDienst.Kennung(r.BezugNummer, nr) : null)).ToList();
    }

    /// <summary>Welche dieser Rechnungen ein Storno haben.</summary>
    private async Task<HashSet<int>> StornierteAsync(List<int> ids, CancellationToken ct) =>
        (await db.Rechnungen.AsNoTracking().Where(r => r.Art == RechnungArt.Storno && r.BezugRechnungId != null && ids.Contains(r.BezugRechnungId.Value))
            .Select(r => r.BezugRechnungId!.Value).ToListAsync(ct)).ToHashSet();

    private static string? StichtagPruefen(DateOnly stichtag)
    {
        var heute = DateOnly.FromDateTime(DateTime.Now);
        return stichtag < heute.AddYears(-2) || stichtag > heute.AddYears(3) ? "Der Stichtag liegt zu weit weg — bitte prüfen." : null;
    }
}
