namespace Rausoft.Erp.Dtos;

/// <summary>
/// Ansicht der Kundenakte je Benutzer (Entscheidung MP 03.12.2026): Blöcke zuklappen und in
/// ihrer Spalte umsortieren. Warnungen und „Lage“ stehen fest oben und gehören nicht dazu —
/// sonst schöbe ein Bereich die Sicht auf die anderen weg. Reine Regel, ohne Oberfläche prüfbar.
/// </summary>
public static class AkteAnsicht
{
    public static readonly IReadOnlyList<string> Links = ["offen", "verlauf"];
    public static readonly IReadOnlyList<string> Rechts = ["abo", "vertraege", "ansprechpartner", "stammdaten", "merkmale"];

    /// <summary>Ohne eigene Einstellung zugeklappt — wie bisher.</summary>
    public static readonly IReadOnlyList<string> StandardZu = ["stammdaten", "merkmale"];

    public sealed record Stand(List<string> Links, List<string> Rechts, List<string> Zu);

    public static Stand Standard => new([.. Links], [.. Rechts], [.. StandardZu]);

    /// <summary>
    /// Macht aus einer gespeicherten oder eingesandten Ansicht eine gültige: Unbekanntes und
    /// Doppeltes fällt weg, Fehlendes (z. B. ein später hinzugekommener Block) kommt ans Ende.
    /// </summary>
    public static Stand Bereinigen(IEnumerable<string>? links, IEnumerable<string>? rechts, IEnumerable<string>? zu) =>
        new(Reihenfolge(links, Links), Reihenfolge(rechts, Rechts),
            (zu ?? StandardZu).Where(z => Links.Contains(z) || Rechts.Contains(z)).Distinct().ToList());

    private static List<string> Reihenfolge(IEnumerable<string>? gewuenscht, IReadOnlyList<string> erlaubt)
    {
        var liste = (gewuenscht ?? []).Where(erlaubt.Contains).Distinct().ToList();
        liste.AddRange(erlaubt.Where(e => !liste.Contains(e)));
        return liste;
    }

    /// <summary>Speicherform: „links|rechts|zu“, je kommagetrennt — kurz genug für eine Spalte.</summary>
    public static string AlsText(Stand stand) =>
        string.Join('|', string.Join(',', stand.Links), string.Join(',', stand.Rechts), string.Join(',', stand.Zu));

    public static Stand AusText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Standard;
        var teile = text.Split('|');
        static string[] Liste(string teil) => teil.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return teile.Length == 3 ? Bereinigen(Liste(teile[0]), Liste(teile[1]), Liste(teile[2])) : Standard;
    }
}
