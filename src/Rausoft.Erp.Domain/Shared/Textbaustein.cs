using System.Net;
using System.Text.RegularExpressions;

namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// E-Mail-Textbaustein mit Betreff und formatiertem Text (HTML) — übernommen aus den
/// Odoo-Mailvorlagen (mail.template, Entscheidung MP 26.11.2026) oder hier angelegt.
/// Grundlage für „E-Mail vorbereiten" aus der Akte (ANFORDERUNGEN.md, E-Mail); bis dahin
/// lässt sich der Text formatiert in die Zwischenablage kopieren.
/// </summary>
public class Textbaustein
{
    public int Id { get; set; }

    public required string Name { get; set; }
    public string Betreff { get; set; } = "";

    /// <summary>Formatierter Text. Immer durch <see cref="OdooMailvorlage.Saeubern"/> gelaufen; angezeigt wird er nur in einem abgeschotteten Rahmen.</summary>
    public string InhaltHtml { get; set; } = "";

    /// <summary>Wofür der Baustein gedacht ist, z. B. „Angebot / Auftrag" (aus dem Odoo-Modell).</summary>
    public string? Verwendung { get; set; }

    /// <summary>Was bei der Übernahme nicht umgesetzt werden konnte (unbekannte Platzhalter, Bedingungen) — zum Nacharbeiten.</summary>
    public string? Hinweise { get; set; }

    public bool Aktiv { get; set; } = true;

    /// <summary>
    /// Stufe der Pipeline, in die eine offene Verkaufschance rückt, sobald eine Mail mit diesem
    /// Baustein gesendet ist (z. B. „Infomappe“ → Stufe „Infomappe“). Gepflegt wird das an der
    /// Stufe („Stufen einrichten“), nicht am Baustein.
    /// </summary>
    public int? VerkaufsStufeId { get; set; }
    public Rausoft.Erp.Domain.Vertrieb.VerkaufsStufe? VerkaufsStufe { get; set; }

    /// <summary>Odoo mail.template-Id — macht die Übernahme wiederholbar.</summary>
    public int? OdooId { get; set; }
    public string? OdooModell { get; set; }
    /// <summary>Änderungsstand in Odoo (write_date, UTC) bei der letzten Übernahme.</summary>
    public DateTime? OdooStand { get; set; }

    /// <summary>In der Kundenzentrale bearbeitet — die Übernahme überschreibt den Baustein dann nicht mehr.</summary>
    public bool LokalGeaendert { get; set; }

    public DateTime GeaendertAm { get; set; }
    public int? GeaendertVonId { get; set; }
    public Mitarbeiter? GeaendertVon { get; set; }

    /// <summary>
    /// Von einem Admin entfernt (MP 26.11.2026: nicht jede Odoo-Vorlage wird gebraucht). Ein aus
    /// Odoo übernommener Baustein wird nicht gelöscht, sondern bleibt als Merker stehen — sonst
    /// käme er bei der nächsten Übernahme wieder. Entfernte Bausteine sieht niemand mehr; ein
    /// Admin kann sie wiederherstellen. Hier angelegte Bausteine werden wirklich gelöscht.
    /// </summary>
    public DateTime? EntferntAm { get; set; }
    public int? EntferntVonId { get; set; }
    public Mitarbeiter? EntferntVon { get; set; }

    public List<TextbausteinAnhang> Anhaenge { get; set; } = [];
}

/// <summary>
/// Datei, die Odoo mit der Mailvorlage verschickt (z. B. eine Infomappe als PDF). Liegt in der
/// Datenbank, nicht in der Dokumentablage: Die Dateien gehören zu keinem Kunden, sind wenige
/// und klein, und so hat auch das Testsystem sie ohne eigenes Verzeichnis.
/// </summary>
public class TextbausteinAnhang
{
    public int Id { get; set; }

    public int TextbausteinId { get; set; }
    public Textbaustein? Textbaustein { get; set; }

    /// <summary>Dateiname zum Herunterladen, bereits bereinigt (<see cref="Dateinamen.Sicher"/>).</summary>
    public required string Dateiname { get; set; }

    public long Groesse { get; set; }

    public byte[] Inhalt { get; set; } = [];

    /// <summary>Odoo ir.attachment-Id.</summary>
    public int? OdooId { get; set; }

    /// <summary>Stand der Datei in Odoo bei der Übernahme (<see cref="AnhangAbgleich.Stand"/>) — ändert er sich, wird neu geladen.</summary>
    public string? OdooStand { get; set; }

    public DateTime UebernommenAm { get; set; }
}

