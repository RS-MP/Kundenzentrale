namespace Rausoft.Erp.Dtos;

public record VertragListenEintrag(
    int Id,
    string Vertragsnummer,
    // Vertragspartei: Kunde ODER Partner (Partnerverträge) — KundeName/Kundennummer tragen dann den Partner
    int? KundeId,
    string KundeName,
    string Kundennummer,
    string Status,
    DateOnly Beginn,
    DateOnly? NaechstesEnde,
    List<BestandteilKurz> Bestandteile,
    // Jüngstes Dokument der Akte (FEEDBACK Nr. 18), z. B. „Bestellung 3 · 08.09.2026".
    StandEintrag? AktuellerStand,
    int? PartnerId,
    // Für alle sichtbare Kurzinfos der Bestandteile (z. B. „Provision 15 %")
    List<string> Kurzinfos,
    // Frei vergebene Bezeichnung des Vertrags (11/2026)
    string? Bezeichnung,
    // Dokumente der Akte mit Art, Titel und Datum — damit niemand den Vertrag öffnen muss
    List<VertragDokumentKurz> Dokumente,
    // Zugeordnete Anhänge; Status und Ende gelten vom Hauptvertrag (diesem Eintrag)
    List<VertragAnhangEintrag> Anhaenge);

/// <summary>Dokumentart-Kürzel für Listen (FEEDBACK Nr. 19): „BE" · „Bestellungen" · 5.</summary>
public record BestandteilKurz(string Kuerzel, string Name, int Anzahl);

/// <summary>
/// Ein Dokument (Bestandteil) in Listen: „NT · Nachtrag 2 · Preisanpassung 2024 · 12.03.2024".
/// Titel ist leer, wenn der Bestandteil vertraulich ist und die Rolle fehlt.
/// IstAnlage: steht eingerückt unter dem Dokument davor, dem es als Anlage zugeordnet ist.
/// </summary>
public record VertragDokumentKurz(
    string Kuerzel, string Art, string Titel, DateOnly? Stand, bool Vertraulich, bool IstAnlage);

/// <summary>Bestandteil einem anderen derselben Akte als Anlage zuordnen — null löst die Zuordnung.</summary>
public record BestandteilZuordnen(int? GehoertZuId);

/// <summary>Anhang eines Hauptvertrags in Listen — eigener Vertrag mit eigener Nummer und eigenen Dokumenten.</summary>
public record VertragAnhangEintrag(
    int Id,
    string Vertragsnummer,
    string? Bezeichnung,
    List<BestandteilKurz> Bestandteile,
    StandEintrag? AktuellerStand,
    List<string> Kurzinfos,
    List<VertragDokumentKurz> Dokumente);

/// <summary>
/// Vertragsliste je Kunde (MP 04.12.2026): ein Block je Vertragspartei statt einer Zeile je Vertrag.
/// </summary>
/// <param name="Vertraege">Die Verträge, die zu Suche und Filter passen — Anhänge hängen wie gewohnt darunter.</param>
/// <param name="VertraegeGesamt">Alle Verträge der Partei (ohne Anhänge) — mehr als <paramref name="Vertraege"/>, wenn ein Filter welche ausblendet.</param>
public record VertragKundenGruppe(
    int? KundeId, int? PartnerId, string Name, string Kundennummer, int VertraegeGesamt, List<VertragListenEintrag> Vertraege);

/// <summary>Verweis auf einen anderen Vertrag derselben Vertragspartei (Hauptvertrag, Auswahl beim Zuordnen).</summary>
public record VertragVerweis(
    int Id,
    string Vertragsnummer,
    string? Bezeichnung,
    string Status,
    DateOnly? NaechstesEnde,
    bool IstAnhang,
    bool HatAnhaenge);

/// <summary>Vertrag umbenennen — leer entfernt die Bezeichnung.</summary>
public record VertragUmbenennen(string? Bezeichnung);

/// <summary>Vertrag einem Hauptvertrag als Anhang zuordnen — null löst die Zuordnung.</summary>
public record VertragZuordnen(int? HauptvertragId);

public record StandEintrag(string Kuerzel, string Bezeichnung, DateOnly Datum);

