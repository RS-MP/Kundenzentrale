namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// E-Mail-Textbausteine (ANFORDERUNGEN.md, E-Mail): Betreff + formatierter Text,
// übernommen aus den Odoo-Mailvorlagen oder hier angelegt; mit den Dateien, die
// Odoo an die Vorlage hängt.
// ---------------------------------------------------------------------------

/// <param name="Entfernt">Nur für Admins: entfernte Bausteine, zum Wiederherstellen.</param>
public record TextbausteinUebersicht(List<TextbausteinZeile> Bausteine, bool DarfPflegen, List<TextbausteinEntfernt>? Entfernt = null);

public record TextbausteinZeile(
    int Id, string Name, string Betreff, string? Verwendung, bool Aktiv, bool AusOdoo, bool LokalGeaendert,
    bool HatHinweise, DateTime GeaendertAm, int Anhaenge = 0);

public record TextbausteinEntfernt(int Id, string Name, string? Verwendung, DateTime EntferntAm, string? EntferntVon);

public record TextbausteinAnhangZeile(int Id, string Dateiname, long Groesse);

/// <param name="Hinweise">Was bei der Übernahme aus Odoo nicht umgesetzt werden konnte.</param>
public record TextbausteinDetail(
    int Id, string Name, string Betreff, string InhaltHtml, string? Verwendung, List<string> Hinweise, bool Aktiv,
    bool AusOdoo, bool LokalGeaendert, DateTime GeaendertAm, string? GeaendertVon, List<TextbausteinAnhangZeile>? Anhaenge = null);

public record TextbausteinSpeichern(string Name, string Betreff, string InhaltHtml, string? Verwendung, bool Aktiv);

/// <param name="Entfernt">Vorlagen, die hier entfernt wurden und deshalb nicht wieder übernommen werden.</param>
/// <param name="AnhaengeNeu">Neu oder geändert übernommene Dateien (im Probelauf: die es wären).</param>
/// <param name="AnhangHinweise">Dateien, die nicht übernommen wurden, mit Grund.</param>
/// <param name="System">Odoo-Systemvorlagen, die nicht übernommen werden (Regel „eigene Vorlage“).</param>
/// <param name="Vorlagen">Jede Vorlage aus Odoo mit Herkunft und Begründung — „bleibt“ oder „fällt weg“.</param>
/// <param name="HerkunftLesbar">Falsch, wenn Odoo die Herkunft nicht herausgibt: Dann wird nicht gefiltert.</param>
public record TextbausteinUebernahme(
    bool Probelauf, int Gelesen, int Neu, int Aktualisiert, int Unveraendert, int LokalGeaendert, int MitHinweisen, string? Hinweis,
    int Entfernt = 0, int AnhaengeNeu = 0, int AnhaengeEntfernt = 0, List<string>? AnhangHinweise = null,
    int System = 0, List<TextbausteinHerkunft>? Vorlagen = null, bool HerkunftLesbar = true);

/// <summary>Eine Odoo-Mailvorlage im Ergebnis von Probelauf und Übernahme.</summary>
/// <param name="Herkunft">„eigen“, „angepasst“, „system“ oder „unbekannt“.</param>
/// <param name="Grund">Woran die Herkunft erkannt wurde, in einem Satzteil.</param>
/// <param name="Bleibt">Wird als Textbaustein übernommen; falsch = Odoo-Systemvorlage.</param>
/// <param name="BausteinId">Der schon vorhandene Textbaustein dazu, falls es einen gibt.</param>
/// <param name="Entfernt">Der Baustein ist hier bereits entfernt.</param>
public record TextbausteinHerkunft(
    int OdooId, string Name, string? Verwendung, string Herkunft, string Grund, bool Bleibt,
    int? BausteinId, bool LokalGeaendert, bool Entfernt);

/// <summary>„Systemvorlagen aufräumen“: die angehakten Bausteine entfernen (wiederherstellbar).</summary>
public record TextbausteinAufraeumen(List<int> Ids);

/// <summary>
/// Platzhalter, die die Kundenzentrale beim Mailen selbst füllt — im Editor als Knöpfe.
/// Ein Test hält die Liste mit dem gleich, was beim Mailen wirklich gefüllt wird.
/// </summary>
public static class TextbausteinVariablen
{
    public sealed record Variable(string Name, string Bedeutung);

    public static readonly IReadOnlyList<Variable> Alle =
    [
        new("Briefanrede", "Anrede aus dem gewählten Ansprechpartner: „Sehr geehrte Frau Dr. Muster“ oder „Sehr geehrter Herr Muster“; ohne Ansprechpartner oder ohne Anrede „Sehr geehrte Damen und Herren“. Das Komma steht im Text."),
        new("Kunde.Firma", "Firmenname des Kunden"),
        new("Kunde.Name", "Vor- und Nachname des Ansprechpartners, sonst die Firma"),
        new("Kunde.Email", "E-Mail-Adresse des Ansprechpartners"),
        new("Kunde.Kundennummer", "Kundennummer"),
        new("Mitarbeiter.Name", "Dein Name"),
        new("Mitarbeiter.Email", "Deine E-Mail-Adresse"),
        new("Mitarbeiter.Signatur", "Deine Signatur; ist keine hinterlegt, dein Name"),
    ];
}
