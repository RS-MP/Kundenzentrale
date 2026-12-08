namespace Rausoft.Erp.Domain.Customers;

/// <summary>
/// Regeln des Odoo-Imports dafür, welcher Odoo-Kontakt ein eigener Kunde ist und wer die
/// Kundennummer bekommt, wenn sie in Odoo an mehreren Firmen steht (Befund 08.12.2026).
/// - Odoo meldet seit 2026 auch Rechnungsadressen und Ansprechpartner als „Unternehmen“,
///   sobald sie eine USt-ID tragen. Hängen sie unter einer Firma und führen keine eigene
///   Kundennummer, gehören sie zu deren Kunden — sie werden Adresse bzw. Ansprechpartner
///   statt eines zweiten Kunden mit Nummer „12345-61530“.
/// - Eine Tochterfirma mit eigener Kundennummer bleibt ein eigener Kunde.
/// - Steht eine Kundennummer in Odoo an mehreren eigenständigen Firmen, bekommt eine die
///   Nummer ohne Anhang: eine in Odoo aktive vor einer archivierten, sonst wer sie schon hat.
/// </summary>
public static class OdooKundenRegeln
{
    /// <summary>Anfang der Notiz an einem Kunden, den der Import als Unterkontakt ins Archiv gelegt hat.</summary>
    public const string NotizKeinEigenerKunde = "Kein eigener Kunde: ";

    /// <summary>
    /// Gehört ein als Unternehmen gemeldeter Kontakt zu dem Kunden, unter dem er in Odoo hängt?
    /// Ja, wenn er keine eigene Kundennummer führt — keine oder dieselbe wie die Firma darüber.
    /// </summary>
    public static bool IstUnterkontakt(int? elternId, string? kundenNr, string? kundenNrEltern) =>
        elternId is not null
        && (string.IsNullOrWhiteSpace(kundenNr)
            || string.Equals(kundenNr.Trim(), kundenNrEltern?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Wer bekommt eine in Odoo mehrfach vergebene Kundennummer ohne Anhang? Eine in Odoo
    /// aktive Firma vor einer archivierten; unter gleichen bleibt es bei der, die die Nummer
    /// in der Kundenzentrale schon trägt, sonst gewinnt der ältere Odoo-Kontakt.
    /// </summary>
    public static int Inhaber(IReadOnlyCollection<OdooNummernTraeger> traeger)
    {
        if (traeger.Count == 0)
            throw new ArgumentException("Ohne Firma gibt es keinen Inhaber.", nameof(traeger));
        var kandidaten = traeger.Any(t => t.Aktiv) ? traeger.Where(t => t.Aktiv) : traeger;
        return kandidaten.OrderByDescending(t => t.HaeltNummer).ThenBy(t => t.OdooId).First().OdooId;
    }

    /// <summary>Wie eine Unteradresse in der Notiz und im Bericht heißt (Odoo-Feld <c>type</c>).</summary>
    public static string ArtText(string? odooTyp) => odooTyp switch
    {
        "invoice" => "Rechnungsadresse",
        "delivery" => "Lieferadresse",
        "contact" => "Ansprechpartner",
        _ => "weitere Adresse",
    };

    /// <summary>Notiz am Kunden, der in Wahrheit ein Unterkontakt ist und deshalb ins Archiv geht.</summary>
    public static string NotizText(string? odooTyp, string besitzerNummer, string besitzerName, DateOnly am) =>
        $"{NotizKeinEigenerKunde}in Odoo {ArtText(odooTyp)} von {besitzerNummer} {besitzerName}. " +
        $"Vom Odoo-Import am {am:dd.MM.yyyy} ins Archiv gelegt.";

    /// <summary>Hat der Import diesen Kunden schon als Unterkontakt ins Archiv gelegt?</summary>
    public static bool IstAufgeraeumt(DateTime? archiviertAm, string? notiz) =>
        archiviertAm is not null && notiz is not null && notiz.StartsWith(NotizKeinEigenerKunde, StringComparison.Ordinal);

    /// <summary>
    /// Text in der Akte zu einer Nummer mit Anhang: sagt, mit wem die Nummer in Odoo doppelt
    /// ist — damit niemand den Anhang für eine zweite Kundennummer hält.
    /// </summary>
    public static (string Kurz, string Lang) DoppeltHinweis(string basis, string? andereFirma, bool andereInaktiv)
    {
        var kurz = andereFirma is null
            ? "in Odoo doppelt vergeben"
            : $"in Odoo doppelt vergeben (auch bei {andereFirma}{(andereInaktiv ? ", dort archiviert" : "")})";
        var lang = $"Die Kundennummer {basis} steht in Odoo an mehr als einer Firma. Der Anhang ist die Nummer des " +
                   "Odoo-Kontakts, keine zweite Kundennummer. Sobald die Nummer in Odoo nur noch an einer Firma steht, " +
                   "übernimmt der nächste Odoo-Import sie ohne Anhang.";
        return (kurz, lang);
    }
}

/// <summary>Eine Odoo-Firma, die eine mehrfach vergebene Kundennummer führt.</summary>
/// <param name="Aktiv">In Odoo nicht archiviert.</param>
/// <param name="HaeltNummer">Trägt die Nummer in der Kundenzentrale schon ohne Anhang.</param>
public readonly record struct OdooNummernTraeger(int OdooId, bool Aktiv, bool HaeltNummer);