/// <summary>Anhang einer Odoo-Mailvorlage, wie Odoo ihn beschreibt (ohne Inhalt).</summary>
public sealed record OdooAnhangInfo(int OdooId, string Name, string? MimeTyp, long Groesse, string? Pruefsumme, bool HatDatei);

/// <summary>
/// Was beim Abgleich der Anhänge eines Bausteins mit Odoo zu tun ist. Reine Regel, ohne Odoo
/// und Datenbank prüfbar: laden, was neu oder geändert ist; entfernen, was Odoo nicht mehr
/// anhängt; auslassen, was zu groß, leer oder ein Programm ist — mit Hinweis.
/// </summary>
public static class AnhangAbgleich
{
    public const long MaxBytes = 15 * 1024 * 1024;

    /// <summary>
    /// Dateiarten, die ein Mailprogramm oder Windows ausführen würde. Sie werden nicht
    /// übernommen: Die Anhänge stehen allen Mitarbeitern zum Herunterladen bereit und sollen
    /// an Kunden gehen.
    /// </summary>
    private static readonly HashSet<string> Gesperrt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp",
        ".scr", ".pif", ".cpl", ".hta", ".jar", ".lnk", ".reg", ".dll", ".sys", ".iso", ".img", ".chm",
        ".html", ".htm", ".svg", ".docm", ".xlsm", ".pptm", ".dotm", ".xltm",
    };

    /// <summary>Dateiart, die nicht angenommen wird (nach der Endung) — auch für Anhänge eingehender Mails.</summary>
    public static bool IstGesperrt(string dateiname) => Gesperrt.Contains(Path.GetExtension(dateiname));

    public sealed record Plan(IReadOnlyList<OdooAnhangInfo> Laden, IReadOnlyList<int> EntfernenIds, IReadOnlyList<string> Hinweise);

    /// <summary>Woran eine geänderte Datei erkannt wird: Odoos Prüfsumme, sonst Größe und Name.</summary>
    public static string Stand(OdooAnhangInfo a)
    {
        var stand = !string.IsNullOrWhiteSpace(a.Pruefsumme) ? a.Pruefsumme.Trim() : $"{a.Groesse}:{a.Name}";
        return stand.Length > 300 ? stand[..300] : stand;
    }

    /// <summary>
    /// Dateiname zum Herunterladen. Odoo führt Anhänge oft ohne Endung („Infomappe 3.0“) — dann
    /// kommt sie aus dem Inhaltstyp, damit Windows und Outlook die Datei öffnen können.
    /// </summary>
    public static string Dateiname(OdooAnhangInfo a)
    {
        var name = Dateinamen.Sicher(a.Name, 200, "anhang");
        // Eine Endung hat Buchstaben: „Infomappe 3.0“ endet nicht auf die Dateiart „.0“
        var endeDesNamens = Path.GetExtension(name);
        if (endeDesNamens.Length is > 1 and <= 6 && endeDesNamens.Skip(1).All(char.IsAsciiLetterOrDigit) && endeDesNamens.Any(char.IsAsciiLetter))
            return name;
        return Endungen.TryGetValue((a.MimeTyp ?? "").Trim(), out var endung) ? name + endung : name;
    }

    private static readonly Dictionary<string, string> Endungen = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = ".pdf",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx",
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = ".xlsx",
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation"] = ".pptx",
        ["application/msword"] = ".doc",
        ["application/vnd.ms-excel"] = ".xls",
        ["application/zip"] = ".zip",
        ["image/png"] = ".png",
        ["image/jpeg"] = ".jpg",
        ["text/plain"] = ".txt",
        ["text/html"] = ".html",
        ["image/svg+xml"] = ".svg",
    };

    /// <summary>Warum ein Anhang nicht übernommen wird; leer = er wird übernommen.</summary>
    public static string? Ausschluss(OdooAnhangInfo a) =>
        !a.HatDatei ? $"„{a.Name}“ ist in Odoo nur ein Verweis (Link), keine Datei."
        : Gesperrt.Contains(Path.GetExtension(Dateiname(a))) ? $"„{a.Name}“ wird nicht übernommen (Dateiart nicht zugelassen)."
        : a.Groesse > MaxBytes ? $"„{a.Name}“ ist zu groß ({a.Groesse / (1024 * 1024)} MB, höchstens {MaxBytes / (1024 * 1024)} MB)."
        : null;

    /// <param name="vorhanden">Bereits übernommene Anhänge des Bausteins: Id, Odoo-Id, Stand.</param>
    public static Plan Planen(IEnumerable<(int Id, int? OdooId, string? OdooStand)> vorhanden, IEnumerable<OdooAnhangInfo> inOdoo)
    {
        var hinweise = new List<string>();
        var gewollt = new Dictionary<int, OdooAnhangInfo>();
        foreach (var a in inOdoo)
            if (Ausschluss(a) is { } grund)
                hinweise.Add(grund);
            else
                gewollt[a.OdooId] = a;

        var behalten = new HashSet<int>();
        var entfernen = new List<int>();
        foreach (var v in vorhanden)
        {
            // Doppelte, nicht mehr angehängte und geänderte Dateien gehen; geänderte kommen neu
            if (v.OdooId is { } odooId && gewollt.TryGetValue(odooId, out var a) && v.OdooStand == Stand(a) && behalten.Add(odooId))
                continue;
            entfernen.Add(v.Id);
        }
        return new Plan(gewollt.Values.Where(a => !behalten.Contains(a.OdooId)).ToList(), entfernen, hinweise);
    }
}

