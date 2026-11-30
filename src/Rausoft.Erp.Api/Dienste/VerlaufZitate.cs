using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Mail-Wechsel in der Kundenakte (<see cref="MailZitat"/>): bestimmt beim Lesen, welchen
/// zitierten Verlauf die Akte einklappen darf und welche Mails zu einer Unterhaltung gehören.
/// Gespeichert wird nichts — jede Mail bleibt vollständig und für sich.
/// </summary>
public static class VerlaufZitate
{
    /// <summary>Obergrenzen der Vergleichsbasis (jüngste zuerst); was nicht mehr hineinpasst, bleibt in der Anzeige einfach offen und für sich.</summary>
    private const int MaxEintraege = 2000;
    private const int MaxZeichen = 4_000_000;

    /// <param name="Zitate">Je Mail-Id die Zerlegung in neuen und zitierten Teil — nur wenn das Zitat schon in einem früheren Eintrag steht.</param>
    /// <param name="Unterhaltungen">Je Mail-Id die Unterhaltung — nur für Mails, die nicht für sich allein stehen.</param>
    public record Ergebnis(Dictionary<int, VerlaufZitat> Zitate, Dictionary<int, VerlaufUnterhaltung> Unterhaltungen);

    /// <summary>
    /// Wertet die angezeigten Mails gegen alle E-Mails und Notizen des Kunden aus —
    /// unabhängig von Zeitraum und Filtern der Akte.
    /// </summary>
    public static async Task<Ergebnis> BerechnenAsync(ErpDbContext db, int kundeId, IReadOnlyCollection<int> mailIds, CancellationToken ct)
    {
        var ergebnis = new Ergebnis([], []);
        if (mailIds.Count == 0)
            return ergebnis;

        var eintraege = await db.Aktivitaeten.AsNoTracking()
            .Where(a => a.KundeId == kundeId
                        && (a.Typ == AktivitaetsTyp.EMail || (a.Typ == AktivitaetsTyp.Notiz && a.Inhalt != null)))
            .OrderByDescending(a => a.Zeitpunkt)
            .Take(MaxEintraege)
            .Select(a => new MailZitat.Mail(a.Id, a.Zeitpunkt, a.Inhalt, a.Betreff,
                a.Typ == AktivitaetsTyp.EMail && a.Stufe == AktivitaetsStufe.Wesentlich))
            .ToListAsync(ct);
        var zeichen = 0L;
        var bestand = new MailZitat.Bestand(eintraege.TakeWhile(e => (zeichen += e.Inhalt?.Length ?? 0) <= MaxZeichen));

        foreach (var id in mailIds)
        {
            if (bestand.Zerlegen(id) is { } z)
                ergebnis.Zitate[id] = new VerlaufZitat(z.Ab, z.FruehereMails, z.NurHier);
            if (bestand.UnterhaltungVon(id) is { } u)
                ergebnis.Unterhaltungen[id] = new VerlaufUnterhaltung(u.Id, u.Thema, u.Mails);
        }
        return ergebnis;
    }
}
