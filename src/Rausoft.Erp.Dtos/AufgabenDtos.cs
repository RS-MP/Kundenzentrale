namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Meine Aufgaben / mein Bereich (Aufgabenverwaltung Phase 2): alle offenen
// Aufgaben — Vorgangsschritte, manuelle Aufgaben aus der Akte, aus Odoo
// übernommene Aktivitäten. Gesperrte Vorgangsschritte erscheinen erst, wenn
// sie dran sind.
// ---------------------------------------------------------------------------

public record AufgabenUebersicht(
    List<AufgabeZeile> Aufgaben,
    List<AuswahlEintrag> Bereiche,
    int? IchId,
    int? MeinBereichId,
    /// <summary>Gezeigter Bereich (Pool bzw. ganzer Bereich).</summary>
    int? BereichId);

public record AufgabeZeile(
    int Id,
    string Titel,
    string? Art,
    string? Beschreibung,
    int? KundeId,
    string? Kunde,
    string? Kundennummer,
    /// <summary>Maßgebliches Datum: Frist, bei „Wartet auf Kunden" die Wiedervorlage.</summary>
    DateOnly? Faellig,
    /// <summary>"ueberfaellig" · "heute" · "woche" · "spaeter" · "wartet"</summary>
    string Gruppe,
    /// <summary>"offen" · "inarbeit" · "wartet" · "wiedervorlage" · "rueckfrage" · "zurueckgestellt"</summary>
    string Status,
    int? ZustaendigId,
    string? Zustaendig,
    int? BereichId,
    string? Bereich,
    bool IstPool,
    int? VorgangId,
    string? Vorgang,
    string? VorgangHinweis,
    string? Pflichtfeld,
    string? Bezug,
    string Quelle,
    /// <summary>In der Kundenzentrale angelegt, ohne Vorgang (AufgabenRegeln).</summary>
    bool DarfBearbeiten = false,
    /// <summary>Wie <see cref="DarfBearbeiten"/>, dazu angelegt von mir, bei mir oder ich bin Admin.</summary>
    bool DarfLoeschen = false,
    /// <summary>Achtung-Hinweise am Kunden der Aufgabe.</summary>
    List<string>? KundenHinweise = null,
    /// <summary>Was der Betrachter an der Aufgabe darf; leer bei Vorgangsschritten (die pflegt der Vorgang).</summary>
    AufgabeRechte? Rechte = null,
    string? ErstelltVon = null,
    DateTime? ErstelltAm = null,
    /// <summary>An der Aufgabe ist etwas passiert, das der Betrachter noch nicht gesehen hat.</summary>
    bool Neu = false,
    /// <summary>Verlauf an der Aufgabe, das Neueste zuerst.</summary>
    List<AufgabeEreignisEintrag>? Verlauf = null,
    /// <summary>Verkaufschance, zu der die Aufgabe gehört (Aktivität oder Wiedervorlage der Pipeline).</summary>
    int? VerkaufschanceId = null);

/// <summary>
/// Was der Betrachter an einer Aufgabe darf (AufgabenRegeln, Entscheidung 04.12.2026): Den Auftrag
/// ändert und löscht nur, wer ihn angelegt hat; der Zuständige erledigt, verschiebt, gibt weiter
/// oder zurück; alle anderen schreiben höchstens eine Notiz.
/// </summary>
public record AufgabeRechte(bool Auftrag, bool Steuern, bool Erledigen, bool Uebernehmen, bool Loeschen, bool Zurueckgeben, bool Notiz);

/// <summary>Eine Zeile im Verlauf der Aufgabe.</summary>
public record AufgabeEreignisEintrag(DateTime Zeitpunkt, string? Von, string Art, string Text);

/// <summary>Notiz, Rückfrage oder Begründung (beim Zurückgeben) an einer Aufgabe.</summary>
public record AufgabeNotiz(string Text);

/// <summary>
/// Für das Abzeichen in der Navigation: fällig bis heute, bei mir oder unbesetzt in meinem Pool;
/// dazu Aufgaben mit Neuem für mich (neu zugewiesen, geändert, von mir vergeben und erledigt …).
/// </summary>
public record AufgabenZaehler(int FaelligBisHeute, int Ueberfaellig, int Neues = 0);

/// <summary>Ergebnis des Abgleichs mit Odoo (Strang nachziehen, Rechnungen abhaken).</summary>
public record VorgangsAbgleichErgebnis(int StraengeVerknuepft, int SchritteAbgehakt, string? Hinweis);
