using System.Text.RegularExpressions;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Domain.Tickets;

/// <summary>Was aus einer weitergeleiteten Mail über die ursprüngliche Mail zu lesen ist.</summary>
/// <param name="Cc">Wer außer dem Absender dabei war (ursprüngliche Empfänger und Cc), ohne die eigenen Adressen.</param>
/// <param name="Html">Die Mail ab dem Kopf der ursprünglichen Nachricht — was der Mitarbeiter darüber schrieb, fehlt.</param>
public sealed record WeitergeleiteteMail(
    string Absender, string? AbsenderName, List<string> Cc, string? Betreff, string? Html, string Text);

/// <summary>
/// Ticket aus einer weitergeleiteten Mail (MP 09.12.2026): Ein Mitarbeiter leitet eine Mail aus
/// seinem eigenen Postfach an das Support-Postfach weiter und schreibt „Support Weiterleitung“
/// darüber (oder in den Betreff). Das Ticket gehört dann dem ursprünglichen Absender, nicht dem
/// Mitarbeiter, und die übrigen Beteiligten der ursprünglichen Mail stehen in Cc — die Antwort
/// erreicht so wieder die richtigen Personen. Reine Textarbeit: gelesen wird der Kopf, den das
/// Mailprogramm beim Weiterleiten über die ursprüngliche Mail setzt („Von: … An: … Betreff: …“).
/// </summary>
public static partial class TicketWeiterleitung
{
    public const string Marke = "Support Weiterleitung";

    [GeneratedRegex(@"support[\s\-–—]*weiterleitung", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MarkeMuster();

    [GeneratedRegex(@"^[ \t>*]*(?<feld>Von|From)\*?[ \t]*:\*?[ \t]*(?<wert>\S.*)$", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex VonZeile();

    [GeneratedRegex(@"^[ \t>*]*(?<feld>[A-Za-zÄÖÜäöü][A-Za-zÄÖÜäöü \-]{0,24}?)\*?[ \t]*:\*?[ \t]*(?<wert>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex KopfZeile();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+", RegexOptions.CultureInvariant)]
    private static partial Regex Adresse();

    [GeneratedRegex(@">(?:\s|&nbsp;)*(?:Von|From)(?:\s|&nbsp;)*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VonImHtml();

    [GeneratedRegex(@"<style\b[^>]*>.*?</style\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Stilblock();

    /// <summary>Steht die Marke im Betreff oder im Text, den der Mitarbeiter über die weitergeleitete Mail geschrieben hat?</summary>
    public static bool HatMarke(string? betreff, string? text)
    {
        if (MarkeMuster().IsMatch(betreff ?? ""))
            return true;
        var t = text ?? "";
        var kopf = VonZeile().Match(t);
        return MarkeMuster().IsMatch(kopf.Success ? t[..kopf.Index] : t.Length > 2000 ? t[..2000] : t);
    }

    /// <summary>
    /// Liest die ursprüngliche Mail aus einer Weiterleitung. Null, wenn die Marke fehlt, kein Kopf
    /// der ursprünglichen Mail zu finden ist oder dort keine fremde Absenderadresse steht (Outlook
    /// zeigt bei manchen Kontakten nur den Namen).
    /// </summary>
    /// <param name="eigene">Adressen, die nie Empfänger des Tickets werden: das Support-Postfach und wer weitergeleitet hat.</param>
    public static WeitergeleiteteMail? Lesen(string? betreff, string? text, string? html, IReadOnlyCollection<string> eigene)
    {
        var t = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        if (!HatMarke(betreff, t))
            return null;
        var von = VonZeile().Match(t);
        if (!von.Success)
            return null;

        // Kopf der ursprünglichen Mail: die Zeilen „Feld: Wert“ ab „Von:“ bis zur ersten, die keine ist
        var felder = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var zeile in t[von.Index..].Split('\n').Take(12))
        {
            var m = KopfZeile().Match(zeile);
            if (!m.Success)
            {
                if (zeile.Trim().Length == 0 && felder.Count < 2)
                    continue; // manche Programme setzen eine Leerzeile in den Kopf
                break;
            }
            felder.TryAdd(m.Groups["feld"].Value.Trim(), m.Groups["wert"].Value.Trim());
        }
        string? Feld(params string[] namen) => namen.Select(n => felder.GetValueOrDefault(n)).FirstOrDefault(w => !string.IsNullOrWhiteSpace(w));

        var nicht = eigene.Select(MailZuordnung.Normalisieren).OfType<string>().ToHashSet();
        List<string> Adressen(string? wert) => Adresse().Matches(wert ?? "").Select(m => m.Value.ToLowerInvariant())
            .Where(a => !nicht.Contains(a)).Distinct().ToList();

        var vonWert = Feld("Von", "From") ?? "";
        var absender = Adressen(vonWert).FirstOrDefault();
        if (absender is null)
            return null;
        var name = Adresse().Replace(vonWert, "").Replace("mailto:", "", StringComparison.OrdinalIgnoreCase)
            .Trim(' ', '<', '>', '[', ']', '(', ')', '"', '\'', ';', ',').Trim();

        var cc = Adressen(Feld("An", "To")).Concat(Adressen(Feld("Cc", "Kopie", "CC")))
            .Where(a => a != absender).Distinct().Take(MaxCc).ToList();
        var ursprungsBetreff = Feld("Betreff", "Subject");

        return new WeitergeleiteteMail(
            absender, name.Length is > 0 and <= 200 ? name : null, cc,
            string.IsNullOrWhiteSpace(ursprungsBetreff) ? null : ursprungsBetreff,
            AbKopf(html), t[von.Index..].Trim());
    }

    public const int MaxCc = 20;

    /// <summary>
    /// Das HTML ab dem Kopf der ursprünglichen Mail. Die Formatvorlagen von davor bleiben, damit
    /// die Mail aussieht wie im Postfach. Findet sich der Kopf im HTML nicht, bleibt es ganz.
    /// </summary>
    private static string? AbKopf(string? html)
    {
        if (string.IsNullOrWhiteSpace(html) || VonImHtml().Match(html) is not { Success: true } m)
            return html;
        // Mit dem Element beginnen, in dem „Von:“ steht (z. B. <b>), nicht mitten darin
        var ab = m.Index;
        var davor = html.LastIndexOf('<', ab);
        if (davor >= 0 && ab - davor < 300)
            ab = davor;
        var stile = string.Concat(Stilblock().Matches(html[..ab]).Select(s => s.Value));
        return stile + html[ab..];
    }

    /// <summary>Empfängerliste eines Tickets als Text („a@x.de; b@y.de“); null, wenn leer.</summary>
    public static string? CcText(IEnumerable<string?> adressen, IReadOnlyCollection<string?> ohne)
    {
        var nicht = ohne.Select(MailZuordnung.Normalisieren).OfType<string>().ToHashSet();
        var liste = adressen.Select(MailZuordnung.Normalisieren).OfType<string>()
            .Where(a => !nicht.Contains(a)).Distinct().Take(MaxCc).ToList();
        return liste.Count == 0 ? null : string.Join("; ", liste);
    }

    public static List<string> CcListe(string? text) =>
        (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}
