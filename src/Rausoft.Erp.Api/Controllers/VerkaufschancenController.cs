using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Domain.Vorgaenge;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Verkaufschancen (Pipeline) — ANFORDERUNGEN.md, „Umstellung von Angebot, Abo und Rechnung“
/// (MP 15.12.2026): Stufen als Spalten, je Chance Aufgaben (Aktivitäten, Wiedervorlagen) und ein
/// Verlauf. Lesen darf jeder aktive Mitarbeiter — wie in der Kundenakte sieht jeder, was der
/// Vertrieb gerade tut. Anlegen, ändern, abschließen und die Stufen pflegen: Vertrieb und Admin.
/// Aufgaben an einer Chance legt jeder an (wie in der Akte); bearbeitet werden sie über die
/// Aufgaben-Endpunkte der Akte (<see cref="AufgabenRegeln"/>).
/// </summary>
[ApiController]
[Route("api/verkaufschancen")]
public class VerkaufschancenController(
    ErpDbContext db, Dienste.AngemeldeterMitarbeiter angemeldet, Dienste.AufgabenDienst aufgaben) : ControllerBase
{
    private const int MaxKarten = 1000;
    private const string EntfallenVerloren = "verloren";

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    private Task<bool> DarfAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin, ct);

    private IActionResult Verboten() => StatusCode(StatusCodes.Status403Forbidden,
        "Verkaufschancen anlegen und ändern dürfen Vertrieb und Admin.");

    // --- Pipeline ---------------------------------------------------------------------

    /// <param name="abgeschlossene">Statt der offenen die gewonnenen und verlorenen der letzten zwölf Monate.</param>
    /// <param name="kundeId">Nur die Chancen dieses Kunden — für „Offen bei diesem Kunden“ in der Akte.</param>
    [HttpGet]
    public async Task<ActionResult<PipelineUebersicht>> Liste(
        [FromQuery] bool abgeschlossene = false, [FromQuery] int? kundeId = null, CancellationToken ct = default)
    {
        var stufen = await StufenAsync(ct);
        var seit = DateTime.UtcNow.AddMonths(-12);
        var abfrage = db.Verkaufschancen.AsNoTracking();
        if (kundeId is { } nurKunde)
            abfrage = abfrage.Where(c => c.KundeId == nurKunde);
        abfrage = abgeschlossene
            ? abfrage.Where(c => c.Status != VerkaufschanceStatus.Offen && c.AbgeschlossenAm >= seit).OrderByDescending(c => c.AbgeschlossenAm)
            : abfrage.Where(c => c.Status == VerkaufschanceStatus.Offen).OrderBy(c => c.StufeSeit);

        var roh = await abfrage.Take(MaxKarten)
            .Select(c => new
            {
                c.Id, c.Titel, c.KundeId, c.Firma, c.Kontakt, c.StufeId, c.StufeSeit, c.VerkaeuferId, c.VerkaeuferName,
                c.Status, c.AbgeschlossenAm, c.VerlustGrund, c.AnfrageId, c.OdooLeadId, c.ErstelltAm, c.VorgangId, c.ZurueckgestelltBis, c.ZurueckgestelltGrund,
                Kunde = c.Kunde != null ? c.Kunde.Firmenname : null,
                Kundennummer = c.Kunde != null ? c.Kunde.Kundennummer : null,
                Verkaeufer = c.Verkaeufer != null ? c.Verkaeufer.Anzeigename : null,
            })
            .ToListAsync(ct);

        var ids = roh.Select(c => c.Id).ToList();
        var heute = Heute;
        var offeneAufgaben = (await db.Aufgaben.AsNoTracking()
                .Where(Aufgabe.IstOffen)
                .Where(a => a.VerkaufschanceId != null && ids.Contains(a.VerkaufschanceId.Value))
                .Select(a => new
                {
                    ChanceId = a.VerkaufschanceId!.Value, a.Titel, a.Art,
                    Datum = a.Status == AufgabenStatus.WartetAufKunden ? a.Wiedervorlage ?? a.Faellig : a.Faellig,
                    Zustaendig = a.Zustaendig != null ? a.Zustaendig.Anzeigename
                        : a.ZustaendigBereich != null ? "Pool " + a.ZustaendigBereich.Name : a.ZustaendigName,
                })
                .ToListAsync(ct))
            .ToLookup(a => a.ChanceId);

        var auftraege = abgeschlossene ? null : await AuftraegeAsync(roh.Select(c => c.KundeId).OfType<int>().Distinct().ToList(), ct);
        var jetzt = DateTime.UtcNow;

        var karten = roh.Select(c =>
        {
            var liste = offeneAufgaben[c.Id].OrderBy(a => a.Datum ?? DateOnly.MaxValue).ToList();
            var naechste = liste.FirstOrDefault();
            return new VerkaufschanceKarte(
                c.Id, c.Titel, VerkaufschancenRegeln.Anzeige(c.Kunde, c.Firma, c.Kontakt), c.KundeId, c.Kundennummer, c.Kontakt,
                c.StufeId, c.VerkaeuferId, c.Verkaeufer ?? c.VerkaeuferName, StatusText(c.Status),
                Math.Max(0, (int)(jetzt - c.StufeSeit).TotalDays),
                naechste is null ? null
                    : new ChanceAufgabeKurz(naechste.Titel, naechste.Art, naechste.Datum, naechste.Datum < heute, naechste.Zustaendig),
                liste.Count, c.AbgeschlossenAm, c.VerlustGrund,
                c.AnfrageId is not null ? "Website-Anfrage" : c.OdooLeadId is not null ? "aus Odoo übernommen" : null,
                auftraege is not null && c.KundeId is { } kunde
                    ? VerkaufschancenRegeln.BestelltHinweis(c.ErstelltAm, auftraege[kunde]) : null,
                c.VorgangId, c.ZurueckgestelltBis, c.ZurueckgestelltGrund,
                VerkaufschancenRegeln.IstZurueckgestellt(c.Status, c.ZurueckgestelltBis, heute));
        }).ToList();

        // In der Kundenakte steht bei jeder Chance, was der Kunde wann erhalten hat
        if (kundeId is not null)
            for (var i = 0; i < karten.Count; i++)
            {
                var c = roh[i];
                karten[i] = karten[i] with { Stationen = await StationenAsync(c.Id, c.KundeId, c.AnfrageId, c.ErstelltAm, ct) };
            }

        var darf = await DarfAsync(ct);
        var bausteine = !darf || kundeId is not null ? null : await db.Textbausteine.AsNoTracking()
            .Where(t => t.EntferntAm == null && t.Aktiv).OrderBy(t => t.Name)
            .Select(t => new AuswahlEintrag(t.Id, t.Name, t.Verwendung)).ToListAsync(ct);
        return Ok(new PipelineUebersicht(stufen, karten, await MitarbeiterAsync(ct), await angemeldet.IdAsync(ct), darf, bausteine));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<VerkaufschanceDetail>> Detail(int id, CancellationToken ct)
    {
        var c = await db.Verkaufschancen.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new
            {
                Chance = x,
                Kunde = x.Kunde != null ? x.Kunde.Firmenname : null,
                Kundennummer = x.Kunde != null ? x.Kunde.Kundennummer : null,
                Verkaeufer = x.Verkaeufer != null ? x.Verkaeufer.Anzeigename : null,
                ErstelltVon = x.ErstelltVon != null ? x.ErstelltVon.Anzeigename : null,
                x.Anfrage,
            })
            .FirstOrDefaultAsync(ct);
        if (c is null)
            return NotFound();
        var chance = c.Chance;

        var heute = Heute;
        var betrachter = await aufgaben.BetrachterAsync(ct);
        var aufgabenRoh = await db.Aufgaben.AsNoTracking()
            .Where(a => a.VerkaufschanceId == id && a.Status != AufgabenStatus.Entfallen)
            .Select(a => new
            {
                a.Id, a.Titel, a.Art, a.Beschreibung, a.Faellig, a.Wiedervorlage, a.Status, a.ErledigtAm,
                a.VorgangId, a.OdooId, a.ErstelltVonId, a.ZustaendigId, a.ZustaendigBereichId,
                PersonBereichId = a.Zustaendig != null ? a.Zustaendig.BereichId : null,
                Zustaendig = a.Zustaendig != null ? a.Zustaendig.Anzeigename
                    : a.ZustaendigBereich != null ? "Pool " + a.ZustaendigBereich.Name : a.ZustaendigName,
            })
            .ToListAsync(ct);
        var aufgabenListe = aufgabenRoh.Select(a =>
            {
                var lage = new AufgabenLage(a.VorgangId, a.OdooId, a.ErstelltVonId, a.ZustaendigId, a.ZustaendigBereichId, a.PersonBereichId);
                var erledigt = a.Status == AufgabenStatus.Erledigt;
                var rechte = Dienste.AufgabenDienst.Rechte(lage, betrachter, erledigt);
                var datum = a.Status == AufgabenStatus.WartetAufKunden ? a.Wiedervorlage ?? a.Faellig : a.Faellig;
                return new ChanceAufgabe(a.Id, a.Titel, a.Art, a.Beschreibung, datum, !erledigt && datum < heute, a.Zustaendig,
                    erledigt, a.ErledigtAm, rechte.Auftrag || rechte.Steuern, rechte.Erledigen);
            })
            .OrderBy(a => a.Erledigt).ThenBy(a => a.Erledigt ? DateOnly.MinValue : a.Faellig ?? DateOnly.MaxValue)
            .ThenByDescending(a => a.ErledigtAm)
            .ToList();

        var verlauf = await db.VerkaufschanceEreignisse.AsNoTracking().Where(e => e.VerkaufschanceId == id)
            .OrderByDescending(e => e.Zeitpunkt).ThenByDescending(e => e.Id)
            .Select(e => new ChanceEreignis(e.Zeitpunkt, e.Mitarbeiter != null ? e.Mitarbeiter.Anzeigename : null, e.Text))
            .ToListAsync(ct);

        var angebote = new List<ChanceAngebot>();
        List<ChanceVorgang>? kundenVorgaenge = null;
        string? bestellt = null;
        if (chance.KundeId is { } kundeId)
        {
            kundenVorgaenge = await db.Vorgaenge.AsNoTracking().Where(v => v.KundeId == kundeId)
                .OrderBy(v => v.AbgeschlossenAm != null).ThenByDescending(v => v.Start).Take(20)
                .Select(v => new ChanceVorgang(v.Id, v.Titel, v.Start, v.AbgeschlossenAm != null))
                .ToListAsync(ct);
            var auftraege = (await AuftraegeAsync([kundeId], ct))[kundeId].ToList();
            if (chance.Status == VerkaufschanceStatus.Offen)
                bestellt = VerkaufschancenRegeln.BestelltHinweis(chance.ErstelltAm, auftraege);
            var roh = await db.Abos.AsNoTracking().Where(a => a.KundeId == kundeId && a.OdooStatus != null)
                .OrderByDescending(a => a.Auftragsdatum).Take(10)
                .Select(a => new { a.Nummer, a.Auftragsdatum, a.OdooStatus })
                .ToListAsync(ct);
            angebote = roh.Select(a => new ChanceAngebot(a.Nummer, a.Auftragsdatum, a.OdooStatus switch
            {
                "draft" => "Angebot angelegt",
                "sent" => "Angebot gesendet",
                "sale" or "done" => "Auftrag bestätigt",
                "cancel" => "storniert",
                _ => a.OdooStatus!,
            }, a.OdooStatus is "draft" or "sent")).ToList();
        }

        // Eigenes Angebot zur Chance bestellt: Hinweis — abgeschlossen wird von Hand
        if (chance.Status == VerkaufschanceStatus.Offen && bestellt is null)
            bestellt = VerkaufschancenRegeln.BestelltHinweisEigen((await db.Angebote.AsNoTracking().Where(a => a.VerkaufschanceId == id)
                    .Select(a => new { a.Nummer, a.ProbeNr, a.BestelltAm }).ToListAsync(ct))
                .Select(a => (AngebotRegeln.Kennung(a.Nummer, a.ProbeNr), a.BestelltAm)));

        var darf = await DarfAsync(ct);
        var namen = c.Anfrage is null ? null : AnfrageHerkunft.KampagnenNamen(await db.Einstellungen.AsNoTracking()
            .Where(e => e.Schluessel == EinstellungsSchluessel.AnfragenKampagnen).Select(e => e.Wert).FirstOrDefaultAsync(ct));
        return Ok(new VerkaufschanceDetail(
            chance.Id, chance.Titel, VerkaufschancenRegeln.Anzeige(c.Kunde, chance.Firma, chance.Kontakt),
            chance.KundeId, c.Kunde, c.Kundennummer, chance.Firma, chance.Kontakt, chance.Email, chance.Telefon,
            chance.StufeId, chance.StufeSeit, chance.VerkaeuferId, c.Verkaeufer ?? chance.VerkaeuferName,
            StatusText(chance.Status), chance.VerlustGrund, chance.AbgeschlossenAm, chance.Notiz,
            chance.AnfrageId, c.Anfrage is null ? null : $"{c.Anfrage.Formular} · {AnfrageHerkunft.Text(c.Anfrage, namen!)}",
            chance.OdooLeadId is not null, chance.ErstelltAm, c.ErstelltVon,
            await StufenAsync(ct), await MitarbeiterAsync(ct), aufgabenListe, verlauf, angebote, bestellt,
            darf, darf && (betrachter.IstAdmin || chance.ErstelltVonId == betrachter.Id),
            chance.VorgangId,
            chance.VorgangId is { } vid
                ? await db.Vorgaenge.Where(v => v.Id == vid).Select(v => v.Titel).FirstOrDefaultAsync(ct) : null,
            kundenVorgaenge,
            chance.ZurueckgestelltBis, chance.ZurueckgestelltGrund,
            VerkaufschancenRegeln.IstZurueckgestellt(chance.Status, chance.ZurueckgestelltBis, heute),
            await StationenAsync(chance.Id, chance.KundeId, chance.AnfrageId, chance.ErstelltAm, ct)));
    }

    // --- Anlegen und ändern -----------------------------------------------------------

    [HttpPost]
    public async Task<ActionResult<int>> Anlegen(VerkaufschanceSpeichern daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return (ActionResult)Verboten();
        var ich = await angemeldet.IdAsync(ct);

        Anfrage? anfrage = null;
        if (daten.AnfrageId is { } anfrageId)
        {
            anfrage = await db.Anfragen.AsNoTracking().FirstOrDefaultAsync(a => a.Id == anfrageId, ct);
            if (anfrage is null)
                return BadRequest("Die Website-Anfrage gibt es nicht mehr.");
            if (await db.Verkaufschancen.Where(c => c.AnfrageId == anfrageId).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct) is { } vorhanden)
                return Conflict($"Zu dieser Anfrage gibt es schon eine Verkaufschance (Nr. {vorhanden}).");
        }

        var kundeId = daten.KundeId ?? anfrage?.KundeId;
        var firma = Leer(daten.Firma) ?? anfrage?.Firma;
        var kontakt = Leer(daten.Kontakt) ?? anfrage?.Kontaktname();
        var titel = Leer(daten.Titel) ?? VerkaufschancenRegeln.TitelVorschlag(anfrage?.Formular, firma, kontakt);
        if (VerkaufschancenRegeln.Pruefen(titel, kundeId, firma, kontakt, daten.Notiz) is { } fehler)
            return BadRequest(fehler);
        if (await StammdatenPruefenAsync(kundeId, daten.VerkaeuferId, null, ct) is { } stammFehler)
            return BadRequest(stammFehler);

        var stufen = await StufenAsync(ct);
        var stufe = daten.StufeId is { } gewaehlt
            ? stufen.FirstOrDefault(s => s.Id == gewaehlt && s.Aktiv)
            : stufen.FirstOrDefault(s => s.Aktiv);
        if (stufe is null)
            return BadRequest("Die gewählte Stufe gibt es nicht (mehr).");

        var jetzt = DateTime.UtcNow;
        var chance = new Verkaufschance
        {
            Titel = titel,
            KundeId = kundeId,
            Firma = Kuerzen(firma, 300),
            Kontakt = Kuerzen(kontakt, 200),
            Email = Kuerzen(Leer(daten.Email) ?? anfrage?.Email, 320),
            Telefon = Kuerzen(Leer(daten.Telefon) ?? anfrage?.Telefon, 50),
            StufeId = stufe.Id,
            StufeSeit = jetzt,
            VerkaeuferId = daten.VerkaeuferId ?? ich,
            Notiz = Leer(daten.Notiz),
            AnfrageId = anfrage?.Id,
            ErstelltAm = jetzt,
            ErstelltVonId = ich,
        };
        Vermerken(chance, ich, anfrage is null
            ? $"Verkaufschance angelegt (Stufe {stufe.Name})"
            : $"Verkaufschance aus der Website-Anfrage „{anfrage.Formular}“ angelegt (Stufe {stufe.Name})");
        // Die erste Stufe ist die erste Station im Werdegang
        chance.Ereignisse[^1].Art = VerkaufschanceEreignisArt.Stufe;
        chance.Ereignisse[^1].StufeId = stufe.Id;

        await using var transaktion = await db.Database.BeginTransactionAsync(ct);
        db.Verkaufschancen.Add(chance);
        // Ist an der ersten Stufe eine Aufgabe hinterlegt, entsteht sie gleich mit
        var ersteStufe = await db.VerkaufsStufen.FirstAsync(s => s.Id == stufe.Id, ct);
        VerkaufschancenAutomatik.StufenAufgabe(db, chance, ersteStufe, jetzt, ich);
        await db.SaveChangesAsync(ct);
        foreach (var aufgabe in db.Aufgaben.Local.Where(a => a.VerkaufschanceId == chance.Id && a.StrangSchluessel == null))
            aufgabe.StrangSchluessel = VerkaufschancenRegeln.StrangSchluessel(chance.Id);
        AkteEintrag(chance, ich, $"Verkaufschance angelegt: {chance.Titel}", $"Stufe {stufe.Name}");
        await db.SaveChangesAsync(ct);
        await transaktion.CommitAsync(ct);
        return Ok(chance.Id);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Aendern(int id, VerkaufschanceSpeichern daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (VerkaufschancenRegeln.Pruefen(daten.Titel, daten.KundeId, daten.Firma, daten.Kontakt, daten.Notiz) is { } fehler)
            return BadRequest(fehler);
        if (await StammdatenPruefenAsync(daten.KundeId == chance.KundeId ? null : daten.KundeId,
                daten.VerkaeuferId, chance.VerkaeuferId, ct) is { } stammFehler)
            return BadRequest(stammFehler);
        var ich = await angemeldet.IdAsync(ct);

        var teile = new List<string>();
        var titel = daten.Titel!.Trim();
        if (titel != chance.Titel)
        {
            teile.Add($"Titel: „{chance.Titel}“ → „{titel}“");
            chance.Titel = titel;
            // Die Aufgaben tragen den Titel als Bezug — er zieht mit
            foreach (var a in await db.Aufgaben.Where(a => a.VerkaufschanceId == id).ToListAsync(ct))
                a.Bezug = VerkaufschancenRegeln.Bezug(titel);
        }
        if (daten.KundeId is { } neuerKunde && neuerKunde != chance.KundeId)
        {
            // Aufgaben, Verlaufseinträge und Mails der Chance ziehen in die Akte des Kunden
            await Dienste.VerkaufschancenKunde.ZuordnenAsync(db, chance, neuerKunde, ich, null, ct);
        }
        else if (daten.KundeId is null && chance.KundeId is not null)
        {
            teile.Add("Kundenzuordnung gelöst");
            chance.KundeId = null;
            foreach (var a in await db.Aufgaben.Where(a => a.VerkaufschanceId == id).ToListAsync(ct))
                a.KundeId = null;
            // Ohne Kunden gibt es keine Akte, in der die Einträge der Chance stehen könnten
            db.Aktivitaeten.RemoveRange(await AkteEintraege(id).ToListAsync(ct));
        }
        if (daten.VerkaeuferId != chance.VerkaeuferId)
        {
            var von = chance.VerkaeuferId is { } alt ? await NameAsync(alt, ct) : chance.VerkaeuferName ?? "niemand";
            var an = daten.VerkaeuferId is { } neuV ? await NameAsync(neuV, ct) : "niemand";
            teile.Add($"Verkäufer: {von} → {an}");
            chance.VerkaeuferId = daten.VerkaeuferId;
            chance.VerkaeuferName = null;
        }
        chance.Firma = Kuerzen(Leer(daten.Firma), 300);
        chance.Kontakt = Kuerzen(Leer(daten.Kontakt), 200);
        chance.Email = Kuerzen(Leer(daten.Email), 320);
        chance.Telefon = Kuerzen(Leer(daten.Telefon), 50);
        chance.Notiz = Leer(daten.Notiz);
        if (teile.Count > 0)
            Vermerken(chance, ich, string.Join("\n", teile));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Kunden aus dem Bestand, die zu einer Chance ohne Kunden passen könnten — Vorschläge zum Zuordnen.</summary>
    [HttpGet("{id:int}/kundentreffer")]
    public async Task<ActionResult<List<AnfrageDublette>>> Kundentreffer(int id, CancellationToken ct)
    {
        var chance = await db.Verkaufschancen.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.KundeId, c.Firma, c.Email }).FirstOrDefaultAsync(ct);
        if (chance is null)
            return NotFound();
        return chance.KundeId is not null ? Ok(new List<AnfrageDublette>())
            : Ok(await Dienste.VerkaufschancenKunde.TrefferAsync(db, chance.Firma, chance.Email, ct));
    }

    /// <summary>Ordnet eine Chance ohne Kunden einem Kunden zu — Aufgaben, Verlauf und Mails ziehen in dessen Akte.</summary>
    [HttpPut("{id:int}/kunde")]
    public async Task<IActionResult> KundeZuordnen(int id, AnfrageKundeSetzen daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (daten.KundeId is not { } kundeId || !await db.Kunden.AnyAsync(k => k.Id == kundeId, ct))
            return BadRequest("Der gewählte Kunde existiert nicht (mehr).");
        if (chance.KundeId == kundeId)
            return NoContent();
        await Dienste.VerkaufschancenKunde.ZuordnenAsync(db, chance, kundeId, await angemeldet.IdAsync(ct), null, ct);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("{id:int}/stufe")]
    public async Task<IActionResult> StufeSetzen(int id, VerkaufschanceStufeSetzen daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.Include(c => c.Stufe).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (chance.Status != VerkaufschanceStatus.Offen)
            return BadRequest("Die Verkaufschance ist abgeschlossen — bitte erst wieder öffnen.");
        if (chance.StufeId == daten.StufeId)
            return NoContent();
        var stufe = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == daten.StufeId && s.Aktiv, ct);
        if (stufe is null)
            return BadRequest("Die gewählte Stufe gibt es nicht (mehr).");
        VerkaufschancenAutomatik.StufeSetzen(db, chance, stufe, DateTime.UtcNow, await angemeldet.IdAsync(ct), null, automatisch: false);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Gewonnen oder verloren. Bei „verloren“ entfallen die offenen Aufgaben der Chance — sie
    /// stünden sonst weiter unter „Meine Aufgaben“; „Wieder öffnen“ holt sie zurück.
    /// </summary>
    [HttpPost("{id:int}/abschluss")]
    public async Task<IActionResult> Abschliessen(int id, VerkaufschanceAbschluss daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (VerkaufschancenRegeln.AbschlussPruefen(chance.Status, daten.Gewonnen, daten.Grund) is { } fehler)
            return BadRequest(fehler);
        var ich = await angemeldet.IdAsync(ct);
        var grund = Leer(daten.Grund);

        if (daten.Gewonnen)
        {
            // Mit einem vorhandenen Vorgang des Kunden oder bewusst ohne; ein neuer Vorgang entsteht
            // über „Vorgang anlegen“ (api/vorgaenge) und schließt die Chance dort mit ab
            Vorgang? vorgang = null;
            if (daten.VorgangId is { } vorgangId)
            {
                vorgang = await db.Vorgaenge.FirstOrDefaultAsync(v => v.Id == vorgangId, ct);
                if (VerkaufschancenRegeln.VorgangPruefen(chance.Status, gewinntGerade: true, chance.KundeId, vorgang?.KundeId) is { } vorgangFehler)
                    return BadRequest(vorgangFehler);
            }
            Dienste.VerkaufschancenProtokoll.Gewinnen(db, chance, ich, vorgang, vorgangNeu: false);
            await db.SaveChangesAsync(ct);
            return NoContent();
        }

        (chance.ZurueckgestelltBis, chance.ZurueckgestelltGrund) = (null, null);
        chance.Status = VerkaufschanceStatus.Verloren;
        chance.AbgeschlossenAm = DateTime.UtcNow;
        chance.VerlustGrund = grund;
        var text = $"Verloren: {grund}";
        var offene = await db.Aufgaben
            .Where(a => a.VerkaufschanceId == id && a.Status != AufgabenStatus.Erledigt && a.Status != AufgabenStatus.Entfallen)
            .ToListAsync(ct);
        foreach (var a in offene)
        {
            a.Status = AufgabenStatus.Entfallen;
            a.EntfallenGrund = EntfallenVerloren;
        }
        if (offene.Count > 0)
            text += $"\n{offene.Count} offene {(offene.Count == 1 ? "Aufgabe" : "Aufgaben")} entfallen";
        Vermerken(chance, ich, text);
        AkteEintrag(chance, ich, $"Verkaufschance verloren: {chance.Titel}", grund);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Vorgang an einer gewonnenen Chance nachholen, wechseln oder lösen (<c>null</c>) — für den Fall,
    /// dass beim Gewinnen noch keiner gewählt wurde.
    /// </summary>
    [HttpPut("{id:int}/vorgang")]
    public async Task<IActionResult> VorgangSetzen(int id, VerkaufschanceVorgangSetzen daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (chance.VorgangId == daten.VorgangId)
            return NoContent();
        Vorgang? vorgang = null;
        if (daten.VorgangId is { } vorgangId)
        {
            vorgang = await db.Vorgaenge.FirstOrDefaultAsync(v => v.Id == vorgangId, ct);
            if (VerkaufschancenRegeln.VorgangPruefen(chance.Status, gewinntGerade: false, chance.KundeId, vorgang?.KundeId) is { } fehler)
                return BadRequest(fehler);
        }
        Dienste.VerkaufschancenProtokoll.VorgangSetzen(chance, await angemeldet.IdAsync(ct), vorgang, vorgangNeu: false);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/oeffnen")]
    public async Task<IActionResult> WiederOeffnen(int id, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (chance.Status == VerkaufschanceStatus.Offen)
            return NoContent();
        if (!await db.VerkaufsStufen.AnyAsync(s => s.Id == chance.StufeId && s.Aktiv, ct))
        {
            // Die frühere Stufe ist nicht mehr wählbar — dann beginnt die Chance in der ersten
            var erste = (await StufenAsync(ct)).FirstOrDefault(s => s.Aktiv);
            if (erste is null)
                return BadRequest("Es gibt keine aktive Stufe.");
            chance.StufeId = erste.Id;
        }
        chance.Status = VerkaufschanceStatus.Offen;
        chance.AbgeschlossenAm = null;
        chance.VerlustGrund = null;
        chance.StufeSeit = DateTime.UtcNow;
        var zurueck = await db.Aufgaben
            .Where(a => a.VerkaufschanceId == id && a.Status == AufgabenStatus.Entfallen && a.EntfallenGrund == EntfallenVerloren)
            .ToListAsync(ct);
        foreach (var a in zurueck)
        {
            a.Status = AufgabenStatus.Offen;
            a.EntfallenGrund = null;
        }
        Vermerken(chance, await angemeldet.IdAsync(ct), zurueck.Count == 0 ? "Wieder geöffnet"
            : $"Wieder geöffnet\n{zurueck.Count} {(zurueck.Count == 1 ? "Aufgabe" : "Aufgaben")} wieder offen");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Zurückstellen (MP 15.12.2026): Die Chance wartet auf den Kunden oder ruht. Bis zum Datum
    /// steht sie nicht in der Pipeline; am Tag selbst ist sie von allein wieder da.
    /// </summary>
    [HttpPut("{id:int}/zurueckstellen")]
    public async Task<IActionResult> Zurueckstellen(int id, VerkaufschanceZurueckstellen daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (VerkaufschancenRegeln.ZurueckstellenPruefen(chance.Status, daten.Bis, daten.Grund, Heute) is { } fehler)
            return BadRequest(fehler);
        chance.ZurueckgestelltBis = daten.Bis;
        chance.ZurueckgestelltGrund = daten.Grund!.Trim();
        Vermerken(chance, await angemeldet.IdAsync(ct), $"Zurückgestellt bis {daten.Bis:dd.MM.yyyy}: {chance.ZurueckgestelltGrund}");
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Zurückstellung aufheben — vorzeitig, oder als „gesehen“, wenn das Datum erreicht ist.</summary>
    [HttpDelete("{id:int}/zurueckstellen")]
    public async Task<IActionResult> Weiterbearbeiten(int id, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        if (chance.ZurueckgestelltBis is null)
            return NoContent();
        var vorzeitig = VerkaufschancenRegeln.IstZurueckgestellt(chance.Status, chance.ZurueckgestelltBis, Heute);
        Vermerken(chance, await angemeldet.IdAsync(ct), vorzeitig
            ? $"Zurückstellung aufgehoben (war bis {chance.ZurueckgestelltBis:dd.MM.yyyy})"
            : "Wiedervorlage gesehen — es geht weiter");
        (chance.ZurueckgestelltBis, chance.ZurueckgestelltGrund) = (null, null);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:int}/notiz")]
    public async Task<IActionResult> Notiz(int id, VerkaufschanceNotiz daten, CancellationToken ct)
    {
        var text = Leer(daten.Text);
        if (text is null || text.Length > VerkaufschancenRegeln.MaxNotiz)
            return BadRequest($"Bitte einen Text eingeben (höchstens {VerkaufschancenRegeln.MaxNotiz} Zeichen).");
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        Vermerken(chance, await angemeldet.IdAsync(ct), text);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Löschen ist für Irrtümer da (doppelt angelegt) — verlorene Chancen werden abgeschlossen.
    /// Die Aufgaben bleiben als gewöhnliche Aufgaben des Kunden stehen; war kein Kunde zugeordnet,
    /// gehen sie mit.
    /// </summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Loeschen(int id, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var chance = await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chance is null)
            return NotFound();
        var ich = await angemeldet.IdAsync(ct);
        if (!await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct) && chance.ErstelltVonId != ich)
            return StatusCode(StatusCodes.Status403Forbidden,
                "Löschen darf, wer die Verkaufschance angelegt hat, oder ein Admin. Eine verlorene Chance bitte als „verloren“ abschließen.");
        if (chance.OdooLeadId is not null)
            return BadRequest("Aus Odoo übernommene Verkaufschancen bitte als „verloren“ abschließen — gelöscht kämen sie bei der nächsten Übernahme wieder.");

        foreach (var a in await db.Aufgaben.Where(a => a.VerkaufschanceId == id).ToListAsync(ct))
        {
            a.VerkaufschanceId = null;
            // Ohne Kunden hätte die Aufgabe nach dem Löschen kein Zuhause mehr; mit „verloren“ entfallene braucht niemand
            if (a.KundeId is null || (a.Status == AufgabenStatus.Entfallen && a.EntfallenGrund == EntfallenVerloren))
                db.Aufgaben.Remove(a);
        }
        foreach (var e in await AkteEintraege(id).ToListAsync(ct))
            (e.VerweisTyp, e.VerweisId) = (null, null);
        foreach (var m in await db.Ausgangsmails.Where(m => m.VerkaufschanceId == id).ToListAsync(ct))
            m.VerkaufschanceId = null;
        db.Verkaufschancen.Remove(chance);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // --- Aufgaben an der Chance -------------------------------------------------------

    /// <summary>Auswahllisten für das Aufgaben-Formular — wie in der Akte, nur ohne Vorgänge.</summary>
    [HttpGet("{id:int}/erfassung")]
    public async Task<ActionResult<ErfassungsAuswahl>> Erfassung(int id, CancellationToken ct)
    {
        if (!await db.Verkaufschancen.AnyAsync(c => c.Id == id, ct))
            return NotFound();
        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Aktiv).OrderBy(b => b.Name)
            .Select(b => new AuswahlEintrag(b.Id, b.Name, null)).ToListAsync(ct);
        return Ok(new ErfassungsAuswahl(await MitarbeiterAsync(ct), [], bereiche, [], await angemeldet.IdAsync(ct)));
    }

    [HttpPost("{id:int}/aufgaben")]
    public async Task<ActionResult<int>> AufgabeAnlegen(int id, AufgabeAnlegen anlage, CancellationToken ct)
    {
        var chance = await db.Verkaufschancen.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new { c.KundeId, c.Titel, c.Status }).FirstOrDefaultAsync(ct);
        if (chance is null)
            return NotFound();
        if (chance.Status != VerkaufschanceStatus.Offen)
            return BadRequest("Die Verkaufschance ist abgeschlossen — bitte erst wieder öffnen.");
        var titel = anlage.Titel?.Trim() ?? "";
        if (titel.Length is 0 or > 300)
            return BadRequest("Die Aufgabe braucht einen Titel (höchstens 300 Zeichen).");
        if (anlage.Beschreibung is { Length: > 4000 })
            return BadRequest("Die Beschreibung ist zu lang (höchstens 4000 Zeichen).");
        if (anlage.ZustaendigId is null == anlage.ZustaendigBereichId is null)
            return BadRequest("Bitte genau eine zuständige Person oder einen Bereichs-Pool wählen.");
        if (anlage.ZustaendigId is { } m && !await db.Mitarbeiter.AnyAsync(x => x.Id == m && x.Aktiv, ct))
            return BadRequest("Der gewählte Mitarbeiter existiert nicht oder ist deaktiviert.");
        if (anlage.ZustaendigBereichId is { } b && !await db.Bereiche.AnyAsync(x => x.Id == b && x.Aktiv, ct))
            return BadRequest("Der gewählte Bereich existiert nicht.");

        var ich = await angemeldet.IdAsync(ct);
        var aufgabe = new Aufgabe
        {
            NeuesFuerZustaendigSeit = anlage.ZustaendigId == ich && ich is not null ? null : DateTime.UtcNow,
            KundeId = chance.KundeId,
            VerkaufschanceId = id,
            Titel = titel,
            Art = string.IsNullOrWhiteSpace(anlage.Art) ? "To-do" : Kuerzen(anlage.Art.Trim(), 50),
            Beschreibung = Leer(anlage.Beschreibung),
            Faellig = anlage.Faellig,
            ZustaendigId = anlage.ZustaendigId,
            ZustaendigBereichId = anlage.ZustaendigBereichId,
            Bezug = VerkaufschancenRegeln.Bezug(chance.Titel),
            StrangSchluessel = VerkaufschancenRegeln.StrangSchluessel(id),
            ErstelltAm = DateTime.UtcNow,
            ErstelltVonId = ich,
        };
        db.Aufgaben.Add(aufgabe);
        await db.SaveChangesAsync(ct);
        return Ok(aufgabe.Id);
    }

    // --- Stufen pflegen ---------------------------------------------------------------

    [HttpPost("stufen")]
    public async Task<IActionResult> StufeAnlegen(VerkaufsStufeSpeichern daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        if (await StufenNamePruefenAsync(daten.Name, null, ct) is { } fehler)
            return BadRequest(fehler);
        var letzte = await db.VerkaufsStufen.MaxAsync(s => (int?)s.Reihenfolge, ct) ?? 0;
        db.VerkaufsStufen.Add(new VerkaufsStufe { Name = daten.Name!.Trim(), Reihenfolge = letzte + 1 });
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("stufen/{stufeId:int}")]
    public async Task<IActionResult> StufeAendern(int stufeId, VerkaufsStufeSpeichern daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var stufe = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == stufeId, ct);
        if (stufe is null)
            return NotFound();
        if (await StufenNamePruefenAsync(daten.Name, stufeId, ct) is { } fehler)
            return BadRequest(fehler);
        if (!daten.Aktiv && stufe.Aktiv && !await db.VerkaufsStufen.AnyAsync(s => s.Id != stufeId && s.Aktiv, ct))
            return BadRequest("Mindestens eine Stufe muss wählbar bleiben.");
        stufe.Name = daten.Name!.Trim();
        stufe.Aktiv = daten.Aktiv;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Was eine offene Chance von selbst in diese Stufe hebt (MP 15.12.2026): der Versand bestimmter
    /// E-Mail-Vorlagen und/oder ein Angebot in Odoo. Ein Baustein löst genau eine Stufe aus, das
    /// Angebot ebenso — wer sie hier wählt, nimmt sie einer anderen Stufe weg.
    /// </summary>
    [HttpPut("stufen/{stufeId:int}/ausloeser")]
    public async Task<IActionResult> StufeAusloeser(int stufeId, VerkaufsStufeAusloeser daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var stufe = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == stufeId, ct);
        if (stufe is null)
            return NotFound();
        var ids = (daten.TextbausteinIds ?? []).Distinct().ToList();
        var gewaehlt = await db.Textbausteine.Where(t => ids.Contains(t.Id) && t.EntferntAm == null).ToListAsync(ct);
        if (gewaehlt.Count != ids.Count)
            return BadRequest("Einen der gewählten Textbausteine gibt es nicht (mehr).");
        foreach (var t in await db.Textbausteine.Where(t => t.VerkaufsStufeId == stufeId).ToListAsync(ct))
            if (!ids.Contains(t.Id))
                t.VerkaufsStufeId = null;
        foreach (var t in gewaehlt)
            t.VerkaufsStufeId = stufeId;
        if (daten.BeiAngebot)
            foreach (var andere in await db.VerkaufsStufen.Where(s => s.BeiAngebot && s.Id != stufeId).ToListAsync(ct))
                andere.BeiAngebot = false;
        stufe.BeiAngebot = daten.BeiAngebot;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>
    /// Was an der Stufe sonst von selbst geschieht (MP 17.12.2026): die Stichwörter im Betreff einer
    /// übernommenen Mail, die eine Chance hierher heben (Bestätigung einer Terminbuchung), und die
    /// Aufgabe, die beim Verkäufer entsteht, sobald eine Chance die Stufe erreicht.
    /// </summary>
    [HttpPut("stufen/{stufeId:int}/automatik")]
    public async Task<IActionResult> StufeAutomatik(int stufeId, VerkaufsStufeAutomatik daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var stufe = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == stufeId, ct);
        if (stufe is null)
            return NotFound();
        if (VerkaufschancenRegeln.AutomatikPruefen(daten.EingangBetreff, daten.AufgabeTitel, daten.AufgabeArt, daten.AufgabeTage) is { } fehler)
            return BadRequest(fehler);
        stufe.EingangBetreff = Leer(daten.EingangBetreff);
        stufe.AufgabeTitel = Leer(daten.AufgabeTitel);
        stufe.AufgabeArt = stufe.AufgabeTitel is null ? null : Leer(daten.AufgabeArt);
        stufe.AufgabeTage = stufe.AufgabeTitel is null ? 0 : daten.AufgabeTage;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPut("stufen/reihenfolge")]
    public async Task<IActionResult> StufenReihenfolge(VerkaufsStufenReihenfolge daten, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var stufen = await db.VerkaufsStufen.ToListAsync(ct);
        var ids = daten.Ids ?? [];
        if (ids.Count != stufen.Count || ids.Distinct().Count() != ids.Count || stufen.Any(s => !ids.Contains(s.Id)))
            return BadRequest("Die Reihenfolge muss alle Stufen genau einmal enthalten.");
        foreach (var s in stufen)
            s.Reihenfolge = ids.IndexOf(s.Id) + 1;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpDelete("stufen/{stufeId:int}")]
    public async Task<IActionResult> StufeLoeschen(int stufeId, CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return Verboten();
        var stufe = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == stufeId, ct);
        if (stufe is null)
            return NotFound();
        if (await db.Verkaufschancen.AnyAsync(c => c.StufeId == stufeId, ct))
            return Conflict("In dieser Stufe stehen oder standen Verkaufschancen — sie lässt sich nur ausblenden, nicht löschen.");
        if (!await db.VerkaufsStufen.AnyAsync(s => s.Id != stufeId && s.Aktiv, ct))
            return BadRequest("Mindestens eine Stufe muss bleiben.");
        db.VerkaufsStufen.Remove(stufe);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // --- Hilfen -----------------------------------------------------------------------

    /// <summary>Stufen in Reihenfolge; gibt es noch keine, entstehen die Standard-Stufen.</summary>
    private async Task<List<VerkaufsStufeEintrag>> StufenAsync(CancellationToken ct)
    {
        if (!await db.VerkaufsStufen.AnyAsync(ct))
        {
            db.VerkaufsStufen.AddRange(VerkaufschancenRegeln.StandardStufen
                .Select((name, i) => new VerkaufsStufe { Name = name, Reihenfolge = i + 1 }));
            await db.SaveChangesAsync(ct);
        }
        var vorlagen = (await db.Textbausteine.AsNoTracking()
                .Where(t => t.VerkaufsStufeId != null && t.EntferntAm == null).OrderBy(t => t.Name)
                .Select(t => new { StufeId = t.VerkaufsStufeId!.Value, Eintrag = new AuswahlEintrag(t.Id, t.Name, t.Aktiv ? null : "deaktiviert") })
                .ToListAsync(ct))
            .ToLookup(t => t.StufeId, t => t.Eintrag);
        return (await db.VerkaufsStufen.AsNoTracking().OrderBy(s => s.Reihenfolge).ThenBy(s => s.Id).ToListAsync(ct))
            .Select(s => new VerkaufsStufeEintrag(s.Id, s.Name, s.Reihenfolge, s.Aktiv, s.BeiAngebot,
                vorlagen[s.Id].ToList() is { Count: > 0 } liste ? liste : null,
                s.EingangBetreff, s.AufgabeTitel, s.AufgabeArt, s.AufgabeTage))
            .ToList();
    }

    /// <summary>
    /// Was der Kunde wann erhalten bzw. angefragt hat (MP 15.12.2026: „Anfrage Testversion, Infomappe
    /// und dann ein Angebot, alles mit Datum“): Website-Anfragen (die der Chance und weitere des
    /// Kunden ab 90 Tage vor ihrem Anlegen), gesendete E-Mails der Chance und Angebote bzw. Aufträge
    /// aus dem Odoo-Import seit dem Anlegen. Das Älteste zuerst.
    /// </summary>
    private async Task<List<ChanceStation>> StationenAsync(int chanceId, int? kundeId, int? anfrageId, DateTime erstelltUtc, CancellationToken ct)
    {
        var stationen = new List<ChanceStation>();
        var anfragenAb = erstelltUtc.AddDays(-90);
        var anfragen = await db.Anfragen.AsNoTracking()
            .Where(a => (anfrageId != null && a.Id == anfrageId) || (kundeId != null && a.KundeId == kundeId && a.EingegangenAm >= anfragenAb))
            .Select(a => new { a.Formular, a.EingegangenAm }).ToListAsync(ct);
        stationen.AddRange(anfragen.Select(a => new ChanceStation(
            DateOnly.FromDateTime(Ortszeit.VonUtc(a.EingegangenAm)), "anfrage", $"Anfrage: {a.Formular}")));

        var mails = await db.Ausgangsmails.AsNoTracking()
            .Where(m => m.VerkaufschanceId == chanceId && m.Status == AusgangsmailStatus.Gesendet)
            .Select(m => new { m.GesendetAm, m.AngelegtAm, m.Betreff, m.TextbausteinId, m.An }).ToListAsync(ct);
        var bausteinIds = mails.Select(m => m.TextbausteinId).OfType<int>().Distinct().ToList();
        var namen = bausteinIds.Count == 0 ? [] : await db.Textbausteine.AsNoTracking()
            .Where(t => bausteinIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
        stationen.AddRange(mails.Select(m => new ChanceStation(
            DateOnly.FromDateTime(Ortszeit.VonUtc(m.GesendetAm ?? m.AngelegtAm)), "mail",
            m.TextbausteinId is { } b && namen.TryGetValue(b, out var name) ? $"{name} gesendet" : $"E-Mail: {m.Betreff}",
            $"an {m.An}")));

        if (kundeId is { } kunde)
        {
            var ab = DateOnly.FromDateTime(erstelltUtc.ToLocalTime());
            var angebote = await db.Abos.AsNoTracking()
                .Where(a => a.KundeId == kunde && a.OdooStatus != null && a.Auftragsdatum != null && a.Auftragsdatum >= ab)
                .Select(a => new { a.Nummer, a.Auftragsdatum, a.OdooStatus }).ToListAsync(ct);
            stationen.AddRange(angebote.Select(a => new ChanceStation(a.Auftragsdatum!.Value, "angebot", a.OdooStatus switch
            {
                "sale" or "done" => $"Auftrag {a.Nummer} bestätigt",
                "cancel" => $"Angebot {a.Nummer} (storniert)",
                _ => $"Angebot {a.Nummer}",
            }, "aus Odoo")));
        }
        // Stufen, eigene Angebote, Termine und Antworten des Kunden — aus dem Verlauf der Chance
        var stufenNamen = await db.VerkaufsStufen.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var ereignisse = await db.VerkaufschanceEreignisse.AsNoTracking().Where(e => e.VerkaufschanceId == chanceId)
            .OrderBy(e => e.Zeitpunkt).ThenBy(e => e.Id)
            .Select(e => new { e.Zeitpunkt, e.Text, e.Art, e.StufeId, e.AngebotId }).ToListAsync(ct);
        foreach (var e in ereignisse)
        {
            var tag = DateOnly.FromDateTime(Ortszeit.VonUtc(e.Zeitpunkt));
            var zeilen = e.Text.Split('\n');
            var stufe = e.StufeId is { } sid && stufenNamen.TryGetValue(sid, out var stufenName) ? stufenName : null;
            var wechsel = zeilen.Length > 1 && zeilen[^1].StartsWith("Stufe: ");
            switch (e.Art)
            {
                case VerkaufschanceEreignisArt.Stufe:
                    stationen.Add(new ChanceStation(tag, "stufe", $"Stufe {stufe ?? "?"}",
                        wechsel ? zeilen[0] : zeilen[0].StartsWith("Stufe: ") ? "von Hand gesetzt" : "beim Anlegen"));
                    break;
                case VerkaufschanceEreignisArt.Angebot:
                    stationen.Add(new ChanceStation(tag, "angebot", zeilen[0], wechsel && stufe is not null ? $"→ Stufe {stufe}" : null, e.AngebotId));
                    break;
                case VerkaufschanceEreignisArt.Bestellung:
                    stationen.Add(new ChanceStation(tag, "bestellung", zeilen[0], null, e.AngebotId));
                    break;
                case VerkaufschanceEreignisArt.Termin:
                    stationen.Add(new ChanceStation(tag, "termin", zeilen[0], wechsel && stufe is not null ? $"→ Stufe {stufe}" : null));
                    break;
                case VerkaufschanceEreignisArt.Antwort:
                    stationen.Add(new ChanceStation(tag, "antwort", zeilen[0]));
                    break;
                default:
                    // Ältere Einträge von vor dem Werdegang: der Stufenwechsel steht nur im Text
                    if (zeilen.FirstOrDefault(z => z.StartsWith("Stufe: ") && z.Contains(" → ")) is { } alt)
                        stationen.Add(new ChanceStation(tag, "stufe", "Stufe " + alt[(alt.IndexOf(" → ") + 3)..].Replace(" (automatisch)", ""),
                            zeilen[0] == alt ? "von Hand gesetzt" : zeilen[0]));
                    break;
            }
        }
        return stationen.OrderBy(s => s.Datum).ToList();
    }

    private async Task<string?> StufenNamePruefenAsync(string? name, int? ausser, CancellationToken ct)
    {
        var text = name?.Trim() ?? "";
        if (text.Length is 0 or > 100)
            return "Die Stufe braucht einen Namen (höchstens 100 Zeichen).";
        return await db.VerkaufsStufen.AnyAsync(s => s.Name == text && s.Id != ausser, ct)
            ? "Eine Stufe mit diesem Namen gibt es schon." : null;
    }

    private Task<List<AuswahlEintrag>> MitarbeiterAsync(CancellationToken ct) =>
        db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv).OrderBy(m => m.Anzeigename)
            .Select(m => new AuswahlEintrag(m.Id, m.Anzeigename, m.Bereich != null ? m.Bereich.Name : null)).ToListAsync(ct);

    private async Task<string> NameAsync(int mitarbeiterId, CancellationToken ct) =>
        await db.Mitarbeiter.Where(m => m.Id == mitarbeiterId).Select(m => m.Anzeigename).FirstOrDefaultAsync(ct) ?? "unbekannt";

    /// <summary>Neuer Kunde bzw. neuer Verkäufer müssen existieren; der bisherige Verkäufer darf bleiben, auch wenn er deaktiviert ist.</summary>
    private async Task<string?> StammdatenPruefenAsync(int? neuerKundeId, int? verkaeuferId, int? bisherVerkaeufer, CancellationToken ct)
    {
        if (neuerKundeId is { } k && !await db.Kunden.AnyAsync(x => x.Id == k, ct))
            return "Der gewählte Kunde existiert nicht mehr.";
        if (verkaeuferId is { } v && v != bisherVerkaeufer && !await db.Mitarbeiter.AnyAsync(m => m.Id == v && m.Aktiv, ct))
            return "Der gewählte Verkäufer existiert nicht oder ist deaktiviert.";
        return null;
    }

    /// <summary>Angebote und Aufträge je Kunde aus dem Odoo-Import — für den Hinweis „in Odoo bestellt“.</summary>
    private async Task<ILookup<int, (string Nummer, DateOnly? Datum, bool Bestaetigt)>> AuftraegeAsync(List<int> kundenIds, CancellationToken ct)
    {
        if (kundenIds.Count == 0)
            return Array.Empty<(int, (string, DateOnly?, bool))>().ToLookup(x => x.Item1, x => x.Item2);
        var roh = await db.Abos.AsNoTracking()
            .Where(a => kundenIds.Contains(a.KundeId) && a.OdooStatus != null)
            .Select(a => new { a.KundeId, a.Nummer, a.Auftragsdatum, a.OdooStatus })
            .ToListAsync(ct);
        return roh.ToLookup(a => a.KundeId, a => (a.Nummer, a.Auftragsdatum, a.OdooStatus is "sale" or "done"));
    }

    private static void Vermerken(Verkaufschance chance, int? ich, string text) =>
        Dienste.VerkaufschancenProtokoll.Vermerken(chance, ich, text);

    private IQueryable<Aktivitaet> AkteEintraege(int chanceId) =>
        db.Aktivitaeten.Where(a => a.VerweisTyp == AktivitaetsVerweisTyp.Verkaufschance && a.VerweisId == chanceId);

    private void AkteEintrag(Verkaufschance chance, int? ich, string betreff, string? inhalt) =>
        Dienste.VerkaufschancenProtokoll.AkteEintrag(db, chance, ich, betreff, inhalt);

    private static string StatusText(VerkaufschanceStatus status) => status switch
    {
        VerkaufschanceStatus.Gewonnen => "gewonnen",
        VerkaufschanceStatus.Verloren => "verloren",
        _ => "offen",
    };

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    private static string? Kuerzen(string? text, int laenge) => text is null || text.Length <= laenge ? text : text[..laenge];
}
