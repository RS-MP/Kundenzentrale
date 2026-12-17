using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Systemeinstellungen (z. B. Ablage-Verzeichnisse) — nur für Admins.
/// Änderungen landen automatisch im Audit-Log.
/// </summary>
[ApiController]
[Route("api/einstellungen")]
[Authorize(Policy = "Admin")]
public class EinstellungenController(ErpDbContext db, Dienste.InstanzOptionen instanz) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<EinstellungEintrag>>> Liste(CancellationToken ct)
    {
        var einstellungen = await db.Einstellungen
            .AsNoTracking()
            .OrderBy(e => e.Schluessel)
            .Select(e => new EinstellungEintrag(e.Schluessel, e.Wert, e.Beschreibung))
            .ToListAsync(ct);
        return Ok(einstellungen);
    }

    [HttpPut("{schluessel}")]
    public async Task<IActionResult> Aendern(string schluessel, EinstellungAenderung aenderung, CancellationToken ct)
    {
        var einstellung = await db.Einstellungen.FirstOrDefaultAsync(e => e.Schluessel == schluessel, ct);
        if (einstellung is null)
            return NotFound();

        // Die Odoo-Testdatenbank wird als ganzer Satz gepflegt und geprüft (nie die Produktiv-Datenbank,
        // nur https) — nicht einzeln über diesen allgemeinen Weg
        if (schluessel.StartsWith(Rausoft.Erp.Domain.Shared.EinstellungsSchluessel.OdooTestPraefix, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Diese Einstellung wird unter Administration → Odoo-Testdatenbank gepflegt.");

        // Das Ticket-Postfach wird als Ganzes gepflegt und geprüft (Servernamen, gesäuberte Signatur)
        if (schluessel.StartsWith(Rausoft.Erp.Domain.Shared.EinstellungsSchluessel.TicketsPraefix, StringComparison.OrdinalIgnoreCase))
            return BadRequest("Diese Einstellung wird unter Administration → Ticket-Postfach gepflegt.");

        var wert = aenderung.Wert.Trim();
        // Zu diesen Zielen gehen API-Key bzw. Bearer-Token — nur über https (SICHERHEIT.md N5)
        if (schluessel is Rausoft.Erp.Domain.Shared.EinstellungsSchluessel.OdooUrl
                or Rausoft.Erp.Domain.Shared.EinstellungsSchluessel.ServicePortalUrl
            && wert.Length > 0
            && !(Uri.TryCreate(wert, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
            return BadRequest("Die Adresse muss eine vollständige https://-URL sein (Zugangsdaten gehen an dieses Ziel).");

        // Testsystem: Ablagen nur unterhalb der Test-Ablage — nie das Kunden Archiv
        if (instanz.Testsystem && wert.Length > 0
            && Rausoft.Erp.Domain.Shared.TestsystemSchutz.IstPfadEinstellung(schluessel)
            && !Rausoft.Erp.Domain.Shared.TestsystemSchutz.LiegtUnter(wert, instanz.AblageWurzel))
            return BadRequest($"Testsystem: Der Pfad muss unterhalb von {instanz.AblageWurzel} liegen.");

        einstellung.Wert = wert;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
