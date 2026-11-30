namespace Rausoft.Erp.Domain.Vorgaenge;

/// <summary>
/// Sperre am Kunden, solange ein unterschriebener Vertrag fehlt (MP 27.11.2026: „so dass jeder
/// sieht, dass hier noch keine WC-Daten freigeschaltet werden dürfen“). Sie entsteht nicht von
/// Hand, sondern aus dem Vorgang: Jeder offene Schritt mit „Abhaken: Vertrag unterschrieben“
/// ist eine Sperre für alles, was auf ihn wartet. Sie steht als Hinweis für alle am Kunden und
/// als Abzeichen in der Kundenliste — und verschwindet von selbst, sobald die unterschriebene
/// Fassung vorliegt (<see cref="Contracts.VertragsUnterschrift"/>). Entfernen lässt sie sich nicht.
/// </summary>
/// <param name="Schritt">Der offene Schritt, der auf die Unterschrift wartet.</param>
/// <param name="Gesperrt">Titel der Schritte, die erst danach erlaubt sind (z. B. „World-Check-Daten freischalten“).</param>
/// <param name="Vertragsnummer">Leer, solange dem Schritt noch kein Vertrag zugeordnet ist.</param>
public sealed record Freigabesperre(
    int KundeId, int VorgangId, string Vorgang, string Schritt, IReadOnlyList<string> Gesperrt, string? Vertragsnummer)
{
    /// <summary>Der Hinweis in einem Satz: erst was nicht erlaubt ist, dann warum.</summary>
    public string Text
    {
        get
        {
            var was = Gesperrt.Count > 0
                ? $"Noch nicht erlaubt: {string.Join(", ", Gesperrt.Select(t => $"„{t}“"))}"
                : $"Noch offen: „{Schritt}“";
            var warum = Vertragsnummer is not null
                ? $"der unterschriebene Vertrag {Vertragsnummer} liegt noch nicht vor"
                : "der unterschriebene Vertrag liegt noch nicht vor (am Vorgang ist noch kein Vertrag zugeordnet)";
            return $"{was} — {warum}.";
        }
    }

    /// <summary>Kurzform für das Abzeichen in Listen.</summary>
    public string Kurz => Gesperrt.Count switch
    {
        0 => "Unterschrift fehlt",
        1 => $"Gesperrt: {Gesperrt[0]}",
        _ => $"Gesperrt: {Gesperrt[0]} +{Gesperrt.Count - 1}",
    };

    /// <summary>Abzeichen für einen Kunden mit einer oder mehreren Sperren; leer ohne Sperre.</summary>
    public static string? Abzeichen(IReadOnlyCollection<Freigabesperre> sperren) => sperren.Count switch
    {
        0 => null,
        1 => sperren.First().Kurz,
        _ => $"{sperren.First().Kurz} · {sperren.Count} Sperren",
    };
}
