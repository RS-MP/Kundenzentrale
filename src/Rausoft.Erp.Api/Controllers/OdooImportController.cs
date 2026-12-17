using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>Manueller Odoo-Import aus der Administration (nur Admins).</summary>
[ApiController]
[Route("api/odoo-import")]
[Authorize(Policy = "Admin")]
public class OdooImportController(OdooImportDienst dienst, ChatterImportDienst chatter, ErpDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<OdooImportStatus> Status(CancellationToken ct) => StatusErmitteln(ct);

    // --- Chatter → Kunden-Timeline (Testbetrieb: manuell) -----------------------

    [HttpGet("chatter")]
    public ChatterImportStatus ChatterStatus() => ChatterStatusErmitteln();

    [HttpPost("chatter/start")]
    public ActionResult<ChatterImportStatus> ChatterStarten(ChatterImportStart start)
    {
        if (start.Modus is not (ChatterImportDienst.ModusAnalyse or ChatterImportDienst.ModusDryRun
            or ChatterImportDienst.ModusImport or ChatterImportDienst.ModusAnfragen
            or ChatterImportDienst.ModusAnfragenProbe or ChatterImportDienst.ModusAnfragenImport
            or ChatterImportDienst.ModusMahn or ChatterImportDienst.ModusKontakteProbe
            or ChatterImportDienst.ModusProdukte
            or ChatterImportDienst.ModusChancenProbe or ChatterImportDienst.ModusChancenImport))
            return BadRequest("Unbekannter Modus.");
        if (start.Modus == ChatterImportDienst.ModusAnalyse && string.IsNullOrWhiteSpace(start.Kunde))
            return BadRequest("Für die Analyse bitte einen Kunden angeben (KundenNr oder Odoo-ID); " +
                              "der Gesamtüberblick läuft über das Konsolen-Tool.");
        // Auswertung und Übernahme der Website-Anfragen laufen immer über alle Verkaufschancen
        var kunde = start.Modus is ChatterImportDienst.ModusAnfragen or ChatterImportDienst.ModusAnfragenProbe
            or ChatterImportDienst.ModusAnfragenImport or ChatterImportDienst.ModusMahn
            or ChatterImportDienst.ModusKontakteProbe or ChatterImportDienst.ModusProdukte
            or ChatterImportDienst.ModusChancenProbe or ChatterImportDienst.ModusChancenImport ? null : start.Kunde;
        if (!chatter.Starten(start.Modus, kunde, start.AnhaengeLaden))
            return BadRequest("Es läuft bereits ein Chatter-Lauf.");
        return Ok(ChatterStatusErmitteln());
    }

    private ChatterImportStatus ChatterStatusErmitteln() => new(
        chatter.Laeuft, chatter.Modus, chatter.Kunde, chatter.GestartetAm, chatter.BeendetAm,
        chatter.Fehler, chatter.Bericht);

    [HttpPost("start")]
    public async Task<ActionResult<OdooImportStatus>> Starten(CancellationToken ct)
    {
        if (!dienst.Starten())
            return BadRequest("Es läuft bereits ein Import.");
        return Ok(await StatusErmitteln(ct));
    }

    private async Task<OdooImportStatus> StatusErmitteln(CancellationToken ct) => new(
        dienst.Laeuft,
        dienst.GestartetAm,
        dienst.BeendetAm,
        dienst.Fehler,
        (await db.Einstellungen.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Schluessel == EinstellungsSchluessel.OdooLetzterImport, ct))?.Wert ?? "");
}
