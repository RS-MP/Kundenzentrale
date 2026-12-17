using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Produktkatalog (ANFORDERUNGEN.md, „Produktkatalog“): liefert die aktuelle Preisliste, mit der
/// <see cref="Angebotskatalog"/> die Positionen eines Angebots rechnet. Der Katalog enthält alle
/// Preise, auch die internen (World-Check) — deshalb nur Vertrieb, Admin und Compliance, dieselben
/// Rollen wie bei der internen Preisliste im Wiki.
/// </summary>
[ApiController]
[Route("api/katalog")]
[Authorize]
public class KatalogController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptionen = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Für den Menüpunkt: verrät nur Ja/Nein für den Fragenden selbst.</summary>
    [HttpGet("/api/katalog-zugang")]
    public async Task<ActionResult<KatalogZugang>> Zugang(CancellationToken ct) => Ok(new KatalogZugang(await DarfAsync(ct)));

    [HttpGet]
    public async Task<ActionResult<KatalogAnsicht>> Katalog(CancellationToken ct)
    {
        if (!await DarfAsync(ct))
            return StatusCode(StatusCodes.Status403Forbidden, "Den Produktkatalog sehen Vertrieb, Admin und Compliance.");

        return Ok(new KatalogAnsicht(await AktuellePreislisteAsync(db, ct)));
    }

    /// <summary>Die zuletzt importierte Preisliste, ungefiltert; <c>null</c>, wenn keine da oder sie nicht lesbar ist.</summary>
    internal static async Task<PreislisteDaten?> AktuellePreislisteAsync(ErpDbContext db, CancellationToken ct)
    {
        var aktuelle = await db.PreislistenVersionen.AsNoTracking()
            .OrderByDescending(p => p.Version).Select(p => p.Daten).FirstOrDefaultAsync(ct);
        if (aktuelle is null)
            return null;
        try
        {
            return JsonSerializer.Deserialize<PreislisteDaten>(aktuelle, JsonOptionen);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private Task<bool> DarfAsync(CancellationToken ct) =>
        angemeldet.HatRolleAsync(MitarbeiterRolle.Vertrieb | MitarbeiterRolle.Admin | MitarbeiterRolle.Compliance, ct);
}
