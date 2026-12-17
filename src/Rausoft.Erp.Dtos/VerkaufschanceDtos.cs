namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Verkaufschancen (Pipeline): Stufen als Spalten, je Chance eine Karte mit der
// nächsten Aufgabe. Aktivitäten und Wiedervorlagen sind gewöhnliche Aufgaben.
// Ohne Beträge — Angebote führt bis zum Stichtag Odoo.
// ---------------------------------------------------------------------------

/// <param name="BeiAngebot">Erreicht, sobald in Odoo ein Angebot für den Kunden angelegt ist.</param>
/// <param name="Vorlagen">E-Mail-Textbausteine, deren Versand eine offene Chance in diese Stufe hebt.</param>
/// <param name="EingangBetreff">Stichwörter: Eine übernommene Mail mit einem davon im Betreff hebt die Chance hierher (Terminbestätigung).</param>
/// <param name="AufgabeTitel">Aufgabe, die beim Verkäufer entsteht, wenn eine Chance die Stufe erreicht; leer = keine.</param>
public record VerkaufsStufeEintrag(int Id, string Name, int Reihenfolge, bool Aktiv, bool BeiAngebot = false, List<AuswahlEintrag>? Vorlagen = null,
    string? EingangBetreff = null, string? AufgabeTitel = null, string? AufgabeArt = null, int AufgabeTage = 0);

/// <summary>Stichwörter für übernommene Mails und die Aufgabe beim Erreichen der Stufe.</summary>
public record VerkaufsStufeAutomatik(string? EingangBetreff, string? AufgabeTitel, string? AufgabeArt, int AufgabeTage);

/// <summary>Was eine offene Chance von selbst in diese Stufe hebt.</summary>
public record VerkaufsStufeAusloeser(List<int>? TextbausteinIds, bool BeiAngebot);

/// <summary>
/// Was der Kunde wann erhalten bzw. angefragt hat: Website-Anfrage, gesendete E-Mail (Vorlage),
/// Angebot oder Auftrag aus Odoo.
/// </summary>
/// <param name="Art">"anfrage" · "mail" · "angebot"</param>
/// <param name="AngebotId">Eigenes Angebot zum Anklicken, falls die Station eines ist.</param>
public record ChanceStation(DateOnly Datum, string Art, string Text, string? Zusatz = null, int? AngebotId = null);

public record VerkaufsStufeSpeichern(string? Name, bool Aktiv = true);

public record VerkaufsStufenReihenfolge(List<int> Ids);

/// <summary>Nächste offene Aufgabe einer Chance, für die Karte.</summary>
public record ChanceAufgabeKurz(string Titel, string? Art, DateOnly? Faellig, bool Ueberfaellig, string? Zustaendig);

public record VerkaufschanceKarte(
    int Id,
    string Titel,
    /// <summary>Kunde, sonst Firma laut Chance, sonst Kontakt.</summary>
    string Anzeige,
    int? KundeId,
    string? Kundennummer,
    string? Kontakt,
    int StufeId,
    int? VerkaeuferId,
    string? Verkaeufer,
    /// <summary>"offen" · "gewonnen" · "verloren"</summary>
    string Status,
    int TageInStufe,
    ChanceAufgabeKurz? NaechsteAufgabe,
    int OffeneAufgaben,
    DateTime? AbgeschlossenAm,
    string? VerlustGrund,
    /// <summary>„Website-Anfrage“ oder „aus Odoo übernommen“; fehlt bei von Hand angelegten.</summary>
    string? Herkunft,
    /// <summary>In Odoo ist seit dem Anlegen ein Auftrag des Kunden bestätigt — „gewonnen“ liegt nahe.</summary>
    string? BestelltHinweis,
    /// <summary>Vorgang, mit dem die gewonnene Chance abgearbeitet wird.</summary>
    int? VorgangId = null,
    /// <summary>Datum, bis zu dem die Chance zurückgestellt ist bzw. war (bleibt stehen, bis jemand weitermacht).</summary>
    DateOnly? ZurueckgestelltBis = null,
    string? ZurueckgestelltGrund = null,
    /// <summary>Das Datum liegt noch in der Zukunft — die Pipeline blendet die Chance aus, solange sie nicht eingeblendet wird.</summary>
    bool Zurueckgestellt = false,
    /// <summary>Was der Kunde wann erhalten hat — nur gefüllt, wenn nach einem Kunden gefragt wird (Kundenakte).</summary>
    List<ChanceStation>? Stationen = null);

