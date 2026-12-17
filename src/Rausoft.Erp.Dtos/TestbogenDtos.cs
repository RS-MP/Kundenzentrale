using System.Text.RegularExpressions;

namespace Rausoft.Erp.Dtos;

// ---------- Das Drehbuch als Formular: aus TESTDREHBUCH.md gelesen ----------

/// <summary>Ein Schritt des Drehbuchs — eine Zeile der Tabelle eines Kapitels.</summary>
/// <param name="Nr">Stabile Nummer, z. B. „A3“.</param>
/// <param name="Erklaerung">Hintergrund und Hilfe, im Formular auf Wunsch aufklappbar; leer, wenn keine.</param>
public record DrehbuchSchritt(string Nr, string Aufgabe, string Erwartung, string Erklaerung);

/// <summary>Ein Kapitel („## A · Angebot und Bestellung (Vertrieb)“) mit seinen Schritten.</summary>
/// <param name="Rollen">Der Text in der Klammer der Überschrift — für wen das Kapitel gedacht ist.</param>
/// <param name="Seite">Adresse der Seite in der Kundenzentrale, auf der das Kapitel beginnt (z. B. „rechnungslauf“).</param>
/// <param name="Einleitung">Text vor der Tabelle (Markdown).</param>
/// <param name="Nachsatz">Text nach der Tabelle (Markdown).</param>
public record DrehbuchKapitel(string Kennung, string Titel, string? Rollen, string? Seite, string Einleitung,
    List<DrehbuchSchritt> Schritte, string Nachsatz)
{
    /// <summary>
    /// Ist das Kapitel für jemanden mit diesen Rollen gedacht? Ohne Angabe und bei „alle“: ja. Ein Admin
    /// darf alles, also betrifft ihn auch alles.
    /// </summary>
    public bool Betrifft(IEnumerable<string> rollen)
    {
        if (string.IsNullOrWhiteSpace(Rollen) || Rollen.Contains("alle", StringComparison.OrdinalIgnoreCase))
            return true;
        return rollen.Any(r => r == "Admin" || Rollen.Contains(r, StringComparison.OrdinalIgnoreCase));
    }
}

public record DrehbuchInhalt(string Titel, string Einleitung, List<DrehbuchKapitel> Kapitel, List<HilfeAbschnitt> Anhang)
{
    public IEnumerable<DrehbuchSchritt> AlleSchritte => Kapitel.SelectMany(k => k.Schritte);
}

/// <summary>
/// Liest das Testdrehbuch als Formular. Die Markdown-Datei bleibt die einzige Quelle: Ein Kapitel ist
/// ein Abschnitt „## X · Titel (Rollen)“ mit einer Tabelle, deren Zeilen mit der Schrittnummer
/// beginnen; Spalten: Nr. | Schritt | Das muss zu sehen sein | Erklärung. Die Zeile
/// „**Beginnt auf der Seite:** `adresse`“ gibt dem Kapitel einen Knopf zum Öffnen der Seite.
/// Abschnitte ohne solche Tabelle stehen im Formular als Anhang zum Nachlesen.
/// </summary>
public static partial class Drehbuch
{
    [GeneratedRegex(@"^(?<k>[A-Z]{1,2}) · (?<t>.+?)(?: \((?<r>[^()]+)\))?$")]
    private static partial Regex KapitelKopf();

    [GeneratedRegex(@"^\*\*Beginnt auf der Seite:\*\*\s*`(?<s>[a-z0-9][a-z0-9/-]*)`\s*$")]
    private static partial Regex SeitenZeile();

    [GeneratedRegex(@"^[A-Z]{1,2}\d{1,3}$")]
    private static partial Regex SchrittNr();

    public static DrehbuchInhalt Lesen(string markdown)
    {
        var (titel, einleitung, abschnitte) = HilfeText.Zerlegen(markdown);
        var kapitel = new List<DrehbuchKapitel>();
        var anhang = new List<HilfeAbschnitt>();
        foreach (var abschnitt in abschnitte)
        {
            if (KapitelKopf().Match(abschnitt.Titel) is { Success: true } kopf && KapitelLesen(kopf, abschnitt.Text) is { } k)
                kapitel.Add(k);
            else
                anhang.Add(abschnitt);
        }
        return new DrehbuchInhalt(titel, einleitung, kapitel, anhang);
    }

