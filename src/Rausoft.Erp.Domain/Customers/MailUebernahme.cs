using System.Text.RegularExpressions;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Customers;

/// <summary>
/// Übernahme einer E-Mail aus Outlook in den Verlauf der Kundenakte (MP 04.12.2026, erster
/// Schritt: Text und Anhänge beim gefundenen Kunden, jede Mail je Kunde nur einmal).
/// Reine Regeln ohne Datenbank und ohne Dateisystem. Die Mail kommt vom Add-in — alles daran
/// ist fremde Eingabe: Längen werden begrenzt, Dateinamen entschärft.
/// </summary>
public static partial class MailUebernahme
{
    public const int MaxAnhaenge = 30;
    /// <summary>Je Datei — wie beim unterschriebenen Vertrag.</summary>
    public const long MaxAnhangBytes = 15 * 1024 * 1024;
    /// <summary>
    /// Alle Anhänge einer Mail zusammen. Sie kommen als Base64 in einer Anfrage; IIS nimmt ohne
    /// eigene Einstellung höchstens 30 MB an, und Base64 macht aus 18 MB rund 24 MB.
    /// </summary>
    public const long MaxGesamtBytes = 18 * 1024 * 1024;
    public const int MaxTextZeichen = 200_000;
    /// <summary>HTML einer Mail ist ein Vielfaches ihres Texts; darüber zählt nur der reine Text.</summary>
    public const int MaxHtmlZeichen = 1_500_000;
    public const string AusgelassenAnfang = "Nicht übernommene Anhänge (liegen nur in Outlook):";
    public const int MaxEmpfaenger = 50;
    public const int MaxKennung = 400;
    private const int MaxDateiname = 120;

    /// <summary>Internet-Message-Id ohne spitze Klammern; null, wenn Outlook keine brauchbare liefert.</summary>
    public static string? Kennung(string? messageId)
    {
        var t = messageId?.Trim().Trim('<', '>').Trim();
        return string.IsNullOrEmpty(t) || t.Length > MaxKennung || t.Any(char.IsControl) ? null : t;
    }

    /// <summary>Kommt die Mail von einer eigenen Adresse, ist sie eine gesendete — sonst eine eingegangene.</summary>
    public static AktivitaetsRichtung Richtung(string? absender, IReadOnlyCollection<string> eigeneDomaenen) =>
        MailZuordnung.Normalisieren(absender) is { } a
        && eigeneDomaenen.Contains(MailZuordnung.DomaeneVon(a), StringComparer.OrdinalIgnoreCase)
            ? AktivitaetsRichtung.Ausgehend
            : AktivitaetsRichtung.Eingehend;

    public static string Betreff(string? betreff) =>
        Kurz(Einzeilig(betreff), 300) is { Length: > 0 } b ? b : "(ohne Betreff)";

    /// <summary>„Name &lt;adresse&gt;“ für den Verlauf; ohne Namen nur die Adresse.</summary>
    public static string? AbsenderText(string? name, string? adresse)
    {
        var a = MailZuordnung.Normalisieren(adresse);
        var n = Einzeilig(name).Replace("<", "").Replace(">", "").Trim();
        if (a is null)
            return n.Length == 0 ? null : Kurz(n, 200);
        return n.Length == 0 || n.Equals(a, StringComparison.OrdinalIgnoreCase) ? a : Kurz($"{Kurz(n, 100)} <{a}>", 200);
    }

    /// <summary>Empfänger als Anzeigetext: „a@x; b@y; Cc: c@z“ — nur gültige Adressen, höchstens 300 Zeichen.</summary>
    public static string? EmpfaengerText(IEnumerable<string?>? an, IEnumerable<string?>? cc)
    {
        static List<string> Sauber(IEnumerable<string?>? liste) =>
            (liste ?? []).Select(MailZuordnung.Normalisieren).OfType<string>().Distinct().ToList();
        var a = Sauber(an);
        var c = Sauber(cc).Except(a).ToList();
        var text = string.Join("; ", a) + (c.Count == 0 ? "" : $"{(a.Count == 0 ? "" : "; ")}Cc: {string.Join("; ", c)}");
        return text.Length == 0 ? null : Kurz(text, 300);
    }