public record PipelineUebersicht(
    List<VerkaufsStufeEintrag> Stufen,
    List<VerkaufschanceKarte> Chancen,
    List<AuswahlEintrag> Mitarbeiter,
    int? IchId,
    /// <summary>Vertrieb oder Admin: anlegen, ändern, Stufe setzen, abschließen, Stufen pflegen.</summary>
    bool DarfBearbeiten,
    /// <summary>E-Mail-Textbausteine zur Auswahl als Auslöser einer Stufe (nur für die, die Stufen pflegen dürfen).</summary>
    List<AuswahlEintrag>? Bausteine = null);

public record VerkaufschanceSpeichern(
    string? Titel,
    int? KundeId,
    string? Firma,
    string? Kontakt,
    string? Email,
    string? Telefon,
    /// <summary>Leer = erste Stufe (nur beim Anlegen).</summary>
    int? StufeId,
    /// <summary>Leer beim Anlegen = ich.</summary>
    int? VerkaeuferId,
    string? Notiz,
    /// <summary>Nur beim Anlegen: Website-Anfrage, aus der die Chance entsteht — füllt leere Felder.</summary>
    int? AnfrageId = null);

public record VerkaufschanceStufeSetzen(int StufeId);

/// <param name="VorgangId">Nur bei „gewonnen“: laufender Vorgang des Kunden, mit dem die Chance abgearbeitet wird; leer = ohne Vorgang.</param>
public record VerkaufschanceAbschluss(bool Gewonnen, string? Grund, int? VorgangId = null);

/// <summary>Vorgang an einer gewonnenen Chance nachholen, wechseln oder lösen (<c>null</c>).</summary>
public record VerkaufschanceVorgangSetzen(int? VorgangId);

/// <summary>Vorgang des Kunden, der sich an eine gewonnene Chance hängen lässt.</summary>
public record ChanceVorgang(int Id, string Titel, DateOnly Start, bool Abgeschlossen);

public record VerkaufschanceNotiz(string? Text);

/// <summary>Zurückstellen bis zu einem Tag, mit Grund (worauf gewartet wird).</summary>
public record VerkaufschanceZurueckstellen(DateOnly? Bis, string? Grund);

public record ChanceAufgabe(
    int Id,
    string Titel,
    string? Art,
    string? Beschreibung,
    DateOnly? Faellig,
    bool Ueberfaellig,
    string? Zustaendig,
    bool Erledigt,
    DateTime? ErledigtAm,
    bool DarfBearbeiten,
    bool DarfErledigen);

public record ChanceEreignis(DateTime Zeitpunkt, string? Von, string Text);

/// <summary>Angebot oder Auftrag des Kunden aus dem Odoo-Import (ohne Beträge).</summary>
public record ChanceAngebot(string Nummer, DateOnly? Datum, string Stand, bool Offen);

public record VerkaufschanceDetail(
    int Id,
    string Titel,
    string Anzeige,
    int? KundeId,
    string? Kundenname,
    string? Kundennummer,
    string? Firma,
    string? Kontakt,
    string? Email,
    string? Telefon,
    int StufeId,
    DateTime StufeSeit,
    int? VerkaeuferId,
    string? Verkaeufer,
    string Status,
    string? VerlustGrund,
    DateTime? AbgeschlossenAm,
    string? Notiz,
    int? AnfrageId,
    /// <summary>Lesbare Herkunft der Website-Anfrage, z. B. „Google Ads · Kampagne …“.</summary>
    string? AnfrageHerkunft,
    bool AusOdoo,
    DateTime ErstelltAm,
    string? ErstelltVon,
    List<VerkaufsStufeEintrag> Stufen,
    List<AuswahlEintrag> Mitarbeiter,
    List<ChanceAufgabe> Aufgaben,
    List<ChanceEreignis> Verlauf,
    List<ChanceAngebot> Angebote,
    string? BestelltHinweis,
    bool DarfBearbeiten,
    bool DarfLoeschen,
    /// <summary>Vorgang, mit dem die gewonnene Chance abgearbeitet wird.</summary>
    int? VorgangId = null,
    string? VorgangTitel = null,
    /// <summary>Vorgänge des Kunden zur Auswahl, laufende zuerst.</summary>
    List<ChanceVorgang>? KundenVorgaenge = null,
    DateOnly? ZurueckgestelltBis = null,
    string? ZurueckgestelltGrund = null,
    /// <summary>Das Datum liegt noch in der Zukunft.</summary>
    bool Zurueckgestellt = false,
    /// <summary>Was der Kunde wann erhalten hat, das Älteste zuerst.</summary>
    List<ChanceStation>? Stationen = null);
