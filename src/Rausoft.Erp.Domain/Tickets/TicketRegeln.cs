using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Tickets;

/// <summary>Warum eine eingehende Mail kein gewöhnliches Anliegen ist.</summary>
public enum TicketAutomatik
{
    Nein = 0,
    /// <summary>Abwesenheitsnotiz oder andere automatische Antwort.</summary>
    Abwesenheit = 1,
    /// <summary>Unzustellbarkeitsmeldung eines Mailservers.</summary>
    Unzustellbar = 2,
    /// <summary>Kommt von der eigenen Support-Adresse — würde sonst im Kreis laufen.</summary>
    Eigene = 3,
}

/// <summary>
/// Regeln des Ticketsystems — reine Textarbeit, ohne Postfach und Datenbank prüfbar:
/// Ticketnummer im Betreff, Gesprächsfaden, automatische Antworten, Anhänge, Signatur.
/// </summary>
public static partial class TicketRegeln
{
    public const int MaxBetreff = 500;
    public const int MaxKennung = 400;
    /// <summary>Größer wird der Text einer Mail nicht gespeichert — dann zählt der reine Text.</summary>
    public const int MaxHtmlZeichen = 2_000_000;
    public const int MaxTextZeichen = 500_000;
    public const long MaxAnhangBytes = 15L * 1024 * 1024;
    public const long MaxAnhaengeBytes = 30L * 1024 * 1024;
    /// <summary>Größere Mails werden nicht heruntergeladen — das Ticket entsteht aus Absender und Betreff.</summary>
    public const long MaxMailBytes = 40L * 1024 * 1024;
    public const int MaxAnhaenge = 30;
    public const int MaxNotiz = 8000;
    /// <summary>Eingebettete Bilder werden bis zu dieser Größe (je Nachricht zusammen) im Text angezeigt.</summary>
    public const long MaxEingebettetBytes = 6L * 1024 * 1024;

    // --- Ticketnummer ------------------------------------------------------------------