public record VertragDetail(
    int Id,
    string Vertragsnummer,
    int? KundeId,
    string KundeName,
    string Kundennummer,
    string Status,
    DateOnly Beginn,
    int? MindestlaufzeitMonate,
    int? VerlaengerungMonate,
    int? KuendigungsfristMonate,
    DateOnly? GekuendigtZum,
    DateOnly? NaechstesEnde,
    string? Notiz,
    List<BestandteilDetail> Bestandteile,
    StandEintrag? AktuellerStand,
    // Angemeldeter Benutzer hat die Rolle „Vertrauliche Verträge"
    bool DarfVertrauliche,
    int? PartnerId,
    string? Bezeichnung,
    // Gesetzt, wenn dieser Vertrag ein Anhang ist: Status, Laufzeit und Kündigung gelten von dort.
    // Die Felder Status/Beginn/… oben bleiben die eigenen, gespeicherten Werte.
    VertragVerweis? Hauptvertrag,
    List<VertragAnhangEintrag> Anhaenge,
    // Übrige Verträge derselben Vertragspartei — Auswahl fürs Zuordnen
    List<VertragVerweis> AndereVertraege,
    // Nur vertrauliche Bestandteile und die Rolle fehlt: Umbenennen/Zuordnen gesperrt
    bool GruppeGesperrt);

public record BestandteilDetail(
    int Id,
    string Typ,
    string Kuerzel,
    string Titel,
    string? Beschreibung,
    DateOnly? UnterzeichnetAm,
    DateOnly? Dokumentdatum,
    // Herkunft des Dokumentdatums: „Dateiname", „Dateidatum", „Erzeugt", „Manuell".
    string? DokumentdatumQuelle,
    // Laufende Nummer innerhalb der Dokumentart (nur bei mehreren), z. B. Bestellung 3.
    int? LaufendeNummer,
    bool IstAktuellster,
    // Vertraulich (FEEDBACK Nr. 20): Kurzinfo sehen alle; Gesperrt = Titel/Beschreibung/Dokumente ausgeblendet
    bool Vertraulich,
    bool Gesperrt,
    string? Kurzinfo,
    List<DokumentEintrag> Dokumente,
    // Anlage zu diesem Bestandteil derselben Akte (11/2026) — steht in der Liste direkt darunter
    int? GehoertZuId);

/// <summary>Bestandteil korrigieren — z. B. falsch erkanntes Dokumentdatum (Quelle wird „Manuell").</summary>
public record BestandteilAendern(
    string Typ,
    string Titel,
    string? Beschreibung,
    DateOnly? UnterzeichnetAm,
    DateOnly? Dokumentdatum,
    bool Vertraulich = false,
    string? Kurzinfo = null);

public record DokumentdatenNachgetragen(int Geprueft, int AusDateiname, int AusDateidatum, int OhneDatei);

public record DokumentEintrag(
    int Id,
    int Version,
    string Dateipfad,
    string DateinameOriginal,
    string Sha256,
    DateTime ErstelltAm,
    string ErstelltVon,
    string? OrdnerPfad,
    string? VorlagenStand);

public record VertragAnlegen(
    int? KundeId,
    DateOnly Beginn,
    int? MindestlaufzeitMonate,
    int? VerlaengerungMonate,
    int? KuendigungsfristMonate,
    string? Notiz,
    // Statt KundeId: Partnervertrag
    int? PartnerId = null);

public record VertragAendern(
    string Status,
    DateOnly Beginn,
    int? MindestlaufzeitMonate,
    int? VerlaengerungMonate,
    int? KuendigungsfristMonate,
    DateOnly? GekuendigtZum,
    string? Notiz);

public record BestandteilAnlegen(
    string Typ,
    string Titel,
    string? Beschreibung,
    DateOnly? UnterzeichnetAm,
    bool Vertraulich = false,
    string? Kurzinfo = null);

/// <summary>Registriert eine Dokumentversion: Pfad relativ zum Vertragsablage-Verzeichnis.</summary>
public record DokumentRegistrieren(string RelativerPfad);

