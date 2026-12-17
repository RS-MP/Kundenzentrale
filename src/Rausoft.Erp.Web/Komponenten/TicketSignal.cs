namespace Rausoft.Erp.Web.Komponenten;

/// <summary>
/// Signal „an den Tickets hat sich etwas geändert" (abgerufen, geöffnet, beantwortet, zugewiesen) —
/// die Navigation lädt daraufhin das Abzeichen an „Tickets" neu.
/// </summary>
public static class TicketSignal
{
    public static event Action? Geaendert;

    public static void Melden() => Geaendert?.Invoke();
}