    public static string Nummer(int id) => "T-" + id.ToString("00000", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\[\s*T-(?<nr>\d{1,9})\s*\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NummerImBetreff();

    /// <summary>Ticketnummer aus „… [T-00042]“; null ohne Marke.</summary>
    public static int? NummerAusBetreff(string? betreff) =>
        NummerImBetreff().Match(betreff ?? "") is { Success: true } m
        && int.TryParse(m.Groups["nr"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var nr) && nr > 0 ? nr : null;

    [GeneratedRegex(@"^\s*(?:(?:re|aw|wg|fw|fwd|antw|antwort)\s*(?:\[\d+\])?\s*:\s*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AntwortVorsatz();

    /// <summary>Betreff ohne „AW:“/„Re:“ und ohne Ticketnummer — so heißt das Ticket.</summary>
    public static string BetreffKern(string? betreff)
    {
        var t = NummerImBetreff().Replace(betreff ?? "", " ");
        t = AntwortVorsatz().Replace(t, "");
        t = Regex.Replace(t, @"\s+", " ").Trim();
        if (t.Length == 0)
            return "(ohne Betreff)";
        return t.Length > MaxBetreff ? t[..MaxBetreff] : t;
    }

    /// <summary>Betreff unserer Antwort: „AW: Betreff [T-00042]“ — die Nummer führt die Antwort des Kunden zurück ins Ticket.</summary>
    public static string AntwortBetreff(string ticketBetreff, int id)
    {
        var marke = $"[{Nummer(id)}]";
        var kern = BetreffKern(ticketBetreff);
        var platz = MaxBetreff - marke.Length - 5;
        return $"AW: {(kern.Length > platz ? kern[..platz] : kern)} {marke}";
    }

    /// <summary>
    /// Die Nummer im Betreff allein reicht nicht: Nummern sind fortlaufend und ließen sich raten.
    /// Sie zählt nur, wenn der Absender in diesem Ticket schon vorkommt.
    /// </summary>
    public static bool DarfUeberBetreff(string? absender, IEnumerable<string?> adressenImTicket) =>
        MailZuordnung.Normalisieren(absender) is { } a
        && adressenImTicket.Select(MailZuordnung.Normalisieren).Any(x => x == a);

    // --- Gesprächsfaden ----------------------------------------------------------------

    /// <summary>Message-ID ohne spitze Klammern; null, wenn sie fehlt oder unbrauchbar ist.</summary>
    public static string? Kennung(string? messageId)
    {
        var t = messageId?.Trim().Trim('<', '>').Trim();
        return string.IsNullOrEmpty(t) || t.Length > MaxKennung || t.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ? null : t;
    }

    /// <summary>Kennungen aus „In-Reply-To“ und „References“, die neueste zuerst, ohne Doppelte.</summary>
    public static List<string> Bezuege(string? inReplyTo, IEnumerable<string?>? references)
    {
        var alle = new List<string>();
        void Dazu(string? roh)
        {
            foreach (var teil in (roh ?? "").Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries))
                if (Kennung(teil) is { } k && !alle.Contains(k))
                    alle.Add(k);
        }
        Dazu(inReplyTo);
        foreach (var r in (references ?? []).Reverse())
            Dazu(r);
        return alle.Take(60).ToList();
    }

    /// <summary>
    /// Ersatz-Kennung für eine Mail ohne Message-ID: aus Absender, Datum und Betreff — dieselbe
    /// Mail ergibt wieder dieselbe Kennung und wird nicht zweimal eingelesen.
    /// </summary>
    public static string ErsatzKennung(string? absender, DateTimeOffset? datum, string? betreff)
    {
        var roh = $"{absender?.Trim().ToLowerInvariant()}|{datum?.UtcDateTime:O}|{betreff?.Trim()}";
        return "ohne-kennung-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(roh)))[..40].ToLowerInvariant() + "@kundenzentrale.lokal";
    }

    /// <summary>Message-ID einer Antwort aus der Kundenzentrale, unter der Domäne der Support-Adresse.</summary>
    public static string NeueKennung(Guid zufall, string supportAdresse)
    {
        var a = MailZuordnung.Normalisieren(supportAdresse);
        return $"kz-{zufall:N}@{(a is null ? "kundenzentrale.lokal" : MailZuordnung.DomaeneVon(a))}";
    }

    // --- Automatische Mails ------------------------------------------------------------

    /// <summary>
    /// Erkennt, was kein Anliegen eines Menschen ist. Bewusst eng: nur ausdrücklich als
    /// automatische Antwort gekennzeichnete Mails, Unzustellbarkeitsmeldungen und die eigene
    /// Adresse. Rundschreiben und Benachrichtigungen anderer Systeme werden Tickets — lieber
    /// eines zu viel schließen als ein Anliegen übersehen.
    /// </summary>
    /// <param name="kopf">Liefert den Wert einer Kopfzeile (ohne Rücksicht auf Groß-/Kleinschreibung) oder null.</param>
    public static TicketAutomatik Automatik(Func<string, string?> kopf, string? absender, string? supportAdresse, string? inhaltsTyp = null)
    {
        var von = MailZuordnung.Normalisieren(absender);
        if (von is not null && von == MailZuordnung.Normalisieren(supportAdresse))
            return TicketAutomatik.Eigene;

        var lokal = von is null ? "" : von[..von.IndexOf('@')];
        if (lokal is "mailer-daemon" or "postmaster"
            || (inhaltsTyp ?? "").Contains("delivery-status", StringComparison.OrdinalIgnoreCase)
            || kopf("X-Failed-Recipients") is { Length: > 0 }
            || string.Equals(kopf("Return-Path")?.Trim(), "<>", StringComparison.Ordinal))
            return TicketAutomatik.Unzustellbar;

        var auto = kopf("Auto-Submitted")?.Trim();
        if (auto is not null && auto.StartsWith("auto-replied", StringComparison.OrdinalIgnoreCase))
            return TicketAutomatik.Abwesenheit;
        if (kopf("X-Autoreply") is { Length: > 0 } || kopf("X-Autorespond") is { Length: > 0 }
            || string.Equals(kopf("Precedence")?.Trim(), "auto_reply", StringComparison.OrdinalIgnoreCase)
            || string.Equals(kopf("X-Auto-Response-Suppress")?.Trim(), "All", StringComparison.OrdinalIgnoreCase)
               && auto is not null && !auto.Equals("no", StringComparison.OrdinalIgnoreCase))
            return TicketAutomatik.Abwesenheit;
        return TicketAutomatik.Nein;
    }

    // --- Status ------------------------------------------------------------------------

    /// <summary>
    /// Schreibt der Kunde, lebt das Ticket wieder: Ein erledigtes oder wartendes geht zurück an
    /// den Zuständigen („In Arbeit“), ohne Zuständigen zurück in den Pool („Neu“).
    /// </summary>
    public static TicketStatus NachEingang(TicketStatus bisher, bool hatZustaendigen) => bisher switch
    {
        TicketStatus.Erledigt or TicketStatus.WartetAufKunde => hatZustaendigen ? TicketStatus.InArbeit : TicketStatus.Neu,
        _ => bisher,
    };

    /// <summary>So beginnt der Vermerk eines Statuswechsels im Verlauf des Tickets.</summary>
    public const string StatusVermerk = "Status: ";

    /// <summary>Innerhalb dieser Zeit gilt ein weiterer Statuswechsel derselben Person als Korrektur des vorigen.</summary>
    public static readonly TimeSpan StatusKorrekturFrist = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Wird der letzte Eintrag des Tickets durch den neuen Statusvermerk ersetzt, statt einen weiteren
    /// anzuhängen? Ja, wenn er selbst ein Statusvermerk derselben Person ist und höchstens eine Minute alt —
    /// wer mehrere Zustände durchklickt, hinterlässt so nur den letzten. Liegt etwas dazwischen (Mail,
    /// Notiz, Zuweisung) oder war es jemand anderes, bleibt der alte Vermerk stehen.
    /// </summary>
    public static bool StatusVermerkErsetzen(TicketNachrichtArt letzteArt, string? letzterText, bool dieselbePerson, TimeSpan alter) =>
        letzteArt == TicketNachrichtArt.Ereignis && dieselbePerson && alter >= TimeSpan.Zero && alter <= StatusKorrekturFrist
        && (letzterText ?? "").StartsWith(StatusVermerk, StringComparison.Ordinal);

    public static string StatusText(TicketStatus status) => status switch
    {
        TicketStatus.Neu => "Neu",
        TicketStatus.InArbeit => "In Arbeit",
        TicketStatus.WartetAufKunde => "Wartet auf Kunde",
        TicketStatus.Erledigt => "Erledigt",
        _ => status.ToString(),
    };

    public static string StatusSchluessel(TicketStatus status) => status switch
    {
        TicketStatus.Neu => "neu",
        TicketStatus.InArbeit => "inarbeit",
        TicketStatus.WartetAufKunde => "wartet",
        TicketStatus.Erledigt => "erledigt",
        _ => "neu",
    };

    public static TicketStatus? StatusAus(string? schluessel) => schluessel?.Trim().ToLowerInvariant() switch
    {
        "neu" => TicketStatus.Neu,
        "inarbeit" => TicketStatus.InArbeit,
        "wartet" => TicketStatus.WartetAufKunde,
        "erledigt" => TicketStatus.Erledigt,
        _ => null,
    };

    // --- Anhänge -----------------------------------------------------------------------

    /// <summary>Warum ein Anhang nicht ins Ticket kommt; null = er wird übernommen. Das Original bleibt im Postfach.</summary>
    public static string? AnhangAusschluss(string dateiname, long groesse, long bisherBytes, int bisherAnzahl) =>
        groesse <= 0 ? $"„{dateiname}“ ist leer."
        : AnhangAbgleich.IstGesperrt(dateiname) ? $"„{dateiname}“ wurde nicht übernommen (Dateiart nicht zugelassen)."
        : groesse > MaxAnhangBytes ? $"„{dateiname}“ wurde nicht übernommen (zu groß: {groesse / (1024 * 1024)} MB)."
        : bisherAnzahl >= MaxAnhaenge || bisherBytes + groesse > MaxAnhaengeBytes ? $"„{dateiname}“ wurde nicht übernommen (zu viele oder zu große Anhänge an dieser Mail)."
        : null;

    private static readonly Dictionary<string, string> BildTypen = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif",
        [".bmp"] = "image/bmp", [".webp"] = "image/webp",
    };

    /// <summary>Inhaltstyp eines Bildes, das im Text angezeigt werden darf — nur Pixelbilder, aus der Endung.</summary>
    public static string? BildTyp(string dateiname) => BildTypen.GetValueOrDefault(Path.GetExtension(dateiname));

    [GeneratedRegex(@"(?<attr>\bsrc\s*=\s*)(?<q>[""'])cid:(?<id>[^""'>\s]{1,400})\k<q>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CidVerweis();

    /// <summary>
    /// Setzt eingebettete Bilder (<c>src="cid:…"</c>) als Daten-Adresse in den Text, damit sie im
    /// abgeschotteten Rahmen erscheinen, ohne dass der Browser etwas nachlädt.
    /// </summary>
    /// <param name="bild">Liefert zur Content-ID die fertige <c>data:</c>-Adresse oder null.</param>
    public static string BilderEinbetten(string html, Func<string, string?> bild) =>
        CidVerweis().Replace(html, m =>
            bild(Uri.UnescapeDataString(m.Groups["id"].Value)) is { } daten
                ? $"{m.Groups["attr"].Value}\"{daten}\""
                : m.Value);

    // --- Antwort -----------------------------------------------------------------------

    /// <summary>
    /// Signatur einer Ticket-Antwort (MP 07.12.2026): Name des Mitarbeiters, darunter die
    /// allgemeinen Support-Angaben — nicht die persönliche Signatur.
    /// </summary>
    public static string Signatur(string mitarbeiterName, string? supportAngabenHtml)
    {
        var name = MailRegeln.Kodieren(mitarbeiterName.Trim());
        return string.IsNullOrWhiteSpace(supportAngabenHtml) ? name : $"{name}<br>\n{supportAngabenHtml.Trim()}";
    }

    [GeneratedRegex(@"(?<anfang><[a-z][^<>]*?)\s+(?:class|id|dir|lang|contenteditable|spellcheck|role|tabindex|data-[\w-]+|aria-[\w-]+|o:[\w-]+)\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ballast();

    [GeneratedRegex(@"<img\b[^>]*>|</?(?:o:p|font|picture|source)\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NichtInSignatur();

    [GeneratedRegex(@"<(?<tag>span|b|i|u|strong|em|a|p|div)\b[^>]*>\s*</\k<tag>\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeeresElement();

    [GeneratedRegex(@"<span\s*>(?<inhalt>[^<]*)</span\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NackterSpan();

    /// <summary>
    /// Räumt eine eingefügte Signatur auf (z. B. aus Odoo oder Outlook kopiert): Was das Aussehen
    /// trägt — Schrift, Farbe, Verweise, Absätze — bleibt; Klassen, Kennungen und Datenattribute
    /// des Herkunftsprogramms, leere Hüllen und Bilder fallen weg. Bilder gehen nicht mit: Ein
    /// eingebettetes Logo sprengt die Einstellung, und ein Verweis auf Odoo wäre beim Kunden
    /// nicht ladbar. Ohne lesbaren Text ist die Signatur leer.
    /// </summary>
    public static string SignaturAufraeumen(string? html)
    {
        var t = NichtInSignatur().Replace(html ?? "", "");
        string vorher;
        do
        {
            vorher = t;
            t = Ballast().Replace(t, "${anfang}");
            t = NackterSpan().Replace(t, "${inhalt}");
            t = LeeresElement().Replace(t, "");
        } while (t != vorher);
        // Die Signatur steht unter dem Namen des Mitarbeiters im selben Absatz: Aus ihren Absätzen
        // werden Zeilen — sonst klafft zwischen Name und Support-Angaben eine Lücke
        t = Regex.Replace(t, @"</(?:p|div)\s*>\s*<(?:p|div)\b[^>]*>", "<br>\n", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"</?(?:p|div)\b[^>]*>", "", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"[ \t]*\r?\n[ \t\r\n]*", "\n").Trim();
        return TextAusHtml(t).Length == 0 ? "" : t;
    }

    [GeneratedRegex(@"(?:Sehr\s+geehrte[rs]?|Guten\s+Tag|Hallo|Liebe[rs]?)\s+[^,<>]{1,80},", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Anrede();

    /// <summary>
    /// Macht aus einer gesendeten Antwort den Entwurf einer Vorlage: Die Anrede am Anfang wird zu
    /// <c>{{Briefanrede}}</c> und die Signatur (Name des Mitarbeiters mit den Support-Angaben) zu
    /// <c>{{Mitarbeiter.Signatur}}</c> — beides setzt die Kundenzentrale beim Verwenden passend ein.
    /// Alles andere bleibt und wird von Hand verallgemeinert.
    /// </summary>
    public static string AlsVorlage(string? html, string? mitarbeiterName, string? supportAngabenHtml)
    {
        var t = (html ?? "").Trim();
        if (Anrede().Match(t) is { Success: true } anrede && TextAusHtml(t[..anrede.Index]).Length == 0)
            t = t[..anrede.Index] + "{{" + OdooMailvorlage.BriefanredePlatzhalter + "}}," + t[(anrede.Index + anrede.Length)..];
        if (!string.IsNullOrWhiteSpace(mitarbeiterName))
        {
            // Der Browser schreibt Leerraum und <br> beim Bearbeiten um — darauf kommt es beim Wiederfinden nicht an
            var muster = Regex.Replace(Signatur(mitarbeiterName, supportAngabenHtml), @"\s*<br\s*/?>\s*|\s+", m => m.Value.Contains('<') ? "\u0001" : "\u0002", RegexOptions.IgnoreCase);
            muster = Regex.Escape(muster).Replace("\u0001", @"\s*<br\s*/?>\s*").Replace("\u0002", @"\s+");
            var treffer = Regex.Matches(t, muster, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (treffer.Count > 0)
            {
                var letzter = treffer[^1];
                t = t[..letzter.Index] + "{{" + MailRegeln.SignaturPlatzhalter + "}}" + t[(letzter.Index + letzter.Length)..];
            }
        }
        return t;
    }

    /// <summary>Womit das Antwortfeld beginnt, wenn kein Textbaustein gewählt ist.</summary>
    public static string LeereAntwort(string briefanrede, string signaturHtml) =>
        $"<p>{MailRegeln.Kodieren(briefanrede)},</p>\n<p><br></p>\n<p>Mit freundlichen Grüßen</p>\n<p>{signaturHtml}</p>";

    /// <summary>Die Mail des Kunden als Zitat unter unserer Antwort.</summary>
    public static string Zitat(DateTime zeitpunktOrt, string? vonName, string? von, string? html, string? text)
    {
        var wer = string.IsNullOrWhiteSpace(vonName) ? von ?? "" : string.IsNullOrWhiteSpace(von) ? vonName : $"{vonName} <{von}>";
        var inhalt = !string.IsNullOrWhiteSpace(html)
            ? html
            : $"<p>{MailRegeln.Kodieren((text ?? "").Trim()).Replace("\r\n", "\n").Replace("\n", "<br>")}</p>";
        return $"<p>Am {zeitpunktOrt:dd.MM.yyyy} um {zeitpunktOrt:HH:mm} schrieb {MailRegeln.Kodieren(wer.Trim())}:</p>\n" +
               $"<blockquote style=\"margin:0 0 0 8px; padding-left:10px; border-left:2px solid #bbb\">{inhalt}</blockquote>";
    }

    [GeneratedRegex(@"<\s*br\s*/?>|</\s*(?:p|div|li|tr|h[1-6]|blockquote)\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zeilenende();

    [GeneratedRegex(@"<(?<tag>style|script|head|title)\b[^>]*>.*?</\k<tag>\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Unsichtbar();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    /// <summary>
    /// Reiner Text einer Mail aus ihrem HTML — für den Textteil unserer Antwort und um zu sehen,
    /// ob überhaupt etwas geschrieben wurde. Absätze und Zeilenumbrüche bleiben.
    /// </summary>
    public static string TextAusHtml(string? html)
    {
        var t = Unsichtbar().Replace(html ?? "", "");
        t = t.Replace("\r", "").Replace("\n", " ");
        // Ein Absatz endet mit einer Leerzeile, alles andere mit einem Zeilenumbruch
        t = Zeilenende().Replace(t, m => m.Value.Contains("/p", StringComparison.OrdinalIgnoreCase) ? "\n\n" : "\n");
        t = System.Net.WebUtility.HtmlDecode(Tag().Replace(t, "")).Replace(' ', ' ');
        var zeilen = t.Split('\n').Select(z => Regex.Replace(z, @"[ \t]+", " ").Trim());
        return Regex.Replace(string.Join("\n", zeilen), @"\n{3,}", "\n\n").Trim();
    }

    /// <summary>Kennzeichnet eine umgeleitete Mail (Testsystem, Probebetrieb), damit niemand sie für die echte hält.</summary>
    public static string UmleitungsVermerk(string eigentlich, bool testsystem) =>
        $"<p style=\"color:#a00; font-size:12px\">[{(testsystem ? "Testsystem" : "Probebetrieb")} — diese Antwort ginge eigentlich an {MailRegeln.Kodieren(eigentlich)}]</p>\n";

    /// <summary>Ja/Nein-Einstellung; alles außer einem ausdrücklichen „Ja“ heißt Nein.</summary>
    public static bool Ja(string? wert) => string.Equals(wert?.Trim(), "Ja", StringComparison.OrdinalIgnoreCase);

    /// <summary>Verschlüsselung nach Port: 993 und 465 sprechen sofort TLS, alle anderen müssen STARTTLS anbieten — unverschlüsselt nie.</summary>
    public static bool TlsSofort(int port) => port is 993 or 465;

    public static string? PostfachFehler(string imapHost, int imapPort, string smtpHost, int smtpPort, string benutzer, string adresse)
    {
        static bool Host(string h) => h.Length is > 0 and <= 255 && Uri.CheckHostName(h) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6;
        static bool Port(int p) => p is > 0 and <= 65535;
        if (imapHost.Length == 0 && smtpHost.Length == 0 && benutzer.Length == 0 && adresse.Length == 0)
            return null; // alles leer = nicht eingerichtet
        return !Host(imapHost) ? "Der Posteingangsserver (IMAP) ist kein gültiger Servername."
            : !Host(smtpHost) ? "Der Postausgangsserver (SMTP) ist kein gültiger Servername."
            : !Port(imapPort) || !Port(smtpPort) ? "Die Ports müssen zwischen 1 und 65535 liegen."
            : benutzer.Length is 0 or > 254 ? "Der Benutzername fehlt."
            : MailZuordnung.Normalisieren(adresse) is null ? "Die Support-Adresse ist keine gültige E-Mail-Adresse."
            : null;
    }
}
