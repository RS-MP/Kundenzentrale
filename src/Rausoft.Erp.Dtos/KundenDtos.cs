namespace Rausoft.Erp.Dtos;

/// <summary>Seitenweise Ergebnisliste für Tabellen mit Paging.</summary>
public record SeitenErgebnis<T>(List<T> Eintraege, int Gesamt, int Seite, int ProSeite)
{
    public int SeitenAnzahl => Math.Max(1, (int)Math.Ceiling(Gesamt / (double)ProSeite));
}

public record KundeListenEintrag(
    int Id,
    string Kundennummer,
    string Firmenname,
    string Status,
    string? Betriebsart,
    string? Ort,
    string? PartnerHinweis,
    string Kategorie,
    string? Merkmale,
    bool Archiviert,
    string? ServerAlias,
    string? ServerAmpel,
    string? ServerHinweis,
    // Abzeichen, solange ein unterschriebener Vertrag fehlt (z. B. „Gesperrt: World-Check-Daten freischalten“)
    string? Sperre = null,
    string? SperreText = null);

public record KundeDetail(
    int Id,
    string Kundennummer,
    string Firmenname,
    string Status,
    string? Betriebsart,
    string? Kundengruppe,
    string? UStIdNr,
    int? OdooId,
    string? Notiz,
    string? VermitteltDurchPartner,
    string? RechnungsempfaengerPartner,
    List<AnsprechpartnerEintrag> Ansprechpartner,
    List<AdresseEintrag> Adressen,
    string Kategorie,
    string? Merkmale,
    bool MerkmalePruefen,
    DateTime? ArchiviertAm,
    int? ServerId,
    string? ServerAlias,
    string? MandantenKennung,
    string? ServerAmpel,
    string? ServerHinweis,
    string? Individualentwicklung,
    // Verlinkung in die Partner-Akte: vermittelnder / rechnungsempfangender Partner
    int? VermitteltDurchPartnerId = null,
    int? RechnungsempfaengerPartnerId = null,
    // Dieser Kunde ist selbst Partner (nutzt die Software und vertreibt sie)
    int? AuchPartnerId = null,
    string? AuchPartnerName = null,
    // Kundennummer: vorläufig = noch die Odoo-ID; OdooOffen = hier vergeben, steht aber noch nicht in Odoo
    bool KundennummerVorlaeufig = false,
    bool KundennummerVergabeEingerichtet = false,
    bool KundennummerOdooOffen = false,
    string? KundennummerOdooHinweis = null,
    // Die Nummer kommt aus dem alten CRM: vor dem Vergeben dort suchen (Fenster statt Rückfrage)
    bool KundennummerAusAltCrm = false,
    // Verweis auf den Kontakt in Odoo; im Testsystem zeigt er in die Odoo-Testdatenbank
    string? OdooLink = null,
    bool OdooLinkTestdatenbank = false,
    // Nummer mit Anhang („5599-5870“): in Odoo doppelt vergeben — kurzer Text zur Anzeige, langer als Erklärung
    string? KundennummerDoppelt = null,
    string? KundennummerDoppeltHinweis = null,
    // Leitweg-ID einer Behörde — damit gibt es die Rechnung auch als XRechnung
    string? LeitwegId = null);

/// <summary>Ergebnis von „Kundennummer vergeben“ bzw. „Nach Odoo übertragen“.</summary>
/// <param name="OdooOffen">Die Nummer steht noch nicht im echten Odoo; <paramref name="Meldung"/> sagt, warum.</param>
public record KundennummerErgebnis(string Kundennummer, bool OdooOffen, string Meldung);

/// <summary>Ein Eintrag des alten CRM, der zum Kunden passen könnte.</summary>
/// <param name="Nummer">Kundennummer im alten CRM.</param>
/// <param name="Art">Warum er gefunden wurde: <c>UStIdNr</c>, <c>NameUndPlz</c>, <c>Name</c> oder <c>Nummer</c>.</param>
/// <param name="VergebenAn">Gesetzt, wenn die Nummer in der Kundenzentrale schon einem anderen Kunden gehört.</param>
public record AltCrmTreffer(
    int Nummer, string Firma, string? Zusatz, string? Strasse, string? Plz, string? Ort, string? Status,
    DateTime? KundeSeit, string? UStIdNr, int Lizenzen, string Art, string? VergebenAn);

