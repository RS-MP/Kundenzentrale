using System.Text.RegularExpressions;

namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// Kasten „Status“ der Kundenakte (MP 02.12.2026): Statusänderungen stehen nicht mehr zwischen
/// Gesprächen und Mails im Verlauf, sondern für sich — je Vorgang (Abo, Verkauf, Rechnung,
/// Vertrag) eine Zeile mit dem aktuellen Stand, die einzelnen Schritte zum Aufklappen.
/// Reine Auswertung der Verlaufseinträge beim Lesen; gespeichert wird dafür nichts.
/// </summary>
public static class AkteStatus
{
    /// <param name="Schluessel">Vorgang, zu dem der Schritt gehört (Abo-Kette, Verkauf, Vertrag …).</param>
    /// <param name="Name">Anzeigename des Vorgangs, z. B. „Verkauf S01194“.</param>
    public sealed record Schritt(int Id, DateTime Zeitpunkt, string Text, string? Wer, AktivitaetsTyp Typ, string Schluessel, string Name);

    /// <param name="Stand">Der jüngste Schritt in Kurzform.</param>
    /// <param name="Offen">Es wartet noch etwas: Angebot ohne Antwort, Rechnung nicht bezahlt.</param>
    /// <param name="Schritte">Neueste zuerst.</param>
    public sealed record Vorgang(string Schluessel, string Name, string Stand, DateTime Zeitpunkt, bool Offen, IReadOnlyList<Schritt> Schritte);

    /// <summary>Fasst die Schritte je Vorgang zusammen; Offenes zuerst, dann das Jüngste.</summary>
    public static IReadOnlyList<Vorgang> Bilden(IEnumerable<Schritt> schritte) =>
        schritte.GroupBy(s => s.Schluessel)
            .Select(g =>
            {
                var liste = g.OrderByDescending(s => s.Zeitpunkt).ThenByDescending(s => s.Id).ToList();
                var neuester = liste[0];
                return new Vorgang(g.Key, neuester.Name, Kurz(neuester.Text, neuester.Name), neuester.Zeitpunkt,
                    IstOffen(neuester.Text, neuester.Typ), liste);
            })
            .OrderByDescending(v => v.Offen)
            .ThenByDescending(v => v.Zeitpunkt)
            .ToList();

    // „Status: Angebot → Angebot gesendet“: entscheidend ist, wohin es ging
    private static readonly Regex StatusWechsel = new(@"→\s*(?<neu>[^→]+)$", RegexOptions.Compiled);
    private static readonly Regex AngebotOffen = new(
        @"^(Angebot\s+(gesendet|angelegt)|Erneuerungsangebot\b.*\berstellt|Upsell-Angebot\b.*\berstellt|Angebot(\s+gesendet)?|Quotation(\s+Sent)?)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Wartet nach diesem Schritt noch etwas? Ein Angebot, das angelegt oder gesendet ist, wartet
    /// auf den Kunden; eine gestellte Rechnung auf die Zahlung. Bestätigt, bezahlt und storniert
    /// sind erledigt. Vertragsschritte entscheidet der Aufrufer am Vertragsstatus.
    /// </summary>
    public static bool IstOffen(string text, AktivitaetsTyp typ)
    {
        var kern = text.Trim().TrimEnd('.');
        if (StatusWechsel.Match(kern) is { Success: true } wechsel)
            kern = wechsel.Groups["neu"].Value.Trim();
        return typ switch
        {
            AktivitaetsTyp.Rechnung => kern.StartsWith("Rechnung gestellt", StringComparison.OrdinalIgnoreCase),
            AktivitaetsTyp.Angebot => AngebotOffen.IsMatch(kern),
            _ => false,
        };
    }

    /// <summary>Der Name des Vorgangs steht schon vorn in der Zeile — im Stand nicht wiederholen („Vertrag V00001: Entwurf → Aktiv“).</summary>
    public static string Kurz(string text, string name)
    {
        var kurz = text.Trim();
        if (name.Length > 0 && kurz.StartsWith(name, StringComparison.OrdinalIgnoreCase) && kurz.Length > name.Length)
            kurz = kurz[name.Length..].TrimStart(' ', ':', '–', '—', '-').Trim();
        return kurz.Length == 0 ? text.Trim() : kurz;
    }
}