    /// <summary>
    /// Mailtext für den Verlauf: einheitliche Zeilenenden, keine Steuerzeichen, höchstens zwei
    /// Leerzeilen am Stück, in der Länge begrenzt. Zugangsdaten maskiert der Aufrufer.
    /// </summary>
    public static string Text(string? text)
    {
        var t = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
        t = Steuerzeichen().Replace(t, "");
        t = VieleLeerzeilen().Replace(t, "\n\n\n").Trim();
        return t.Length <= MaxTextZeichen ? t : t[..MaxTextZeichen] + "\n\n[… Text gekürzt — die Mail war länger]";
    }

    /// <summary>
    /// Dateiname ohne Pfad und ohne Zeichen, die Windows nicht mag; die Endung bleibt erhalten.
    /// Für die Anzeige und als Teil des Ablagepfads.
    /// </summary>
    public static string SichererDateiname(string? name)
    {
        var t = (name ?? "").Replace('\\', '/');
        t = t[(t.LastIndexOf('/') + 1)..];
        t = new string(t.Select(z => char.IsControl(z) || "<>:\"/\\|?*".Contains(z) ? '_' : z).ToArray()).Trim().Trim('.').Trim();
        if (t.Length == 0)
            return "anhang";
        if (t.Length > MaxDateiname)
        {
            var punkt = t.LastIndexOf('.');
            var endung = punkt > 0 && t.Length - punkt <= 10 ? t[punkt..] : "";
            t = t[..(MaxDateiname - endung.Length)].TrimEnd(' ', '.') + endung;
        }
        // Gerätenamen wie CON oder NUL legt Windows nicht als Datei an
        var stamm = t.Split('.')[0];
        return Geraetenamen().IsMatch(stamm) ? "_" + t : t;
    }

    /// <summary>Ablagepfad relativ zur Dokumentablage: „25757\Outlook\20261204-1532_a1b2c3d4_Angebot.pdf“.</summary>
    public static string RelativerPfad(string kundennummer, DateTime zeitpunkt, string zufall, string dateiname) =>
        Path.Combine(SichererDateiname(kundennummer), "Outlook", $"{zeitpunkt:yyyyMMdd-HHmm}_{zufall}_{SichererDateiname(dateiname)}");

    /// <summary>Fehlertext für den Mitarbeiter, wenn die Anhänge so nicht übernommen werden — sonst null.</summary>
    public static string? AnhaengeFehler(IReadOnlyCollection<long> groessen)
    {
        if (groessen.Count > MaxAnhaenge)
            return $"Zu viele Anhänge (höchstens {MaxAnhaenge}).";
        if (groessen.Any(g => g > MaxAnhangBytes))
            return $"Ein Anhang ist größer als {MaxAnhangBytes / 1024 / 1024} MB.";
        if (groessen.Sum() > MaxGesamtBytes)
            return $"Die Anhänge sind zusammen größer als {MaxGesamtBytes / 1024 / 1024} MB.";
        return null;
    }

    /// <summary>Zeile am Ende des Eintrags für Anhänge, die das Add-in nicht mitgeschickt hat (zu groß, nicht lesbar).</summary>
    public static string? AusgelassenText(IEnumerable<string?>? namen)
    {
        var liste = (namen ?? []).Select(n => Kurz(Einzeilig(n), 160)).Where(n => n.Length > 0).Take(MaxAnhaenge).ToList();
        return liste.Count == 0 ? null : $"{AusgelassenAnfang} {string.Join(", ", liste)}";
    }

    /// <summary>Zeitpunkt der Mail in UTC; fehlt er oder liegt er in der Zukunft, zählt jetzt.</summary>
    public static DateTime Zeitpunkt(DateTimeOffset? empfangen, DateTime jetztUtc) =>
        empfangen is { } e && e.UtcDateTime <= jetztUtc.AddMinutes(5) && e.Year >= 2000 ? e.UtcDateTime : jetztUtc;

    private static string Einzeilig(string? text) =>
        Leerraum().Replace(Steuerzeichen().Replace((text ?? "").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' '), ""), " ").Trim();

    private static string Kurz(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    [GeneratedRegex(@"[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F]")]
    private static partial Regex Steuerzeichen();

    [GeneratedRegex(@"\n[ \t]*(?:\n[ \t]*){3,}")]
    private static partial Regex VieleLeerzeilen();

    [GeneratedRegex(@" {2,}")]
    private static partial Regex Leerraum();

    [GeneratedRegex(@"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase)]
    private static partial Regex Geraetenamen();
}