/// <summary>Vertrag aus einer Word-Vorlage erzeugen (Dateiname aus dem Vorlagen-Verzeichnis).</summary>
public record VertragAusVorlage(
    int KundeId,
    int VorlagenVersionId,
    // Angebot bzw. Abo für „Angebot S0…" im Vertrag; leer = neuestes offenes Angebot, sonst laufendes Abo; 0 = ohne
    int? AboId = null,
    // Ansprechpartner für Anrede/Name; leer = Hauptansprechpartner
    int? AnsprechpartnerId = null,
    // Angebotsdatum von Hand (MP 03.12.2026) — hat Vorrang vor dem Datum aus Odoo; leer = Datum aus Odoo
    DateOnly? AngebotsDatum = null);

/// <summary>Vorschau der Vertragserzeugung: eingesetzte Werte, Warnungen, offene Platzhalter.</summary>
public record VorlagenVorschau(List<VorschauWert> Werte, List<string> Warnungen, List<string> OffenePlatzhalter);

public record VorschauWert(string Bezeichnung, string Wert);

public record VorlagenErgebnis(
    int VertragId,
    string Vertragsnummer,
    string Datei,
    List<string> OffenePlatzhalter);

/// <summary>Ergebnis der Admin-Löschung: Dateien bleiben im Ablageverzeichnis liegen.</summary>
public record VertragGeloescht(string Vertragsnummer, List<string> VerbleibendeDateien);

public record VerlaufEintrag(
    int Id,
    string Typ,
    DateTime Zeitpunkt,
    string? Mitarbeiter,
    string? Ansprechpartner,
    string Betreff,
    string? Inhalt,
    string? VerweisTyp,
    int? VerweisId,
    /// <summary>„Kundenzentrale" oder „OdooImport" — in der Akte umschaltbar.</summary>
    string Quelle,
    /// <summary>„Eingehend", „Ausgehend", „Intern" oder null.</summary>
    string? Richtung,
    /// <summary>Urheber als Text, wenn keine Person zugeordnet ist (externer Absender).</summary>
    string? AutorName,
    /// <summary>Vorgang, an dem der Eintrag hing — z. B. „Auftrag S01194".</summary>
    string? Bezug,
    List<VerlaufAnhang> Anhaenge,
    /// <summary>„Notizen", „EMails", „Meilensteine", „Systemmeldungen" oder „Feldaenderungen".</summary>
    string Kategorie,
    /// <summary>Begründung des Import-Filters, z. B. „Feldänderung" (nur Odoo-Einträge).</summary>
    string? FilterGrund,
    /// <summary>
    /// Schlüssel des Strangs für Bündelung und Filter, z. B. „verkauf:lead:5" (Verkauf aus
    /// Verkaufschance, Aufträgen, Rechnungen) oder „partner:61917"; Altbestand „modell:id".
    /// </summary>
    string? Vorgang,
    /// <summary>Direktlink auf die Nachricht in Odoo (nach Odoo-Login), null bei eigenen Einträgen.</summary>
    string? OdooLink,
    /// <summary>Wer den Eintrag verfasst hat (Mitarbeiter, Ansprechpartner oder Absender als Text).</summary>
    string? Autor,
    /// <summary>Bereich des Autors, wenn er rausoft-Mitarbeiter ist (z. B. „Vertrieb", „Technik").</summary>
    string? AutorBereich,
    /// <summary>Autor gehört zum Kunden (Ansprechpartner oder externer Absender).</summary>
    bool AutorIstKunde,
    /// <summary>Empfänger als Anzeigetext, z. B. „Frau Berger, Herr Kunz".</summary>
    string? An,
    /// <summary>Name des Strangs, z. B. „Verkauf S01194" — Kopfzeile der Bündelung.</summary>
    string? StrangName = null,
    /// <summary>Beteiligte auf rausoft-Seite (mit Bereich) — Autor und weitere Teilnehmer.</summary>
    List<AktePerson>? RausoftTeilnehmer = null,
    /// <summary>Beteiligte auf Kundenseite (mit Funktion).</summary>
    List<AktePerson>? KundenTeilnehmer = null,
    /// <summary>In diesem Eintrag festgehaltene Vereinbarungen.</summary>
    List<string>? Vereinbarungen = null,
    /// <summary>
    /// Gesetzt, wenn die Mail frühere Mails zitiert, die schon in der Akte stehen — die Akte
    /// zeigt dann nur den neuen Teil und klappt den Rest ein. <see cref="Inhalt"/> bleibt vollständig.
    /// </summary>
    VerlaufZitat? Zitat = null,
    /// <summary>
    /// Gesetzt, wenn die Mail zu einem Mail-Wechsel aus mehreren Mails gehört — die Akte
    /// bündelt die Mails mit gleicher <see cref="VerlaufUnterhaltung.Id"/> zu einem Block.
    /// </summary>
    VerlaufUnterhaltung? Unterhaltung = null);

