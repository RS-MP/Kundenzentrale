using System.Text.RegularExpressions;

namespace Rausoft.Erp.Domain.Tickets;

/// <summary>
/// Trennt eine Mail in das, was neu geschrieben wurde, und die darunter zitierten früheren Mails
/// (MP 09.12.2026: „Ich muss viel scrollen“ — jede Antwort trägt den ganzen bisherigen Wechsel
/// noch einmal mit). Im Ticket ist nur der neue Teil zu sehen, das Zitat klappt auf Wunsch auf.
/// Signaturen und Hinweistexte bleiben stehen: Wo der Text endet und die Signatur beginnt, lässt
/// sich nicht zuverlässig erkennen. Reine Textarbeit; erkannt wird, womit die gängigen
/// Mailprogramme ein Zitat beginnen. Im Zweifel bleibt die Mail ganz.
/// </summary>
public static partial class TicketZitat
{
    private const RegexOptions Optionen = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Wie Mailprogramme ein Zitat im HTML beginnen
    [GeneratedRegex(
        // Outlook (neu, Web, mobil), Gmail, Apple Mail/Thunderbird
        @"<div\b[^>]*\bid\s*=\s*[""']?(?:divRplyFwdMsg|appendonsend|mail-editor-reference-message-container)\b" +
        @"|<(?:div|blockquote)\b[^>]*\bclass\s*=\s*[""'][^""']*\b(?:gmail_quote|gmail_extra|moz-cite-prefix|yahoo_quoted)\b" +
        @"|<blockquote\b[^>]*\btype\s*=\s*[""']?cite" +
        // Klassisches Outlook: Trennlinie, darunter der Kopf der früheren Mail
        @"|<div\b[^>]*border-top\s*:\s*solid[^>]*>(?:\s|<(?:p|b|strong|span|font)\b[^>]*>)*(?:Von|From)(?:\s|&nbsp;)*:" +
        @"|<hr\b[^>]*>(?:\s|</?(?:div|p|b|strong|span|font)\b[^>]*>)*(?:Von|From)(?:\s|&nbsp;)*:" +
        @"|-{3,}\s*(?:Urspr(?:ü|&uuml;)ngliche Nachricht|Original Message|Weitergeleitete Nachricht|Forwarded message)\s*-{3,}",
        Optionen)]
    private static partial Regex ZitatBeginn();

    // Kopf einer früheren Mail ohne Trennlinie: „Von: …“ und kurz danach „Gesendet:“
    [GeneratedRegex(
        @">(?:\s|&nbsp;)*(?:Von|From)(?:\s|&nbsp;)*:(?:(?!</?(?:div|table|blockquote)\b).){1,400}?(?:Gesendet|Sent|Datum|Date)(?:\s|&nbsp;)*:",
        Optionen | RegexOptions.Singleline)]
    private static partial Regex KopfOhneLinie();

    // „Am 09.12.2026 um 14:05 schrieb Erika Beispiel:“ vor einem eingerückten Zitat
    [GeneratedRegex(
        @"(?:Am|On)\s(?:(?!</?(?:div|table|blockquote)\b).){5,300}?(?:schrieb|wrote)(?:(?!</?(?:div|table|blockquote)\b).){0,200}?:(?:\s|&nbsp;|</?(?:p|div|span|br|b|i|font)\b[^>]*>)*<blockquote\b",
        Optionen | RegexOptions.Singleline)]
    private static partial Regex SchriebVorZitat();

    [GeneratedRegex(@"<style\b[^>]*>.*?</style\s*>", Optionen | RegexOptions.Singleline)]
    private static partial Regex Stilblock();

    /// <summary>
    /// Teilt das HTML einer Mail am Beginn des Zitats. <c>Zitat</c> ist null, wenn keines erkannt
    /// wird oder über dem Zitat nichts Lesbares steht (dann ist das „Zitat“ die Mail selbst, etwa
    /// bei einer weitergeleiteten Mail).
    /// </summary>
    public static (string Neu, string? Zitat) Teilen(string? html)
    {
        var t = html ?? "";
        var stellen = new[] { ZitatBeginn().Match(t), KopfOhneLinie().Match(t), SchriebVorZitat().Match(t) }
            .Where(m => m.Success).Select(m => m.Index).ToList();
        if (stellen.Count == 0)
            return (t, null);
        var ab = stellen.Min();
        // Beginnt das Zitat als Text gleich hinter einem öffnenden Element (<p>-----…, <b>Von:), gehört
        // dieses Element dazu — sonst bliebe über dem Zitat ein leerer Absatz stehen
        if (ab < t.Length && t[ab] != '<' && t.LastIndexOf('<', ab) is var davor and >= 0
            && Regex.IsMatch(t[davor..ab], @"^<[a-z][^<>]*>?\s*$", Optionen))
            ab = davor;
        var neu = t[..ab];
        if (TicketRegeln.TextAusHtml(neu).Length == 0)
            return (t, null);
        // Die Formatvorlagen der Mail gelten auch für das Zitat
        var stile = string.Concat(Stilblock().Matches(neu).Select(s => s.Value));
        return (neu, stile + t[ab..]);
    }

    [GeneratedRegex(
        @"^[ \t]*(?:>.*|-{3,}\s*(?:Ursprüngliche Nachricht|Original Message|Weitergeleitete Nachricht|Forwarded message)\s*-{3,}.*" +
        @"|(?:Am|On)\s.{5,200}(?:schrieb|wrote).{0,200}:\s*|_{20,}\s*)$",
        Optionen | RegexOptions.Multiline)]
    private static partial Regex ZitatZeile();

    [GeneratedRegex(@"^[ \t]*(?:Von|From)[ \t]*:.*\r?\n[ \t]*(?:Gesendet|Sent|Datum|Date)[ \t]*:", Optionen | RegexOptions.Multiline)]
    private static partial Regex KopfImText();

    /// <summary>Dasselbe für Mails ohne formatierten Text.</summary>
    public static (string Neu, string? Zitat) TeilenText(string? text)
    {
        var t = text ?? "";
        var stellen = new[] { ZitatZeile().Match(t), KopfImText().Match(t) }.Where(m => m.Success).Select(m => m.Index).ToList();
        if (stellen.Count == 0)
            return (t, null);
        var ab = stellen.Min();
        var neu = t[..ab].TrimEnd();
        return neu.Length == 0 ? (t, null) : (neu, t[ab..].Trim());
    }

    /// <summary>Erste Zeile(n) einer Nachricht für die zugeklappte Ansicht — ohne Anrede, höchstens <paramref name="laenge"/> Zeichen.</summary>
    public static string Vorschau(string? text, int laenge = 140)
    {
        var zeilen = (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(z => z.Length > 0).ToList();
        // Die Anrede sagt nichts über den Inhalt
        if (zeilen.Count > 1 && Anrede().IsMatch(zeilen[0]))
            zeilen.RemoveAt(0);
        var t = Regex.Replace(string.Join(" ", zeilen), @"\s+", " ").Trim();
        return t.Length <= laenge ? t : t[..(laenge - 1)].TrimEnd() + "…";
    }

    [GeneratedRegex(@"^(?:Sehr\s+geehrte|Guten\s+(?:Tag|Morgen|Abend)|Hallo|Liebe[rs]?|Hi|Moin|Dear|Hello)\b[^.!?]{0,80}[,!]?$", Optionen)]
    private static partial Regex Anrede();
}
