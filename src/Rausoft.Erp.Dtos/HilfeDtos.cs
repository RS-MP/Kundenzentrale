namespace Rausoft.Erp.Dtos;

/// <summary>Ein Hilfe-Dokument der App (Anleitung, Testdrehbuch) — der Text ist Markdown.</summary>
/// <param name="Dateiname">Name beim Herunterladen, z. B. „Kundenzentrale-Anleitung.md“.</param>
public record HilfeDokument(string Schluessel, string Titel, string Beschreibung, string Dateiname);

public record HilfeInhalt(HilfeDokument Dokument, string Markdown);

/// <summary>Überschrift und Text eines Abschnitts („## …“) — so zerlegt die Hilfe-Seite ein Dokument.</summary>
public record HilfeAbschnitt(string Anker, string Titel, string Text);

/// <summary>Zerlegt ein Hilfe-Dokument in seine Abschnitte; liegt hier, damit es ohne Frontend prüfbar ist.</summary>
public static class HilfeText
{
    /// <returns>Der Text vor dem ersten „## “ (Einleitung) und die Abschnitte danach.</returns>
    public static (string Titel, string Einleitung, List<HilfeAbschnitt> Abschnitte) Zerlegen(string markdown)
    {
        var titel = "";
        var einleitung = new List<string>();
        var abschnitte = new List<HilfeAbschnitt>();
        string? aktuell = null;
        var text = new List<string>();
        var anker = new HashSet<string>();

        void Schliessen()
        {
            if (aktuell is null)
                return;
            var a = Anker(aktuell);
            for (var n = 2; !anker.Add(a); n++)
                a = $"{Anker(aktuell)}-{n}";
            abschnitte.Add(new HilfeAbschnitt(a, aktuell, Fliessen(text)));
            text.Clear();
        }

        foreach (var roh in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            // Zitatzeilen („> …“) sind in der Anleitung Hinweise — als normaler Text zeigen
            var zeile = roh.StartsWith("> ") ? roh[2..] : roh == ">" ? "" : roh;
            if (zeile.StartsWith("## "))
            {
                Schliessen();
                aktuell = zeile[3..].Trim();
            }
            else if (aktuell is null && zeile.StartsWith("# ") && titel.Length == 0)
                titel = zeile[2..].Trim();
            else if (zeile.Trim() == "---")
                (aktuell is null ? einleitung : text).Add("");
            else
                (aktuell is null ? einleitung : text).Add(zeile);
        }
        Schliessen();
        return (titel, Fliessen(einleitung), abschnitte);
    }

    /// <summary>
    /// Die Dateien sind im Editor nach rund 90 Zeichen umbrochen; auf der Seite soll ein Absatz oder ein
    /// Listenpunkt aber als eine Zeile fließen. Fügt Fortsetzungszeilen wieder an — Überschriften,
    /// Listenanfänge, Tabellen und Codeblöcke bleiben eigene Zeilen.
    /// </summary>
    public static string Fliessen(IEnumerable<string> zeilen)
    {
        var ergebnis = new List<string>();
        var imCode = false;
        foreach (var zeile in zeilen)
        {
            var t = zeile.Trim();
            if (t.StartsWith("```"))
            {
                imCode = !imCode;
                ergebnis.Add(zeile);
                continue;
            }
            var vorher = ergebnis.Count > 0 ? ergebnis[^1].Trim() : "";
            var eigeneZeile = imCode || t.Length == 0 || vorher.Length == 0 || Blockanfang(t)
                              || vorher.StartsWith('#') || vorher.StartsWith('|') || vorher.StartsWith("```");
            if (eigeneZeile)
                ergebnis.Add(zeile);
            else
                ergebnis[^1] = ergebnis[^1].TrimEnd() + " " + t;
        }
        return string.Join("\n", ergebnis).Trim();
    }

    /// <summary>Beginnt hier etwas Neues — Überschrift, Listenpunkt, Tabellenzeile?</summary>
    private static bool Blockanfang(string t) =>
        t.StartsWith('#') || t.StartsWith('|') || t.StartsWith("- ") || t.StartsWith("* ")
        || (t.Length > 2 && char.IsAsciiDigit(t[0]) && t.TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').StartsWith(". "));

    /// <summary>Sprungmarke aus einer Überschrift: „Gutschrift und Storno“ → „gutschrift-und-storno“.</summary>
    public static string Anker(string ueberschrift)
    {
        var s = ueberschrift.ToLowerInvariant().Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var zeichen = s.Select(z => char.IsAsciiLetterOrDigit(z) ? z : '-').ToArray();
        return string.Join("-", new string(zeichen).Split('-', StringSplitOptions.RemoveEmptyEntries));
    }
}
