using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Zahlungen;

/// <summary>
/// Zahler, dessen Eingänge nie zu einer Rechnung gehören (MP 27.11.2026: „Bei den positiven
/// Eingängen kann z. B. auch eine Krankenkasse dabei sein … dazu wird es ja nie eine Rechnung
/// geben“). Seine Eingänge werden beim Einlesen gleich ausgeblendet, und der Verwendungszweck
/// wird nicht gespeichert — bei einer Erstattung der Krankenkasse steht dort oft der Name eines
/// Mitarbeiters, und der gehört nicht in die Kundenzentrale.
/// </summary>
public class AusgeblendeterZahler
{
    public int Id { get; set; }

    /// <summary>Name ohne Leer- und Sonderzeichen, groß (<see cref="ZahlerRegeln.Schluessel"/>) — eindeutig.</summary>
    public required string Schluessel { get; set; }

    /// <summary>Name, wie er im Kontoauszug stand — für die Anzeige.</summary>
    public required string Name { get; set; }

    public DateTime ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }
    public Mitarbeiter? ErstelltVon { get; set; }
}

/// <summary>Regeln zu „Diesen Zahler immer ausblenden“ — ohne Datenbank prüfbar.</summary>
public static class ZahlerRegeln
{
    /// <summary>Steht anstelle des Verwendungszwecks, wenn er bewusst nicht gespeichert wurde.</summary>
    public const string OhneVerwendungszweck = "(nicht gespeichert — dieser Zahler wird immer ausgeblendet)";

    public const string HinweisRegel = "Dieser Zahler wird immer ausgeblendet (Regel auf der Seite „Zahlungen“).";

    /// <summary>
    /// Banken schreiben denselben Namen mal groß, mal mit anderen Leerzeichen oder Satzzeichen:
    /// verglichen werden nur Buchstaben und Ziffern. Leer = kein verwertbarer Name.
    /// </summary>
    public static string Schluessel(string? zahler) =>
        new((zahler ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Lässt sich für diesen Eingang eine Regel anlegen? Sonst der Grund.</summary>
    /// <param name="mitRechnung">Eingänge dieses Zahlers, die einer Rechnung zugeordnet oder gebucht sind.</param>
    public static string? AnlegenFehler(string? zahler, int mitRechnung)
    {
        if (Schluessel(zahler).Length < 3)
            return "Dieser Eingang nennt keinen Zahler — eine Regel braucht einen Namen. Bitte nur diesen Eingang ausblenden.";
        // Wer schon Rechnungen bezahlt hat, ist ein Kunde: Seine Eingänge dürfen nicht pauschal verschwinden
        return mitRechnung > 0
            ? $"Von „{zahler!.Trim()}“ gibt es {mitRechnung} Eingang/Eingänge zu einer Rechnung — das ist ein Kunde. Bitte nur diesen einen Eingang ausblenden."
            : null;
    }
}