/// <summary>Was „neu im alten CRM anlegen“ dort eintragen würde.</summary>
public record AltCrmAnlageVorschau(string Firma, string Anschrift, string Ansprechpartner);

/// <summary>
/// Vor dem Vergeben: Was steht schon in Odoo, was findet sich im alten CRM, was würde neu angelegt?
/// </summary>
/// <param name="OdooNummer">In Odoo steht bereits eine KundenNr — sie wird übernommen, im alten CRM geschieht nichts.</param>
/// <param name="AnlageSperre">Warum sich nicht neu anlegen lässt (z. B. Anschrift fehlt).</param>
public record KundennummerAltCrmVorschau(
    string? OdooNummer, List<AltCrmTreffer> Treffer, AltCrmAnlageVorschau? Anlage, string? AnlageSperre, List<string> Hinweise);

/// <summary>
/// Auftrag zu „Kundennummer vergeben“, wenn das alte CRM zählt: eine vorhandene Nummer
/// übernehmen oder bewusst neu anlegen.
/// </summary>
public record KundennummerAuftrag(int? Uebernehmen = null, bool NeuAnlegen = false);

/// <summary>Stand der Kundennummern-Vergabe für die Administration.</summary>
/// <param name="NaechsteNummer">Nächste Nummer des Nummernkreises; <c>null</c>, solange nicht eingerichtet.</param>
/// <param name="HoechsteVergebene">Höchste echte Kundennummer in der Kundenzentrale.</param>
/// <param name="OhneNummer">Kunden, die noch die Odoo-ID als vorläufige Nummer tragen.</param>
/// <param name="OdooOffen">Hier vergebene Nummern, die noch nicht im echten Odoo stehen.</param>
/// <param name="AltCrm">Das alte CRM ist als Zähler eingetragen (appsettings, <c>AltCrm:Verbindung</c>).</param>
/// <param name="AltCrmBereit">Die Verbindung steht und der Ersatz-Mitarbeiter ist dort vorhanden.</param>
/// <param name="AltCrmText">Klartext zum Stand des alten CRM.</param>
public record KundennummernStand(
    bool Eingerichtet, int? NaechsteNummer, int HoechsteVergebene, int OhneNummer, int OdooOffen,
    string SchreibZiel, string? SchreibSperre,
    bool AltCrm = false, bool AltCrmBereit = false, string? AltCrmText = null);

public record KundennummernStart(int NaechsteNummer);

/// <summary>Ergebnis von „offene Nummern nach Odoo übertragen“.</summary>
public record KundennummernNachtrag(int Uebertragen, int NochOffen, List<string> Hinweise);

/// <summary>true = ins Archiv verschieben, false = aus dem Archiv holen.</summary>
public record ArchivAenderung(bool Archivieren);

/// <summary>Manuelle Merkmal-Pflege (z. B. "Insolvenz"); leer/null entfernt das Merkmal.</summary>
public record MerkmaleAenderung(string? Wert);

/// <summary>Individualentwicklung beschreiben; leer/null entfernt das Kennzeichen.</summary>
public record IndividualentwicklungAenderung(string? Wert);

/// <summary>Interessent anlegen: Firma, dazu Ansprechpartner und Anschrift, soweit bekannt.</summary>
public record InteressentAnlegen(string? Firmenname, string? Kontakt = null, string? Email = null, string? Telefon = null,
    string? Strasse = null, string? Plz = null, string? Ort = null, string? Land = null);

/// <summary>Firma in Odoo, die der Interessent schon sein könnte.</summary>
public record InteressentOdooFirma(int Id, string Name, int Punkte, string Gruende, string? Hauptansprechpartner, string Link);

