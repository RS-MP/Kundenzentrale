namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Eigenes Abo (ANFORDERUNGEN.md, „Abo — gebaut 15.12.2026“). Verlängerung:
// „automatisch“ oder „bestellung“ (nur mit neuer Bestellung des Kunden).
// Lage: „automatisch“, „offen“ (Ablauf noch weit), „erneuerung“ (Angebot fällig),
// „bestellt“ (Bestellung für den neuen Zeitraum liegt vor), „zurueckgehalten“.
// ---------------------------------------------------------------------------

/// <param name="Jahresbetrag">Betrag der nächsten Jahresrechnung; leer, wenn die Preise fehlen (Abo aus Odoo).</param>
public record AboListenEintrag(
    int Id, string Nummer, bool Probe, int KundeId, string Kunde, string? Kundennummer,
    DateOnly? Beginn, DateOnly? NaechsteVerlaengerung, string Verlaengerung, string? Bestellnummer,
    string Lage, string LageText, bool Pausiert, decimal? Jahresbetrag);

public record AboListe(List<AboListenEintrag> Abos, bool DarfSchreiben);

public record AboPositionAnsicht(
    string Bezeichnung, string? Beschreibung, decimal Menge, decimal? Einzelpreis,
    DateOnly? GueltigAb, DateOnly? GueltigBis, bool GiltHeute, string? KatalogSchluessel = null);

public record AboProtokollAnsicht(DateTime Zeitpunkt, string? Mitarbeiter, string Text);

public record AboAngebotVerweis(int Id, string Kennung, string Art, DateOnly Angebotsdatum, bool Bestellt);

/// <param name="Probe">Hier entstanden, zum Durchspielen. Sonst führt bis zum Stichtag Odoo das Abo — dann ist es hier nicht änderbar.</param>
/// <param name="BestellnummerNaechsteRechnung">Die Bestellnummer, die auf die Rechnung für den nächsten Zeitraum gehört.</param>
/// <param name="DarfPausieren">Vertrieb, Buchhaltung oder Admin — und es gibt gerade etwas zu pausieren.</param>
/// <param name="DarfAnbieten">Vertrieb oder Admin: Erweiterung oder Erneuerung als Angebot anlegen — auch zu einem Abo aus Odoo, zum Durchspielen.</param>
public record AboDetail(
    int Id, string Nummer, bool Probe, int KundeId, string Kunde, string? Kundennummer, string Status,
    int IntervallMonate, DateOnly? Beginn, DateOnly? NaechsteVerlaengerung, DateOnly? Ende,
    string Verlaengerung, string? Kundenreferenz, string? Bestellnummer, bool BestellnummerDauerhaft, string? FolgeBestellnummer,
    string? BestellnummerNaechsteRechnung, DateOnly? BestellungPausiertBis,
    string Lage, string LageText, bool Pausiert,
    string Preisangabe, string Steuerfall, int ZahlungszielTage, string? Verkaeufer,
    List<AboPositionAnsicht> Positionen, decimal? LaufendHeute, decimal? Jahresbetrag,
    List<AboAngebotVerweis> Angebote, List<AboProtokollAnsicht> Protokoll,
    int? ErneuerungsAufgabeId, bool DarfSchreiben, bool DarfPausieren, bool DarfAnbieten,
    DateOnly? GekuendigtAm = null, string? KuendigungGrund = null, int? EndeVorgangId = null, string? EndeVorgang = null,
    DateOnly? AbgerechnetBis = null);

/// <summary>Kündigung oder Beenden nach Ablauf: Das Abo endet an <paramref name="Ende"/> (letzter Tag); ein Vorgang zur Deaktivierung wird angelegt.</summary>
public record AboKuendigen(DateOnly Ende, string? Grund);

public record AboAngabenSpeichern(
    string Verlaengerung, string? Kundenreferenz, string? Bestellnummer, bool BestellnummerDauerhaft, string? FolgeBestellnummer);

/// <summary>Ergebnis von „Erneuerungen jetzt prüfen“.</summary>
public record AboPruefErgebnis(int Aufgaben, int Meldungen, int Beendet = 0);

/// <summary>
/// „Der Kunde hat bestellt“ am Angebot. Bei einem neuen Angebot entsteht daraus das Abo, bei einer
/// Erweiterung kommen die Positionen ab <paramref name="Beginn"/> zum Abo, bei einer Erneuerung
/// gilt die Bestellnummer für den nächsten Zeitraum.
/// </summary>
/// <param name="Verlaengerung">„automatisch“ oder „bestellung“ — nur beim neuen Angebot gefragt.</param>
public record AngebotBestellt(string? Bestellnummer, bool BestellnummerDauerhaft, string Verlaengerung, DateOnly Beginn);
