namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// Welcher Bereich steht für eine Aufgabe des Hauses (Vertrieb, Buchhaltung)? Bereiche sind
/// frei benannt — maßgeblich ist deshalb, wo die Mitarbeiter mit der passenden Rolle sitzen;
/// erst wenn das nichts ergibt, zählt der Name. Für die „Lage“ der Kundenakte: Das offene
/// Angebot gehört in die Zeile des Vertriebs, die überfällige Rechnung in die der Buchhaltung.
/// </summary>
public static class BereichsAufgabe
{
    /// <param name="Rollen">Rollen der aktiven Mitarbeiter des Bereichs.</param>
    public sealed record Bereichsstand(string Name, IReadOnlyCollection<MitarbeiterRolle> Rollen);

    public static string? Fuer(MitarbeiterRolle rolle, IEnumerable<Bereichsstand> bereiche, params string[] namensteile)
    {
        var liste = bereiche.ToList();
        var nachRolle = liste
            .Select(b => (b.Name, Anzahl: b.Rollen.Count(r => (r & rolle) != 0)))
            .Where(b => b.Anzahl > 0)
            .OrderByDescending(b => b.Anzahl).ThenBy(b => b.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // Eindeutig nach Rolle; bei Gleichstand entscheidet der Name, wenn er passt
        if (nachRolle.Count > 0 && (nachRolle.Count == 1 || nachRolle[0].Anzahl > nachRolle[1].Anzahl))
            return nachRolle[0].Name;
        var kandidaten = nachRolle.Count > 0 ? nachRolle.Where(b => b.Anzahl == nachRolle[0].Anzahl).Select(b => b.Name).ToList() : liste.Select(b => b.Name).ToList();
        return kandidaten.FirstOrDefault(n => namensteile.Any(t => n.Contains(t, StringComparison.CurrentCultureIgnoreCase)))
               ?? (nachRolle.Count > 0 ? nachRolle[0].Name : null);
    }
}
