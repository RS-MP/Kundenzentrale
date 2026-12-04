namespace Rausoft.Erp.Dtos;

/// <summary>
/// Beteiligte Person in der Akte. <paramref name="Schluessel"/>: „m:5" (Mitarbeiter),
/// „a:7" (Ansprechpartner) oder „n:Name" (nur Name bekannt) — auch Filter „Wer mit wem".
/// <paramref name="Zusatz"/>: Bereich (rausoft) bzw. Funktion/Position (Kunde).
/// </summary>
public record AktePerson(string Schluessel, string Name, string? Zusatz);

/// <summary>Kopf der Akte: was lief in den letzten <paramref name="Tage"/> Tagen, wer mit wem.</summary>
public record AkteUeberblick(
    int Tage,
    int Kontakte,
    LetzterKontakt? Letzter,
    List<AktePerson> Rausoft,
    List<AktePerson> Kunde,
    List<GespraechsZelle> Zellen,
    int AufgabenOffen,
    int AufgabenUeberfaellig,
    int VereinbarungenOffen,
    /// <summary>Die letzten Gespräche mit Betreff — worum ging es zuletzt?</summary>
    List<KontaktZeile>? Letzte = null,
    /// <summary>Je Ansprechpartner beim Kunden: wie oft, wann zuletzt, mit wem bei uns.</summary>
    List<PersonKontakt>? JePerson = null);

public record KontaktZeile(int AktivitaetId, DateTime Zeitpunkt, string Art, string Betreff, List<AktePerson> Rausoft, List<AktePerson> Kunde);

/// <summary><paramref name="Mit"/>: Personen bei uns, häufigste zuerst.</summary>
public record PersonKontakt(AktePerson Person, int Anzahl, DateTime Zuletzt, List<AktePerson> Mit);

public record LetzterKontakt(DateTime Zeitpunkt, string Art, List<AktePerson> Rausoft, List<AktePerson> Kunde);

/// <summary>Zelle der Wer-mit-wem-Tabelle: Anzahl Kontakte zwischen zwei Personen und wann zuletzt.</summary>
public record GespraechsZelle(string Rausoft, string Kunde, int Anzahl, DateTime Zuletzt);

public record AufgabeEintrag(
    int Id,
    string Titel,
    string? Art,
    string? Beschreibung,
    DateOnly? Faellig,
    string? Zustaendig,
    string? ZustaendigBereich,
    bool IstPool,
    bool Erledigt,
    string? Bezug,
    string? Vorgang,
    string Quelle,
    DateTime? ErledigtAm,
    /// <summary>Gesetzt bei Vorgangsschritten — erledigt wird dann im Vorgang.</summary>
    int? VorgangId = null,
    bool WartetAufKunden = false,
    /// <summary>Hinweis des Vorgangs — nur am ersten offenen Schritt je Vorgang, damit er einmal sichtbar ist.</summary>
    string? VorgangHinweis = null,
    /// <summary>Letzte Nachricht im Vorgang (Notiz, Erledigt-/Warte-Notiz) — ebenfalls am ersten offenen Schritt.</summary>
    VorgangNachricht? Nachricht = null,
    /// <summary>In der Kundenzentrale angelegt, ohne Vorgang (AufgabenRegeln).</summary>
    bool DarfBearbeiten = false,
    /// <summary>Wie <see cref="DarfBearbeiten"/>, dazu angelegt von mir, bei mir oder ich bin Admin.</summary>
    bool DarfLoeschen = false,
    /// <summary>Was der Betrachter an der Aufgabe darf; leer bei Vorgangsschritten.</summary>
    AufgabeRechte? Rechte = null,
    string? ErstelltVon = null,
    DateTime? ErstelltAm = null,
    /// <summary>An der Aufgabe ist etwas passiert, das der Betrachter noch nicht gesehen hat.</summary>
    bool Neu = false,
    /// <summary>Verlauf an der Aufgabe, das Neueste zuerst.</summary>
    List<AufgabeEreignisEintrag>? Verlauf = null);

public record VorgangNachricht(DateTime Zeitpunkt, string? Von, string Betreff, string Text);

/// <summary>
/// Anlegen und Ändern einer Aufgabe. Zuständig ist entweder <paramref name="ZustaendigId"/> (Person)
/// oder <paramref name="ZustaendigBereichId"/> (Pool).
/// </summary>
public record AufgabeAnlegen(string Titel, string? Art, DateOnly? Faellig, int? ZustaendigId, int? ZustaendigBereichId, string? Vorgang,
    string? Beschreibung = null,
    /// <summary>Nur beim Ändern: warum (z. B. weshalb der Termin verschoben wird) — steht im Verlauf der Aufgabe.</summary>
    string? Anmerkung = null);

/// <summary>Eine Aufgabe zum Bearbeiten (nur in der Kundenzentrale angelegte, ohne Vorgang).</summary>
public record AufgabeDetail(
    int Id,
    int? KundeId,
    string Titel,
    string? Art,
    string? Beschreibung,
    DateOnly? Faellig,
    int? ZustaendigId,
    int? ZustaendigBereichId,
    /// <summary>Anzeigename der zuständigen Person — falls sie inzwischen deaktiviert ist und in der Auswahl fehlt.</summary>
    string? Zustaendig,
    /// <summary>Strang-Schlüssel und Name des Vorgangs aus dem Verlauf.</summary>
    string? Vorgang,
    string? Bezug,
    /// <summary>Titel, Beschreibung, Art und Vorgang änderbar (Ersteller oder Admin) — sonst nur Termin und Zuständigkeit.</summary>
    bool DarfAuftrag = true,
    bool DarfSteuern = true);

