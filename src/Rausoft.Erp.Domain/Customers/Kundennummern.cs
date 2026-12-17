using System.Globalization;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Customers;

/// <summary>
/// Regeln der Kundennummern-Vergabe (Entscheidung MP 30.11.2026): Die Kundenzentrale
/// übernimmt die fortlaufende Nummer aus dem alten CRM und trägt sie in Odoo zurück
/// (Feld <c>x_studio_kundenr</c>), solange Odoo noch läuft.
/// - Kunden, die ohne KundenNr aus Odoo kamen, tragen die Odoo-ID als vorläufige Nummer.
///   Eine echte Nummer bekommen sie auf Knopfdruck in der Akte.
/// - Vergeben wird erst, wenn ein Admin die nächste Nummer eingetragen hat — vorher weiß
///   die Kundenzentrale nicht, wo das alte CRM steht.
/// - Die Nummern sind reine Zahlen ohne Präfix und ohne führende Nullen, wie bisher.
/// </summary>
public static class Kundennummern
{
    /// <summary>Schlüssel des Nummernkreises.</summary>
    public const string Kreis = "Kunde";

    /// <summary>Feld der Kundennummer am Odoo-Kontakt (res.partner).</summary>
    public const string OdooFeld = "x_studio_kundenr";

    /// <summary>Format des Nummernkreises: Zahl ohne führende Nullen.</summary>
    public const string Format = "D";

    /// <summary>Nummernkreis und Präfix der Interessenten („I-0001“) — sie zählen getrennt von den Kundennummern.</summary>
    public const string InteressentSchluessel = "Interessent";
    public const string InteressentPraefix = "I-";
    public const string InteressentFormat = "D4";

    /// <summary>Eine Interessenten-Nummer ist nur ein Platzhalter, bis der Kunde seine echte Nummer bekommt.</summary>
    public static bool IstInteressent(string? kundennummer) =>
        kundennummer is not null && kundennummer.StartsWith(InteressentPraefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Vorläufig ist eine Nummer, die der Import mangels KundenNr aus der Odoo-ID gebildet hat
    /// („61917“, „O61917“, „61917-…“).
    /// </summary>
    public static bool IstVorlaeufig(string? kundennummer, int? odooId)
    {
        // Ein Interessent, der in Odoo angelegt ist, wartet auf seine echte Nummer — wie ein Kunde ohne KundenNr
        if (IstInteressent(kundennummer))
            return odooId is not null;
        if (odooId is not { } id || string.IsNullOrEmpty(kundennummer))
            return false;
        var text = id.ToString(CultureInfo.InvariantCulture);
        return kundennummer == text
               || kundennummer.Equals($"O{text}", StringComparison.OrdinalIgnoreCase)
               || kundennummer.StartsWith($"{text}-", StringComparison.Ordinal);
    }

    /// <summary>
    /// Wie oben, aber eine hier vergebene oder aus dem alten CRM übernommene Nummer
    /// (<paramref name="vergebenAm"/> gesetzt) ist nie vorläufig — auch nicht, wenn sie zufällig
    /// der eigenen Odoo-ID gleicht. Das alte CRM zählt selbst; die Kundenzentrale kann eine
    /// solche Nummer dort nicht überspringen.
    /// </summary>
    public static bool IstVorlaeufig(string? kundennummer, int? odooId, DateTime? vergebenAm) =>
        vergebenAm is null && IstVorlaeufig(kundennummer, odooId);

    /// <summary>
    /// Platzhalter für einen Kunden, dessen vorläufige Nummer (seine Odoo-ID) als echte
    /// Kundennummer an einen anderen Kunden geht: „O61917“, wie beim Import.
    /// </summary>
    public static string Ausweichnummer(int odooId) => $"O{odooId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Die Kundennummer ohne Anhang, wenn der Import sie wegen einer Dublette in Odoo mit der
    /// Odoo-ID versehen hat („4711-61917“ → „4711“); sonst <c>null</c>. Der Anhang ist keine
    /// zweite Kundennummer.
    /// </summary>
    public static string? DublettenBasis(string? kundennummer, int? odooId)
    {
        if (odooId is not { } id || string.IsNullOrEmpty(kundennummer) || IstVorlaeufig(kundennummer, odooId))
            return null;
        var anhang = $"-{id.ToString(CultureInfo.InvariantCulture)}";
        return kundennummer.Length > anhang.Length && kundennummer.EndsWith(anhang, StringComparison.Ordinal)
            ? kundennummer[..^anhang.Length]
            : null;
    }

    /// <summary>Nummer für die Firma, die eine in Odoo doppelt vergebene Kundennummer nicht ohne Anhang bekommt.</summary>
    public static string MitAnhang(string kundenNr, int odooId) =>
        $"{kundenNr}-{odooId.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>
    /// Eingerichtet ist die Vergabe, sobald ein Admin die nächste Nummer eingetragen hat. Der
    /// Auslieferungsstand („K00001“) und ein zurückgesetzter Nummernkreis gelten als nicht eingerichtet.
    /// </summary>
    public static bool Eingerichtet(Nummernkreis? kreis) =>
        kreis is { Praefix: "", NaechsterWert: > 1 };

    /// <summary>Höchste echte, rein numerische Kundennummer; vorläufige Nummern zählen nicht.</summary>
    public static int HoechsteVergebene(IEnumerable<(string Kundennummer, int? OdooId)> kunden) =>
        // Ohne Vergabedatum gerechnet: Eine Nummer, die der Odoo-ID gleicht, hebt den Höchststand im Zweifel nicht an
        kunden.Where(k => !IstVorlaeufig(k.Kundennummer, k.OdooId))
            .Select(k => Zahl(k.Kundennummer) ?? 0)
            .DefaultIfEmpty(0)
            .Max();

    /// <summary>Warum sich die nächste Nummer so nicht eintragen lässt; <c>null</c> = in Ordnung.</summary>
    public static string? StartFehler(int naechste, int hoechsteVergebene, int? bisherNaechste)
    {
        if (naechste < 2)
            return "Die nächste Kundennummer muss mindestens 2 sein.";
        if (naechste > 99_999_999)
            return "Die nächste Kundennummer ist zu groß.";
        if (naechste <= hoechsteVergebene)
            return $"Die Kundennummer {hoechsteVergebene} ist schon vergeben — die nächste muss größer sein.";
        if (bisherNaechste is { } bisher && naechste < bisher)
            return $"Die nächste Kundennummer lässt sich nicht zurückstellen (aktuell {bisher}).";
        return null;
    }

    /// <summary>
    /// Darf diese Nummer an den Kunden gehen? Nicht, wenn sie belegt ist (auch vorläufig durch
    /// die Odoo-ID eines anderen Kunden) oder der eigenen Odoo-ID entspricht — sie wäre sonst
    /// nicht von einer vorläufigen zu unterscheiden.
    /// </summary>
    public static bool Verwendbar(string nummer, bool belegt, int? eigeneOdooId) =>
        !belegt && !IstVorlaeufig(nummer, eigeneOdooId);

    private static int? Zahl(string text) =>
        text.Length is > 0 and <= 9 && text.All(char.IsAsciiDigit)
            ? int.Parse(text, CultureInfo.InvariantCulture)
            : null;
}