    private static DrehbuchKapitel? KapitelLesen(Match kopf, string text)
    {
        var vorher = new List<string>();
        var nachher = new List<string>();
        var schritte = new List<DrehbuchSchritt>();
        string? seite = null;
        var tabelleGesehen = false;
        foreach (var zeile in text.Split('\n'))
        {
            var t = zeile.Trim();
            if (t.StartsWith('|'))
            {
                var zellen = t.Trim('|').Split('|').Select(z => z.Trim()).ToArray();
                if (zellen.Length >= 3 && SchrittNr().IsMatch(zellen[0]))
                {
                    schritte.Add(new DrehbuchSchritt(zellen[0], zellen[1], zellen[2], zellen.Length > 3 ? zellen[3] : ""));
                    tabelleGesehen = true;
                    continue;
                }
                // Kopfzeile und Trennlinie der Schritt-Tabelle fallen weg; andere Tabellen bleiben Text
                if (zellen.Length >= 3 && (zellen[0] == "Nr." || zellen.All(z => z.Length > 0 && z.All(c => c is '-' or ':'))))
                    continue;
            }
            if (!tabelleGesehen && SeitenZeile().Match(t) is { Success: true } s)
            {
                seite = s.Groups["s"].Value;
                continue;
            }
            (tabelleGesehen ? nachher : vorher).Add(zeile);
        }
        if (schritte.Count == 0)
            return null;
        return new DrehbuchKapitel(kopf.Groups["k"].Value, kopf.Groups["t"].Value.Trim(),
            kopf.Groups["r"].Success ? kopf.Groups["r"].Value.Trim() : null, seite,
            string.Join("\n", vorher).Trim(), schritte, string.Join("\n", nachher).Trim());
    }
}

// ---------- Der ausgefüllte Bogen ----------

/// <summary>Status eines Schritts im Bogen: „offen“, „passt“, „problem“, „wunsch“, „uebersprungen“.</summary>
public static class TestbogenStand
{
    public const string Offen = "offen", Passt = "passt", Problem = "problem", Wunsch = "wunsch", Uebersprungen = "uebersprungen";

    public static readonly string[] Alle = [Offen, Passt, Problem, Wunsch, Uebersprungen];

    public static string Text(string status) => status switch
    {
        Passt => "passt",
        Problem => "Problem",
        Wunsch => "Wunsch",
        Uebersprungen => "übersprungen",
        _ => "offen",
    };
}

public record TestbogenBildInfo(int Id, string Dateiname, long Groesse);

/// <param name="ErledigtAm">Von einem Admin als bearbeitet abgehakt.</param>
public record TestbogenEintragDto(string Schritt, string Status, string? Bemerkung, DateTime GeaendertAm,
    List<TestbogenBildInfo> Bilder, DateTime? ErledigtAm, string? ErledigtVon, string? Antwort);

/// <param name="DarfAuswerten">Admin: sieht die Rückmeldungen aller.</param>
/// <param name="OffeneRueckmeldungen">Nur für Admins: Rückmeldungen aller, die noch nicht abgehakt sind.</param>
/// <param name="TestkundeAuchBei">Kolleginnen und Kollegen, die denselben Testkunden gewählt haben.</param>
/// <param name="EinleitungGelesenAm">Wann „Gelesen und verstanden“ geklickt wurde — danach steht die Einleitung zugeklappt.</param>
public record TestbogenDto(int? TestkundeId, string? Testkunde, List<string> TestkundeAuchBei, DateTime? EinleitungGelesenAm,
    List<TestbogenEintragDto> Eintraege, bool DarfAuswerten, int OffeneRueckmeldungen);

/// <param name="KundeId">Kunde aus dem Bestand; leer = keiner.</param>
public record TestbogenKundeSetzen(int? KundeId);

/// <summary>Antwort auf die Wahl des Testkunden: sein Name und wer ihn sonst noch gewählt hat.</summary>
public record TestbogenKundeGesetzt(int? TestkundeId, string? Testkunde, List<string> TestkundeAuchBei);

public record TestbogenSchrittSetzen(string Status, string? Bemerkung);

/// <param name="InhaltBase64">Die Bilddatei, Base64-kodiert (höchstens 5 MB).</param>
public record TestbogenBildNeu(string? Dateiname, string InhaltBase64);

/// <summary>Bild samt Inhalt — die Seite zeigt es aus dem Speicher des Browsers, ohne eigene Adresse.</summary>
public record TestbogenBildInhalt(string Dateiname, string Inhaltstyp, string InhaltBase64);

// ---------- Auswertung (Admin) ----------

public record TestbogenRueckmeldung(int Id, string Mitarbeiter, string? Testkunde, string Schritt, string Status,
    string? Bemerkung, DateTime GeaendertAm, List<TestbogenBildInfo> Bilder, DateTime? ErledigtAm, string? ErledigtVon, string? Antwort);

/// <summary>Wie weit jemand ist — Zahl der Schritte je Stand.</summary>
public record TestbogenFortschritt(string Mitarbeiter, string? Testkunde, int Passt, int Probleme, int Wuensche, int Uebersprungen, DateTime? LetzteAenderung);

public record TestbogenAuswertung(List<TestbogenRueckmeldung> Rueckmeldungen, List<TestbogenFortschritt> Fortschritt);

public record TestbogenErledigen(bool Erledigt, string? Antwort);