/// <summary>Vorschau „Kunde in Odoo anlegen“: was Odoo schon kennt und was angelegt würde.</summary>
/// <param name="Testdatenbank">Geschrieben wird in die Odoo-Testdatenbank — der Interessent wird dann nicht verbunden.</param>
/// <param name="FirmaVorschlag">Vorhandene Firma, die am besten passt; leer = neu anlegen.</param>
/// <param name="KontaktVorhanden">Den Ansprechpartner gibt es in Odoo schon (gleiche E-Mail-Adresse).</param>
/// <param name="Domaene">E-Mail-Domäne, über die Odoo eine neue Firma anreichern kann (Adresse, USt-IdNr.).</param>
public record InteressentOdooVorschau(
    string Ziel, string Datenbank, bool Testdatenbank, string Firmenname, List<InteressentOdooFirma> Firmen, int? FirmaVorschlag,
    string Kontakt, string Email, bool KontaktVorhanden, string? KontaktFirma, string? AnredeVorschlag, bool AnredeWaehlbar,
    string? Domaene, List<string> Hinweise);

/// <param name="FirmaId">Vorhandene Firma in Odoo; leer = neue Firma anlegen.</param>
/// <param name="Anrede">„Herr“, „Frau“ oder „Keine“.</param>
public record InteressentOdooAnlegen(int? FirmaId, string? Anrede, bool HauptansprechpartnerUmstellen, bool FirmaAnreichern);

/// <param name="Verbunden">Der Interessent hängt jetzt am Odoo-Kontakt (nur beim Schreiben in die Produktiv-Datenbank).</param>
public record InteressentOdooErgebnis(bool Verbunden, bool Testdatenbank, List<string> Schritte, string? Fehler, string? OdooLink);

/// <summary>Interessent mit seinem Kontakt in Odoo verbinden (Nummer des Kontakts dort).</summary>
public record OdooKontaktVerbinden(int OdooId);

/// <summary>Leitweg-ID einer Behörde eintragen; leer/null entfernt sie.</summary>
public record LeitwegIdAenderung(string? Wert);

/// <summary>Neues Merkmal für die Stammliste.</summary>
public record MerkmalAnlegen(string Name);

public record AnsprechpartnerEintrag(
    int Id,
    string Anrede,
    string? Titel,
    string? Vorname,
    string Nachname,
    string? Position,
    string? Email,
    string? TelefonFestnetz,
    string? TelefonMobil,
    List<string> Rollen,
    bool Aktiv,
    string? Notiz = null,
    // Stand der Zeile — beim Speichern zurückgeben, damit niemand die Änderung eines anderen überschreibt
    byte[]? RowVersion = null,
    // Den Kontakt gibt es in Odoo
    bool InOdoo = false,
    // Hier geändert bzw. angelegt, steht aber noch nicht im echten Odoo; OdooHinweis sagt, warum
    bool OdooOffen = false,
    string? OdooHinweis = null,
    // Sammel-Eintrag für die Rechnungs-E-Mail der Firma: Name und E-Mail kommen aus Odoo und sind hier fest
    bool NurAusOdoo = false);

/// <summary>
/// Ansprechpartner anlegen oder ändern (Fenster in der Kundenakte). Die Rollen
/// Hauptansprechpartner, Technik und Rechnungsempfang kommen aus Odoo — pflegbar ist nur „Vertrag“.
/// </summary>
/// <param name="Anrede">„Herr“, „Frau“ oder leer.</param>
/// <param name="RowVersion">Beim Ändern Pflicht: der Stand, den das Fenster geladen hat.</param>
public record AnsprechpartnerEingabe(
    string? Anrede,
    string? Titel,
    string? Vorname,
    string? Nachname,
    string? Position,
    string? Email,
    string? TelefonFestnetz,
    string? TelefonMobil,
    string? Notiz,
    bool Vertrag,
    bool Aktiv,
    byte[]? RowVersion = null);

/// <summary>Ergebnis von Anlegen, Ändern und „In Odoo eintragen“.</summary>
/// <param name="OdooOffen">Die Änderung steht noch nicht im echten Odoo; <paramref name="Meldung"/> sagt, warum.</param>
public record AnsprechpartnerErgebnis(int Id, bool OdooOffen, string Meldung);

public record AdresseEintrag(
    int Id,
    string Typ,
    string Strasse,
    string? Zusatz,
    string Plz,
    string Ort,
    string Land);
