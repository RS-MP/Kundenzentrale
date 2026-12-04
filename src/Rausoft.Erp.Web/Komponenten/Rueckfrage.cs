namespace Rausoft.Erp.Web.Komponenten;

/// <summary>
/// Rückfrage vor einem Schritt, der sich nicht zurücknehmen lässt — als Fenster in der Seite
/// statt als Dialog des Browsers (MP 03.12.2026). Der Browser-Dialog sieht nicht nach der
/// Kundenzentrale aus, beschriftet den Schritt nur mit „OK“ und lässt sich in einem
/// Prüflauf im Testsystem nicht bestätigen. Das Fenster dazu ist <c>RueckfrageFenster</c>
/// im Layout; ohne es wird jede Rückfrage verneint.
/// </summary>
public static class Rueckfrage
{
    /// <param name="Bestaetigen">Beschriftung des Knopfes, der den Schritt ausführt.</param>
    public sealed record Anfrage(string Text, string Bestaetigen, TaskCompletionSource<bool> Antwort);

    public static event Action<Anfrage>? Gestellt;

    /// <summary>Stellt die Rückfrage; true nur nach dem Klick auf den Bestätigen-Knopf.</summary>
    /// <param name="text">Die Frage; eine Leerzeile trennt Absätze.</param>
    /// <param name="bestaetigen">Der Schritt beim Namen („Aufgabe löschen“), nicht „OK“ oder „Ja“.</param>
    public static Task<bool> FragenAsync(string text, string bestaetigen)
    {
        // Niemand kann die Frage zeigen: lieber nichts tun als ungefragt ausführen
        if (Gestellt is not { } zeigen)
            return Task.FromResult(false);
        var anfrage = new Anfrage(text, bestaetigen, new TaskCompletionSource<bool>());
        zeigen(anfrage);
        return anfrage.Antwort.Task;
    }
}
