using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Einrichtung der Kundennummern-Vergabe — nur für Admins. Das Vergeben selbst geschieht
/// in der Kundenakte (<see cref="KundenController.KundennummerVergeben"/>).
/// </summary>
[ApiController]
[Route("api/kundennummern")]
[Authorize(Policy = "Admin")]
public class KundennummernController(KundennummerDienst dienst, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    [HttpGet]
    public Task<KundennummernStand> Stand(CancellationToken ct) => dienst.StandAsync(ct);

    /// <summary>Nächste Kundennummer eintragen — die Übernahme der Zählung aus dem alten CRM.</summary>
    [HttpPut("start")]
    public async Task<ActionResult<KundennummernStand>> Start(KundennummernStart daten, CancellationToken ct)
    {
        if (await dienst.EinrichtenAsync(daten.NaechsteNummer, ct) is { } fehler)
            return BadRequest(fehler);
        return await dienst.StandAsync(ct);
    }

    /// <summary>Alle hier vergebenen Nummern, die noch nicht in Odoo stehen, nachtragen.</summary>
    [HttpPost("odoo-nachtragen")]
    public async Task<KundennummernNachtrag> Nachtragen(CancellationToken ct) =>
        await dienst.OffeneUebertragenAsync(await angemeldet.IdAsync(ct), ct);
}