/// <summary>Ergebnis der Umsetzung einer Odoo-Mailvorlage.</summary>
public sealed record UmgesetzteVorlage(string Betreff, string Html, IReadOnlyList<string> Hinweise);

/// <summary>
/// Setzt eine Odoo-Mailvorlage in einen Textbaustein um. Die Formatierung (HTML) bleibt,
/// Odoos Platzhalter werden zu {{Platzhaltern}} der Kundenzentrale:
/// <c>&lt;t t-out="object.partner_id.name"/&gt;</c>, <c>{{ object.name }}</c> und das alte
/// <c>${object.name}</c>. Bekannte Felder bekommen einen sprechenden Namen, unbekannte bleiben
/// als <c>{{Odoo: …}}</c> sichtbar stehen und werden als Hinweis gemeldet. Bedingungen und
/// Schleifen (t-if, t-foreach) kann ein Textbaustein nicht — ihr Inhalt bleibt stehen, die
/// Bedingung wird als Hinweis genannt. Reine Textverarbeitung, ohne Odoo prüfbar.
/// </summary>
public static partial class OdooMailvorlage
{
    /// <summary>Odoo-Feld (ohne „object.") → Platzhalter der Kundenzentrale.</summary>
    private static readonly Dictionary<string, string> Bekannt = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = "Beleg.Nummer",
        ["partner_id.name"] = "Kunde.Name",
        ["partner_id.commercial_partner_id.name"] = "Kunde.Firma",
        ["partner_id.email"] = "Kunde.Email",
        ["partner_invoice_id.name"] = "Kunde.Name",
        ["user_id.name"] = "Mitarbeiter.Name",
        ["user_id.signature"] = "Mitarbeiter.Signatur",
        ["user_id.email"] = "Mitarbeiter.Email",
        ["user_id.phone"] = "Mitarbeiter.Telefon",
        ["invoice_user_id.name"] = "Mitarbeiter.Name",
        ["invoice_user_id.signature"] = "Mitarbeiter.Signatur",
        ["company_id.name"] = "Firma.Name",
        ["company_id.email"] = "Firma.Email",
        ["company_id.phone"] = "Firma.Telefon",
        ["amount_total"] = "Beleg.Betrag",
        ["amount_untaxed"] = "Beleg.Netto",
        ["amount_residual"] = "Rechnung.Offen",
        ["date_order"] = "Beleg.Datum",
        ["validity_date"] = "Angebot.GueltigBis",
        ["client_order_ref"] = "Beleg.Kundenreferenz",
        ["invoice_date"] = "Rechnung.Datum",
        ["invoice_date_due"] = "Rechnung.Faellig",
        ["payment_reference"] = "Rechnung.Zahlungsreferenz",
        ["invoice_origin"] = "Rechnung.Auftrag",
    };

    private static readonly Dictionary<string, string> Verwendungen = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sale.order"] = "Angebot / Auftrag",
        ["account.move"] = "Rechnung",
        ["account.payment"] = "Zahlung",
        ["crm.lead"] = "Verkaufschance",
        ["res.partner"] = "Kontakt",
        ["res.users"] = "Benutzerkonto",
        ["project.task"] = "Projektaufgabe",
        ["project.project"] = "Projekt",
        ["helpdesk.ticket"] = "Ticket",
        ["purchase.order"] = "Einkauf",
        ["calendar.event"] = "Termin",
        ["calendar.attendee"] = "Termin",
        ["sign.request"] = "Unterschrift",
    };

    /// <summary>Lesbare Verwendung zum Odoo-Modell; unbekannte Modelle behalten ihren technischen Namen.</summary>
    public static string? Verwendung(string? modell) =>
        string.IsNullOrWhiteSpace(modell) ? null : Verwendungen.GetValueOrDefault(modell.Trim(), modell.Trim());

    /// <summary>Die Anrede als Platzhalter — beim Mailen aus dem gewählten Ansprechpartner berechnet (<c>Ansprechpartner.Briefanrede</c>).</summary>
    public const string BriefanredePlatzhalter = "Briefanrede";

    private const string UnbekanntText = "Unbekannter Platzhalter aus Odoo — bitte von Hand ersetzen: ";
    private const string AnweisungText = "Odoo-Anweisung entfernt: ";

    /// <summary>
    /// Hilfsvariablen, die rausoft in den eigenen Odoo-Vorlagen per t-set anlegt (kein Odoo-Feld).
    /// <c>empfaenger</c> ist dort der Hauptansprechpartner, sonst der Kontakt des Belegs — in der
    /// Kundenzentrale der Ansprechpartner, an den die Mail geht (Entscheidung MP 02.12.2026).
    /// </summary>
    private static readonly Dictionary<string, string> EigeneVariablen = new(StringComparer.OrdinalIgnoreCase)
    {
        ["empfaenger.email"] = "Kunde.Email",
    };

    public static UmgesetzteVorlage Umsetzen(string? betreff, string? bodyHtml)
    {
        var hinweise = new List<string>();
        var html = Saeubern(bodyHtml);

        // 1. Ausgabe-Elemente: <t t-out="…">Beispiel</t> und <span t-out="…">Beispiel</span>
        html = TAusgabe().Replace(html, m => WebUtility.HtmlEncode(Platzhalter(WebUtility.HtmlDecode(m.Groups["x"].Value), hinweise)));
        html = ElementAusgabe().Replace(html, m =>
            $"<{m.Groups["tag"].Value}{m.Groups["davor"].Value}{m.Groups["danach"].Value}>" +
            WebUtility.HtmlEncode(Platzhalter(WebUtility.HtmlDecode(m.Groups["x"].Value), hinweise)) +
            $"</{m.Groups["tag"].Value}>");

        // 2. Steuer-Elemente: <t t-if>, <t t-foreach>, <t t-set> — Hülle weg, Inhalt bleibt.
        //    Bedingungen an gewöhnlichen Elementen (<p t-else="">) laufen denselben Weg.
        var gesetzt = new List<string>();
        html = SteuerElemente(BedingungenEinhuellen(html), hinweise, gesetzt);

        // 3. Steuer-Attribute an gewöhnlichen Elementen (t-if, t-att-href, t-attf-style …)
        html = TAttribut().Replace(html, m =>
        {
            var name = m.Groups["name"].Value.ToLowerInvariant();
            var wert = WebUtility.HtmlDecode(m.Groups["wert"].Value);
            if (name is "t-if" or "t-elif" or "t-else")
                hinweise.Add($"Bedingung entfernt — der Abschnitt steht jetzt immer im Text: {Kurz(name == "t-else" ? "sonst" : wert)}");
            else if (name == "t-foreach")
                hinweise.Add($"Wiederholung entfernt — der Abschnitt steht einmal im Text: {Kurz(wert)}");
            else if (name.StartsWith("t-att"))
                hinweise.Add($"Berechnetes Attribut entfernt ({name[(name.IndexOf('-', 2) + 1)..]}): {Kurz(wert)}");
            return "";
        });

        // 4. Platzhalter im laufenden Text und im Betreff
        html = Inline(html, hinweise, kodiert: true);
        var betreffNeu = Inline(betreff ?? "", hinweise, kodiert: false).Trim();

        // 5. Floskeln: Anrede-Zweige und fest getippte Anrede werden zur Briefanrede,
        //    Handmarken in eckigen Klammern zu offenen Platzhaltern
        html = AnredeBlock().Replace(html, "{{" + BriefanredePlatzhalter + "}},");
        html = FesteAnrede().Replace(html, "{{" + BriefanredePlatzhalter + "}},");
        html = Handmarke().Replace(html, m => m.Groups["x"].Success ? "{{" + m.Groups["x"].Value.Trim() + "}}" : m.Value);

        return new UmgesetzteVorlage(betreffNeu, html.Trim(), Aufgeraeumt(hinweise, gesetzt, html, betreffNeu));
    }

    /// <summary>
    /// Nur Hinweise, die noch etwas bedeuten: Ein unbekannter Platzhalter, der nicht mehr im
    /// Text steht (er gehörte zur ersetzten Anrede), und eine Hilfsvariable, auf die sich nichts
    /// mehr bezieht, brauchen keine Nacharbeit.
    /// </summary>
    private static List<string> Aufgeraeumt(List<string> hinweise, List<string> gesetzt, string html, string betreff)
    {
        var text = WebUtility.HtmlDecode(html) + "\n" + betreff;
        var bleibt = hinweise.Distinct()
            .Where(h => !h.StartsWith(UnbekanntText, StringComparison.Ordinal) || text.Contains(OdooPlatzhalter(h[UnbekanntText.Length..]), StringComparison.Ordinal))
            .ToList();
        var bezug = string.Join('\n', bleibt.Where(h => !h.StartsWith(AnweisungText, StringComparison.Ordinal)));
        return bleibt
            .Where(h => !h.StartsWith(AnweisungText, StringComparison.Ordinal)
                        || !gesetzt.Contains(h[AnweisungText.Length..])
                        || Regex.IsMatch(bezug, $@"(?<![\w.]){Regex.Escape(h[AnweisungText.Length..])}(?!\w)"))
            .ToList();
    }

    private static string OdooPlatzhalter(string ausdruck) => "{{Odoo: " + ausdruck.Replace("{", "").Replace("}", "") + "}}";

    // --- Steuer-Elemente -----------------------------------------------------------------

    private static readonly HashSet<string> OhneInhalt = new(StringComparer.OrdinalIgnoreCase)
    {
        "br", "hr", "img", "input", "meta", "link", "area", "base", "col", "embed", "source", "track", "wbr",
    };

    /// <summary>
    /// Macht aus <c>&lt;p t-else=""&gt;…&lt;/p&gt;</c> ein <c>&lt;t t-else=""&gt;&lt;p&gt;…&lt;/p&gt;&lt;/t&gt;</c>, damit
    /// Bedingungen an gewöhnlichen Elementen wie die an &lt;t&gt; behandelt werden. Findet sich das
    /// Ende des Elements nicht, bleibt es stehen — das Attribut fällt dann in Schritt 3 mit Hinweis.
    /// </summary>
    private static string BedingungenEinhuellen(string html)
    {
        var pos = 0;
        while (ElementBedingung().Match(html, pos) is { Success: true } m)
        {
            var tag = m.Groups["tag"].Value;
            var nachTag = m.Index + m.Length;
            var ende = tag.Equals("t", StringComparison.OrdinalIgnoreCase) ? -1
                : m.Value.EndsWith("/>", StringComparison.Ordinal) || OhneInhalt.Contains(tag) ? nachTag
                : ElementEnde(html, nachTag, tag);
            if (ende < 0)
            {
                pos = nachTag;
                continue;
            }
            var offen = $"<{tag}{m.Groups["davor"].Value}{m.Groups["danach"].Value}>";
            var bedingung = $"<t {m.Groups["name"].Value.ToLowerInvariant()}=\"{m.Groups["wert"].Value}\">";
            html = html[..m.Index] + bedingung + offen + html[nachTag..ende] + "</t>" + html[ende..];
            // hinter dem neuen Anfang weiter: Bedingungen im Inneren kommen auch noch dran
            pos = m.Index + bedingung.Length + offen.Length;
        }
        return html;
    }

    /// <summary>Stelle hinter dem schließenden Tag, das zu einem bei <paramref name="ab"/> geöffneten Element gehört; -1, wenn es fehlt.</summary>
    private static int ElementEnde(string html, int ab, string tag)
    {
        var tiefe = 1;
        foreach (Match m in Regex.Matches(html[ab..], $@"<(?<zu>/)?{Regex.Escape(tag)}(?:\s[^>]*)?>", Optionen))
        {
            if (m.Groups["zu"].Success)
                tiefe--;
            else if (!m.Value.EndsWith("/>", StringComparison.Ordinal))
                tiefe++;
            if (tiefe == 0)
                return ab + m.Index + m.Length;
        }
        return -1;
    }

    /// <summary>Ein geöffnetes &lt;t&gt;-Element mit dem, was bisher in ihm steht.</summary>
    private sealed class Rahmen(string element)
    {
        public string Element { get; } = element;
        public System.Text.StringBuilder Inhalt { get; } = new();
        public List<string> Hinweise { get; } = [];

        /// <summary>Länge von <see cref="Inhalt"/> direkt hinter einem Zweig, der nur die Signatur ausgibt; -1 = keiner.</summary>
        public int NachSignatur { get; set; } = -1;
    }

    /// <summary>
    /// Löst die &lt;t&gt;-Elemente auf: Die Hülle fällt weg, der Inhalt bleibt. Einen Hinweis gibt es
    /// nur, wo sich dadurch am Text etwas ändert. Keinen braucht ein Zweig ohne sichtbaren Inhalt
    /// (er setzt nur Hilfsvariablen), ein Zweig, der nur eine Anrede enthält (sie wird zur
    /// Briefanrede), und Odoos „Signatur, sonst Name“ am Schluss: Dort bleibt die Signatur, und
    /// der Name entfällt — ohne hinterlegte Signatur setzt die Kundenzentrale den Namen ein.
    /// </summary>
    private static string SteuerElemente(string html, List<string> hinweise, List<string> gesetzt)
    {
        var stapel = new Stack<Rahmen>();
        stapel.Push(new Rahmen(""));
        var pos = 0;
        foreach (Match m in TSteuer().Matches(html))
        {
            stapel.Peek().Inhalt.Append(html, pos, m.Index - pos);
            pos = m.Index + m.Length;
            if (m.Value.StartsWith("</", StringComparison.Ordinal))
            {
                if (stapel.Count > 1)
                    Schliessen(stapel, gesetzt);
            }
            else if (m.Value.EndsWith("/>", StringComparison.Ordinal))
            {
                // ohne Inhalt: Nur eine Anweisung (t-set, t-call) ist einen Hinweis wert
                if (Anweisung(m.Value, gesetzt) is { } hinweis)
                    stapel.Peek().Hinweise.Add(hinweis);
            }
            else
            {
                stapel.Push(new Rahmen(m.Value));
            }
        }
        stapel.Peek().Inhalt.Append(html, pos, html.Length - pos);
        while (stapel.Count > 1)
            Schliessen(stapel, gesetzt);
        var wurzel = stapel.Pop();
        hinweise.AddRange(wurzel.Hinweise);
        return wurzel.Inhalt.ToString();
    }

    private static void Schliessen(Stack<Rahmen> stapel, List<string> gesetzt)
    {
        var rahmen = stapel.Pop();
        var eltern = stapel.Peek();
        var inhalt = rahmen.Inhalt.ToString();
        var sichtbar = Sichtbar(inhalt);
        var wenn = Regex.Match(rahmen.Element, @"\st-(?<art>if|elif)\s*=\s*""(?<w>[^""]*)""", RegexOptions.IgnoreCase);
        var sonst = !wenn.Success && rahmen.Element.Contains("t-else", StringComparison.OrdinalIgnoreCase);
        string? hinweis = null;
        var nurSignatur = false;
        var weglassen = false;
        if (wenn.Success || sonst)
        {
            var folgezweig = sonst || wenn.Groups["art"].Value.Equals("elif", StringComparison.OrdinalIgnoreCase);
            if (sichtbar == "{{Mitarbeiter.Signatur}}")
                nurSignatur = true;
            else if (folgezweig && sichtbar == "{{Mitarbeiter.Name}}" && eltern.NachSignatur >= 0
                     && string.IsNullOrWhiteSpace(eltern.Inhalt.ToString(eltern.NachSignatur, eltern.Inhalt.Length - eltern.NachSignatur)))
                weglassen = true;
            else if (sichtbar.Length > 0 && !NurAnrede().IsMatch(sichtbar))
                hinweis = $"Bedingung entfernt — der Abschnitt steht jetzt immer im Text: {Kurz(sonst ? "sonst" : WebUtility.HtmlDecode(wenn.Groups["w"].Value))}";
        }
        else if (Regex.Match(rahmen.Element, @"t-foreach\s*=\s*""(?<w>[^""]*)""", RegexOptions.IgnoreCase) is { Success: true } je)
        {
            hinweis = $"Wiederholung entfernt — der Abschnitt steht einmal im Text: {Kurz(WebUtility.HtmlDecode(je.Groups["w"].Value))}";
        }
        else
        {
            hinweis = Anweisung(rahmen.Element, gesetzt);
        }

        // Reihenfolge wie im Text: erst das Element selbst, dann was in ihm stand
        if (hinweis is not null)
            eltern.Hinweise.Add(hinweis);
        eltern.Hinweise.AddRange(rahmen.Hinweise);
        if (!weglassen)
            eltern.Inhalt.Append(inhalt);
        eltern.NachSignatur = nurSignatur ? eltern.Inhalt.Length : -1;
    }

    /// <summary>Hinweis zu t-set und t-call; die Namen gesetzter Hilfsvariablen werden gemerkt (<see cref="Aufgeraeumt"/>).</summary>
    private static string? Anweisung(string element, List<string> gesetzt)
    {
        if (Regex.Match(element, @"t-(?<art>set|call)\s*=\s*""(?<w>[^""]*)""", RegexOptions.IgnoreCase) is not { Success: true } m)
            return null;
        var name = Kurz(WebUtility.HtmlDecode(m.Groups["w"].Value));
        if (m.Groups["art"].Value.Equals("set", StringComparison.OrdinalIgnoreCase))
            gesetzt.Add(name);
        return AnweisungText + name;
    }

    /// <summary>Was vom HTML zu lesen ist: ohne Tags, Leerraum zusammengezogen.</summary>
    private static string Sichtbar(string html) =>
        Leerraum().Replace(WebUtility.HtmlDecode(Tag().Replace(html, " ")).Replace(' ', ' '), " ").Trim();

    /// <summary>
    /// Entfernt alles Ausführbare aus fremdem HTML: Skripte, eingebettete Inhalte, Formulare,
    /// Ereignis-Attribute und javascript:-Verweise. Schutz in der Tiefe — angezeigt wird der
    /// Text zusätzlich nur in einem abgeschotteten Rahmen (iframe sandbox).
    /// </summary>
    public static string Saeubern(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return "";
        var sauber = html;
        string vorher;
        do
        {
            // wiederholen, bis sich nichts mehr ändert — sonst setzt „<scr<script>ipt>" sich neu zusammen
            vorher = sauber;
            sauber = Kommentar().Replace(sauber, "");
            sauber = GefaehrlicherBlock().Replace(sauber, "");
            sauber = GefaehrlichesElement().Replace(sauber, "");
            sauber = EreignisAttribut().Replace(sauber, "");
            sauber = SkriptVerweis().Replace(sauber, "${attr}=\"#\"");
        } while (sauber != vorher);
        return sauber;
    }

    /// <summary>Ein Odoo-Ausdruck als Platzhalter der Kundenzentrale.</summary>
    public static string Platzhalter(string ausdruck, List<string> hinweise)
    {
        var a = ausdruck.Trim();
        // „… or ''" ist Odoos Schutz vor leeren Feldern
        a = OderLeer().Replace(a, "").Trim();
        while (a.StartsWith('(') && a.EndsWith(')'))
            a = a[1..^1].Trim();
        // format_date(object.x), format_amount(object.x, object.currency_id), format_datetime(…)
        if (Formatierung().Match(a) is { Success: true } f)
            a = f.Groups["feld"].Value;
        if (a.StartsWith("user.", StringComparison.Ordinal))
            a = "object.user_id." + a["user.".Length..];
        if (Feldpfad().IsMatch(a) && Bekannt.TryGetValue(a["object.".Length..], out var name))
            return "{{" + name + "}}";
        if (EigeneVariablen.TryGetValue(a, out var eigen))
            return "{{" + eigen + "}}";
        hinweise.Add(UnbekanntText + Kurz(ausdruck.Trim()));
        return OdooPlatzhalter(Kurz(ausdruck.Trim()));
    }

    private static string Inline(string text, List<string> hinweise, bool kodiert)
    {
        string Ersetzen(Match m)
        {
            var roh = kodiert ? WebUtility.HtmlDecode(m.Groups["x"].Value) : m.Groups["x"].Value;
            var p = Platzhalter(roh, hinweise);
            return kodiert ? WebUtility.HtmlEncode(p) : p;
        }
        text = Geschweift().Replace(text, m => m.Groups["x"].Value.TrimStart().StartsWith("Odoo:", StringComparison.Ordinal)
            || Bekannt.ContainsValue(m.Groups["x"].Value.Trim()) ? m.Value : Ersetzen(m));
        return Dollar().Replace(text, Ersetzen);
    }

    private static string Kurz(string text) => text.Length <= 120 ? text : text[..119] + "…";

    private const RegexOptions Optionen = RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant;

    /// <summary>
    /// Eine Anrede-Zeile, wie sie in den eigenen Odoo-Vorlagen als Zweig einer Bedingung steht:
    /// „Sehr geehrter Herr {{…}},“, „Sehr geehrte Frau {{…}},“, „Sehr geehrte Damen und Herren,“,
    /// „Guten Tag {{…}},“ oder „Hallo {{…}},“.
    /// </summary>
    private const string AnredeZeile =
        @"(?:Sehr\s+geehrte[rs]?\s+(?:Damen\s+und\s+Herren|(?:Herr|Frau)(?:\s+\{\{[^{}]*\}\})?)|(?:Guten\s+Tag|Hallo)\s+\{\{[^{}]*\}\})\s*,";

    /// <summary>Von Hand zu ersetzende Anrede: „Sehr geehrte Frau / sehr geehrter Herr [Nachname]“.</summary>
    private const string FesteAnredeKern =
        @"Sehr\s+geehrter?\s+(?:Frau|Herr)\s*/\s*sehr\s+geehrter?\s+(?:Herr|Frau)\s+\[[^\[\]<>]{1,40}\]";

    /// <summary>Mindestens zwei Anrede-Zeilen hintereinander — die Zweige einer aufgelösten Bedingung. Eine einzelne Anrede bleibt, wie sie geschrieben ist.</summary>
    [GeneratedRegex(AnredeZeile + @"(?:(?:\s|<br\s*/?>)*" + AnredeZeile + ")+", Optionen)]
    private static partial Regex AnredeBlock();

    [GeneratedRegex(@"^(?:" + AnredeZeile + @"\s*)+$", Optionen)]
    private static partial Regex NurAnrede();

    /// <summary>Mit oder ohne die farbige Hervorhebung, die an die Handarbeit erinnern sollte.</summary>
    [GeneratedRegex(@"<span[^>]*>\s*" + FesteAnredeKern + @"\s*</span>\s*,|" + FesteAnredeKern + @"\s*,", Optionen)]
    private static partial Regex FesteAnrede();

    /// <summary>
    /// Handmarke im Text wie „[Keeper-Einmal-Link einfügen]“: beginnt groß, steht nicht in einem
    /// Tag und nicht in einem Platzhalter. Als offener Platzhalter geht die Mail nicht hinaus,
    /// bevor die Marke ersetzt ist.
    /// </summary>
    [GeneratedRegex(@"<[^>]*>|\{\{[^{}]*\}\}|\[(?<x>[A-ZÄÖÜ][^\[\]<>{}]{2,59})\]", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Handmarke();

    [GeneratedRegex(@"<(?<tag>[a-z][a-z0-9]*)(?<davor>(?:\s[^>]*?)?)\s(?<name>t-(?:if|elif|else))(?:\s*=\s*""(?<wert>[^""]*)"")?(?<danach>[^>]*?)/?>", Optionen)]
    private static partial Regex ElementBedingung();

    [GeneratedRegex(@"<[^>]*>", Optionen)]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+", Optionen)]
    private static partial Regex Leerraum();

    [GeneratedRegex(@"<t\s[^>]*?t-(?:out|esc|raw|field)\s*=\s*""(?<x>[^""]*)""[^>]*?(?:/>|>.*?</t>)", Optionen)]
    private static partial Regex TAusgabe();

    [GeneratedRegex(@"<(?<tag>[a-z][a-z0-9]*)(?<davor>(?:\s[^>]*?)?)\st-(?:out|esc|raw|field)\s*=\s*""(?<x>[^""]*)""(?<danach>[^>]*?)(?:/>|>.*?</\k<tag>>)", Optionen)]
    private static partial Regex ElementAusgabe();

    [GeneratedRegex(@"<t(?:\s[^>]*)?/?>|</t\s*>", Optionen)]
    private static partial Regex TSteuer();

    [GeneratedRegex(@"\s(?<name>t-(?:if|elif|else|foreach|as|set|value|att-[\w:-]+|attf-[\w:-]+|att|options[\w-]*))(?:\s*=\s*""(?<wert>[^""]*)"")?", Optionen)]
    private static partial Regex TAttribut();

    [GeneratedRegex(@"\{\{(?<x>[^{}]*)\}\}", Optionen)]
    private static partial Regex Geschweift();

    [GeneratedRegex(@"\$\{(?<x>[^{}]*)\}", Optionen)]
    private static partial Regex Dollar();

    [GeneratedRegex(@"\s+or\s+(?:''|""""|'[^']*'|""[^""]*"")\s*$", Optionen)]
    private static partial Regex OderLeer();

    [GeneratedRegex(@"^format_(?:date|datetime|amount|time)\(\s*(?<feld>object\.[\w.]+)\s*(?:,.*)?\)$", Optionen)]
    private static partial Regex Formatierung();

    [GeneratedRegex(@"^object\.[\w.]+$", Optionen)]
    private static partial Regex Feldpfad();

    [GeneratedRegex(@"<!--.*?-->", Optionen)]
    private static partial Regex Kommentar();

    [GeneratedRegex(@"<(?<tag>script|iframe|object|embed|applet|noscript)\b[^>]*>.*?</\k<tag>\s*>", Optionen)]
    private static partial Regex GefaehrlicherBlock();

    [GeneratedRegex(@"</?(?:script|iframe|object|embed|applet|form|input|button|textarea|select|option|meta|link|base|frame|frameset|noscript)\b[^>]*>", Optionen)]
    private static partial Regex GefaehrlichesElement();

    [GeneratedRegex(@"\son[a-z]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", Optionen)]
    private static partial Regex EreignisAttribut();

    [GeneratedRegex(@"(?<attr>href|src|action|xlink:href)\s*=\s*(?:""\s*(?:javascript|vbscript|data\s*:\s*text/html)[^""]*""|'\s*(?:javascript|vbscript|data\s*:\s*text/html)[^']*'|(?:javascript|vbscript):[^\s>]*)", Optionen)]
    private static partial Regex SkriptVerweis();
}
