namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Kundenmail aus der Akte (ANFORDERUNGEN.md, „E-Mail aus der Akte“): Die
// Kundenzentrale stellt die Mail zusammen; ins Postfach kommt sie über den Browser
// des Mitarbeiters (Microsoft Graph) — als Entwurf zum Öffnen oder direkt gesendet.
// ---------------------------------------------------------------------------

/// <summary>Was das Fenster „E-Mail“ zum Kunden anbietet.</summary>
/// <param name="Umgeleitet">Testsystem oder Probebetrieb: Mails gehen nicht an den Kunden.</param>
/// <param name="Umleitung">Dorthin gehen sie stattdessen; leer = es wird nichts angelegt.</param>
/// <param name="UmleitungHinweis">Erklärung für den Mitarbeiter, oben im Fenster.</param>
public record MailAuswahl(
    int KundeId,
    string Kunde,
    List<MailAnsprechpartner> Ansprechpartner,
    List<MailBaustein> Bausteine,
    bool HatSignatur,
    bool Umgeleitet,
    string? Umleitung,
    string? UmleitungHinweis,
    List<MailVertragsdokument>? Vertragsdokumente = null);

/// <summary>Vertrags-PDF des Kunden, das sich an die Mail hängen lässt — je Bestandteil die neueste Fassung.</summary>
/// <param name="UnterzeichnetAm">Gesetzt, wenn am Bestandteil die Unterschrift erfasst ist.</param>
public record MailVertragsdokument(
    int DokumentId, int VertragId, string Vertragsnummer, string? Bezeichnung, string Titel, string Dateiname,
    DateTime ErstelltAm, bool Entwurf, DateOnly? UnterzeichnetAm);

/// <summary>
/// Unter welchem Namen ein Vertrags-PDF an der Mail hängt. In der Ablage heißen die Dateien nach
/// der Kundennummer („25774.pdf“, „25774-1.pdf“) — bekommt der Kunde Lizenzvertrag, AVV und
/// Datenvertrag in einer Mail, muss er sie am Namen unterscheiden können (MP 03.12.2026).
/// Reine Regel, ohne Oberfläche prüfbar.
/// </summary>
public static class MailAnhangName
{
    private const string Verboten = "\\/:*?\"<>|";

    /// <summary>Titel des Dokuments als Dateiname („AVV.pdf“); ohne brauchbaren Titel der Name aus der Ablage.</summary>
    public static string Fuer(string? titel, string dateiname)
    {
        var sauber = new string((titel ?? "").Where(c => !char.IsControl(c) && !Verboten.Contains(c)).ToArray()).Trim(' ', '.');
        if (sauber.Length == 0)
            return dateiname;
        if (sauber.Length > 120)
            sauber = sauber[..120].TrimEnd(' ', '.');
        return sauber.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? sauber : sauber + ".pdf";
    }

    /// <summary>Gleiche Namen in einer Mail bekommen eine Nummer: „AVV.pdf“, „AVV (2).pdf“.</summary>
    public static List<string> Eindeutig(IEnumerable<string> namen)
    {
        var vergeben = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ergebnis = new List<string>();
        foreach (var name in namen)
        {
            var punkt = name.LastIndexOf('.');
            var (stamm, endung) = punkt > 0 ? (name[..punkt], name[punkt..]) : (name, "");
            var frei = name;
            for (var n = 2; !vergeben.Add(frei); n++)
                frei = $"{stamm} ({n}){endung}";
            ergebnis.Add(frei);
        }
        return ergebnis;
    }
}


public record MailAnsprechpartner(int Id, string Name, string Email);

/// <param name="Stufe">Stufe der Pipeline, in die eine offene Verkaufschance des Kunden nach dem Senden rückt.</param>
public record MailBaustein(int Id, string Name, string? Verwendung, int Anhaenge, string? Stufe = null);

/// <param name="An">Eingabe des Mitarbeiters; mehrere Adressen mit Semikolon oder Komma.</param>
/// <param name="Freitext">Eigener Text (Klartext), steht über dem Baustein.</param>
/// <param name="KundeId">0 = Mail an den Kontakt einer Verkaufschance ohne Kunden (<paramref name="VerkaufschanceId"/>).</param>
public record MailZusammenstellen(
    int KundeId, int? AnsprechpartnerId, int? TextbausteinId, string? An, string? Cc, string? Betreff, string? Freitext, bool MitSignatur,
    int? VerkaufschanceId = null);

/// <summary>Die fertige Mail, so wie sie ins Postfach geht.</summary>
/// <param name="An">Wirkliche Empfänger — im Testsystem die Umleitungsadresse.</param>
/// <param name="OffenePlatzhalter">Solange hier etwas steht, lässt sich die Mail nicht direkt senden.</param>
/// <param name="Hinweise">Ungültige Adressen, Umleitung im Testsystem, fehlende Signatur.</param>
public record MailFertig(
    List<string> An, List<string> Cc, string Betreff, string Html,
    List<string> OffenePlatzhalter, List<MailAnhang> Anhaenge, List<string> Hinweise);

public record MailAnhang(int Id, string Dateiname, long Groesse);

/// <summary>Meldung des Browsers: Die Mail liegt jetzt im Postfach (als Entwurf oder gesendet).</summary>
public record MailAngelegt(
    int KundeId, int? AnsprechpartnerId, int? TextbausteinId, List<string> An, List<string>? Cc, string Betreff, string Html,
    List<string>? Anhaenge, string GraphId, string? NachrichtenKennung, bool Gesendet,
    // Angehängte Vertragsdokumente — damit später feststeht, welchen Entwurf der Kunde bekommen hat
    List<int>? VertragsdokumentIds = null,
    // Von der Seite einer Verkaufschance aus geschrieben
    int? VerkaufschanceId = null);

/// <summary>Was aus einem Entwurf geworden ist — mit der wirklich gesendeten Fassung.</summary>
/// <param name="Stand">„gesendet“, „geloescht“ oder „entwurf“ (unverändert).</param>
public record MailStand(
    string Stand, DateTime? GesendetAm, string? Betreff, string? Html, List<string>? An, List<string>? Cc, string? NachrichtenKennung);

/// <summary>Eigener Entwurf, der noch nicht als gesendet bekannt ist.</summary>
public record MailOffen(int Id, string GraphId, int KundeId, string Kunde, string Betreff, string An, DateTime AngelegtAm);

/// <summary>Der angemeldete Mitarbeiter über sich selbst (Seite „Meine Einstellungen“).</summary>
/// <param name="Email">Leer, wenn am Benutzer keine echte Adresse hinterlegt ist.</param>
public record IchInfo(string Anzeigename, string? Email, string? WindowsKonto, string? Bereich, List<string> Rollen);

public record MailSignatur(string Html);

/// <param name="Hinweis">Warum nichts gefunden wurde; leer bei Erfolg.</param>
public record MailSignaturAusOdoo(string? Html, string? Hinweis);