public record ErledigtSetzen(bool Erledigt);

public record VereinbarungEintrag(
    int Id,
    string Text,
    bool Erledigt,
    DateTime ErstelltAm,
    string? ErstelltVon,
    int? AktivitaetId,
    string? QuelleArt,
    DateTime? QuelleZeitpunkt,
    string? QuelleBetreff,
    List<AktePerson> QuelleRausoft,
    List<AktePerson> QuelleKunde);

public record VereinbarungAnlegen(string Text, int? AktivitaetId);

/// <summary>
/// Kasten „Status“ der Akte: ein Vorgang (Abo, Verkauf, Rechnung, Vertrag) mit seinem aktuellen
/// Stand; die Schritte dahin stehen neueste zuerst.
/// </summary>
/// <param name="Art">„Abo“, „Verkauf“, „Rechnung“ oder „Vertrag“.</param>
/// <param name="Offen">Es wartet noch etwas (Angebot ohne Antwort, Rechnung offen, Vertrag im Entwurf).</param>
public record AkteStatusVorgang(
    string Schluessel,
    string Name,
    string Art,
    string Stand,
    DateTime Zeitpunkt,
    bool Offen,
    List<AkteStatusSchritt> Schritte);

/// <param name="Id">Verlaufseintrag — für „im Verlauf zeigen“.</param>
public record AkteStatusSchritt(int Id, DateTime Zeitpunkt, string Text, string? Wer);

/// <summary>
/// Block „Lage“ der Akte (MP 03.12.2026): eine Zeile je Bereich — was dort gerade mit dem
/// Kunden offen ist und wann der Bereich zuletzt Kontakt hatte. Jeder sieht die Zeilen aller.
/// </summary>
/// <param name="Was">Kurztext, z. B. „Erneuerungsangebot S01234 offen · 2 Aufgaben offen“ oder „nichts offen“.</param>
/// <param name="Kritisch">Rechnung im Verzug oder Aufgabe überfällig.</param>
/// <param name="ZuletztWer">„Jana Keller mit Herr Dr. Vossberg“.</param>
public record LageZeile(string Bereich, string Was, bool Kritisch, DateTime? ZuletztAm, string? ZuletztArt, string? ZuletztWer);

/// <summary>
/// Zahlungswarnung der Akte — bewusst ohne Betrag (MP 03.12.2026). Gewarnt wird frühestens nach
/// 30 Tagen Verzug oder wenn gemahnt wurde.
/// </summary>
/// <param name="Warnen">Die Regel greift und die Warnung ist nicht ausgesetzt.</param>
/// <param name="Rechnungen">Rechnungen über der Fälligkeit.</param>
/// <param name="Stand">Wann die Zahlungslage zuletzt mit Odoo abgeglichen wurde.</param>
/// <param name="Ausgesetzt">Gesetzt, wenn die Regel greift, die Buchhaltung die Warnung aber ausgesetzt hat.</param>
/// <param name="DarfAussetzen">Rolle Buchhaltung oder Admin.</param>
public record ZahlungswarnungInfo(
    bool Warnen, int Rechnungen, string? AeltesteRechnung, int TageUeberFaelligkeit, DateOnly? GemahntAm, DateTime? Stand,
    ZahlungAussetzungInfo? Ausgesetzt, bool DarfAussetzen);

public record ZahlungAussetzungInfo(string Grund, DateOnly? Bis, string? Von, DateTime Am);

/// <param name="Bis">Letzter Tag der Aussetzung; leer = bis auf Weiteres.</param>
public record ZahlungAussetzen(string Grund, DateOnly? Bis);

/// <summary>Eigene Ansicht der Akte: Reihenfolge der Blöcke je Spalte und was zugeklappt ist.</summary>
public record AkteAnsichtDto(List<string> Links, List<string> Rechts, List<string> Zu);

/// <summary>Achtung-Hinweis am Kunden — für alle sichtbar, überall wo am Kunden gearbeitet wird.</summary>
/// <param name="SperreVorgangId">
/// Gesetzt bei einer automatischen Sperre (unterschriebener Vertrag fehlt): Sie kommt aus diesem
/// Vorgang, lässt sich nicht entfernen und verschwindet von selbst.
/// </param>
public record KundenHinweisEintrag(int Id, string Text, DateTime ErstelltAm, string? ErstelltVon,
    int? SperreVorgangId = null, string? SperreVorgang = null);

public record KundenHinweisAnlegen(string Text);

/// <summary>
/// Manueller Verlaufseintrag. <paramref name="Typ"/>: „Notiz", „Anruf" oder „Termin";
/// <paramref name="Richtung"/> nur beim Anruf („Eingehend"/„Ausgehend");
/// <paramref name="Zeitpunkt"/> in Ortszeit; Vereinbarungen werden gleich mit angelegt.
/// </summary>
public record EintragAnlegen(
    string Typ,
    DateTime Zeitpunkt,
    string? Richtung,
    string Betreff,
    string? Inhalt,
    List<int> MitarbeiterIds,
    List<int> AnsprechpartnerIds,
    List<string> Vereinbarungen,
    string? Vorgang);

public record AuswahlEintrag(int Id, string Name, string? Zusatz);
public record VorgangAuswahl(string Schluessel, string Name);

/// <summary>Auswahllisten für die Erfassungsformulare der Akte.</summary>
public record ErfassungsAuswahl(
    List<AuswahlEintrag> Mitarbeiter,
    List<AuswahlEintrag> Ansprechpartner,
    List<AuswahlEintrag> Bereiche,
    List<VorgangAuswahl> Vorgaenge,
    int? IchId);
