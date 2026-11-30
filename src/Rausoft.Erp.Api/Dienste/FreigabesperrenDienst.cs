using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vorgaenge;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Liest die <see cref="Freigabesperre"/>n der Kunden aus den Vorgängen: offene Schritte mit
/// „Abhaken: Vertrag unterschrieben“ und die Schritte, die auf sie warten. Nichts wird
/// gespeichert — die Sperre ist immer der aktuelle Stand des Vorgangs und fällt weg, sobald
/// <see cref="VertragsUnterschriftDienst"/> den Schritt abhakt.
/// </summary>
public class FreigabesperrenDienst(ErpDbContext db)
{
    public async Task<ILookup<int, Freigabesperre>> FuerKundenAsync(IReadOnlyCollection<int> kundeIds, CancellationToken ct)
    {
        if (kundeIds.Count == 0)
            return Array.Empty<Freigabesperre>().ToLookup(s => s.KundeId);

        var offen = await db.Aufgaben.AsNoTracking()
            .Where(a => a.VorgangId != null && a.AutoAbhaken == AutoAbhaken.VertragUnterschrieben
                        && a.Status != AufgabenStatus.Erledigt && a.Status != AufgabenStatus.Entfallen
                        && kundeIds.Contains(a.Vorgang!.KundeId))
            .OrderBy(a => a.VorgangId).ThenBy(a => a.Reihenfolge)
            .Select(a => new
            {
                a.Id, VorgangId = a.VorgangId!.Value, Vorgang = a.Vorgang!.Titel, a.Vorgang.KundeId, a.Titel,
                Vertragsnummer = a.Vertrag != null ? a.Vertrag.Vertragsnummer : null,
            })
            .ToListAsync(ct);
        if (offen.Count == 0)
            return Array.Empty<Freigabesperre>().ToLookup(s => s.KundeId);

        var ids = offen.Select(o => o.Id).ToList();
        var wartende = (await db.Aufgaben.AsNoTracking()
                .Where(a => a.WartetAufId != null && ids.Contains(a.WartetAufId.Value)
                            && a.Status != AufgabenStatus.Erledigt && a.Status != AufgabenStatus.Entfallen)
                .OrderBy(a => a.Reihenfolge)
                .Select(a => new { WartetAufId = a.WartetAufId!.Value, a.Titel })
                .ToListAsync(ct))
            .ToLookup(a => a.WartetAufId, a => a.Titel);

        return offen
            .Select(o => new Freigabesperre(o.KundeId, o.VorgangId, o.Vorgang, o.Titel, wartende[o.Id].ToList(), o.Vertragsnummer))
            .ToLookup(s => s.KundeId);
    }

    /// <summary>Die Sperren als Hinweistexte je Kunde — für Listen, die Hinweise nur als Text führen (Aufgaben, Outlook).</summary>
    public async Task<ILookup<int, string>> TexteAsync(IReadOnlyCollection<int> kundeIds, CancellationToken ct) =>
        (await FuerKundenAsync(kundeIds, ct)).SelectMany(g => g).ToLookup(s => s.KundeId, s => $"🔒 {s.Text}");
}