/// <param name="Id">Id der ältesten Mail der Unterhaltung in der Akte.</param>
/// <param name="Thema">Betreff ohne „AW:“/„WG:“.</param>
/// <param name="Mails">Anzahl der Mails der Unterhaltung in der Akte — auch außerhalb des gewählten Zeitraums.</param>
public record VerlaufUnterhaltung(int Id, string Thema, int Mails);

/// <param name="Ab">Position im Inhalt, an der der zitierte Verlauf beginnt.</param>
/// <param name="FruehereMails">Anzahl der zitierten früheren Mails.</param>
/// <param name="NurHier">
/// Zeilen aus dem zitierten Teil, die in keinem früheren Eintrag der Akte stehen (nie
/// abgelegte Mail, Antwort im alten Text) — bleiben sichtbar. Null, wenn alles schon in der Akte liegt.
/// </param>
public record VerlaufZitat(int Ab, int FruehereMails, string? NurHier);

/// <summary>Anhang am Verlauf: <paramref name="Lokal"/> = Datei in der Dokumentablage, sonst nur <paramref name="OdooLink"/>.</summary>
public record VerlaufAnhang(int Id, string Dateiname, long Groesse, string? MimeType, bool Lokal, string? OdooLink);

/// <summary>Anzahl Einträge je Verlaufskategorie (für die Schalter in der Akte).</summary>
public record VerlaufUebersicht(Dictionary<string, int> Kategorien);

public record AboEintrag(
    int Id,
    string Nummer,
    string Status,
    int IntervallMonate,
    DateOnly? LaufzeitBeginn,
    DateOnly? NaechsteVerlaengerung,
    List<AboPositionEintrag> Positionen,
    // Angebots- bzw. Auftragsdatum aus Odoo (date_order); leer, solange der Import es noch nicht geholt hat
    DateOnly? Auftragsdatum = null);

public record AboPositionEintrag(string Produkt, decimal Menge);

/// <summary>
/// Historie eines Abos: alle Aufträge, die in Odoo aufeinander folgen (Erstauftrag, Erneuerungen,
/// Upsells, auch offene und stornierte Angebote), neueste zuerst. Ohne Preise.
/// </summary>
public record AboKette(List<AboStation> Stationen);

/// <param name="Rolle">„Erstauftrag“, „Erneuerung“ oder „Upsell“.</param>
/// <param name="Zustand">„Angebot offen“, „storniert“, „läuft“, „abgelöst“, „beendet“ oder „übernommen“.</param>
/// <param name="Angelegt">Auftragsdatum in Odoo — bei einem Angebot der Tag, an dem es angelegt wurde.</param>
/// <param name="Aenderungen">Unterschied der Positionen zum Vorgänger.</param>
/// <param name="Ereignisse">Verkaufs-Meilensteine aus dem Verlauf, die an diesem Auftrag hängen; neueste zuerst.</param>
public record AboStation(
    int AboId,
    string Nummer,
    string Rolle,
    string Zustand,
    DateOnly? Beginn,
    DateOnly? Ende,
    DateOnly? Angelegt,
    List<AboAenderung> Aenderungen,
    List<AboEreignis> Ereignisse);

/// <summary><paramref name="Vorher"/> null = neu dazugekommen, <paramref name="Jetzt"/> null = entfallen.</summary>
public record AboAenderung(string Produkt, decimal? Vorher, decimal? Jetzt);

public record AboEreignis(DateTime Zeitpunkt, string Text, string? Wer);

public record VertragsKennzahlen(
    int Gesamt,
    int LaufzeitFehlt,
    int EndeIn90Tagen,
    int Gekuendigt);
