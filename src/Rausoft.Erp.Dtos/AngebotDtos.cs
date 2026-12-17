namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Eigene Angebote (ANFORDERUNGEN.md, „Angebot — gebaut“): bis zum Stichtag
// Probe-Angebote ohne S-Nummer. Preisangabe: „monat“ oder „jahr“; Steuerfall:
// „inland“, „eu“, „drittland“; Sprache: „de“ oder „en“.
// ---------------------------------------------------------------------------

/// <summary>Für Menü und Listen: Darf der Angemeldete eigene Angebote sehen bzw. anlegen und ändern?</summary>
public record AngebotZugang(bool DarfLesen, bool DarfSchreiben);

public record AngebotListenEintrag(
    int Id, string Kennung, int KundeId, string Kunde, string? Kundennummer, DateOnly Angebotsdatum, DateOnly GueltigBis,
    string? Verkaeufer, string Preisangabe, decimal Einmalig, decimal Laufend, int Positionen, string Sprache,
    string Art = "neu", bool Bestellt = false);

/// <param name="Auswahl">Was im Produktkatalog markiert ist; leer = freies Angebot, die Positionen kommen von Hand.</param>
/// <param name="Sprache">„de“ oder „en“ — in dieser Sprache entstehen die Positionen aus dem Katalog.</param>
/// <param name="Art">„neu“, „erweiterung“ (Upsell) oder „erneuerung“ — die beiden letzten brauchen <paramref name="AboId"/>.</param>
public record AngebotAnlegen(int KundeId, int? VerkaufschanceId, KatalogAuswahl? Auswahl, string Sprache = "de",
    string Art = "neu", int? AboId = null);

/// <param name="Rabatt">„“ (keiner), „prozent“ oder „betrag“ (fester Betrag für die ganze Position).</param>
/// <param name="RabattMonate">Der Rabatt gilt nur so viele Monate; leer = dauerhaft.</param>
public record AngebotPositionDaten(
    string? KatalogSchluessel, string Bezeichnung, string? Beschreibung, decimal Menge, decimal Einzelpreis,
    bool Einmalig, int? BefristetMonate,
    string Rabatt = "", decimal RabattWert = 0, int? RabattMonate = null);

public record AngebotSpeichern(
    string Sprache, DateOnly Angebotsdatum, DateOnly GueltigBis, int? VerkaeuferId, string? Kundenreferenz,
    int ZahlungszielTage, string Steuerfall, string Preisangabe, bool MitNachschaltseiten, string? Text,
    List<AngebotPositionDaten> Positionen, bool MitDeckblatt = true, int LaufzeitMonate = 12);

/// <param name="StandardText">Text, der unter den Positionen steht, solange keiner eingetragen ist.</param>
/// <param name="Restmonate">Nur Erweiterung: für so viele Monate wird bis zur Verlängerung des Abos anteilig berechnet.</param>
/// <param name="AboProbe">Das bezogene Abo ist hier entstanden; ein Abo aus Odoo lässt sich vor dem Stichtag nicht bebuchen.</param>
public record AngebotDetail(
    int Id, string Kennung, bool Probe, int KundeId, string Kunde, string? Kundennummer,
    int? VerkaufschanceId, string? Verkaufschance,
    string Sprache, DateOnly Angebotsdatum, DateOnly GueltigBis, int? VerkaeuferId, string? Kundenreferenz,
    int ZahlungszielTage, string Steuerfall, string Preisangabe, bool MitNachschaltseiten, string? Text, string StandardText,
    int? PreislistenVersion, List<AngebotPositionDaten> Positionen,
    decimal Einmalig, decimal Laufend, decimal Jahresbetrag, decimal SteuerProzent,
    DateTime ErstelltAm, string? ErstelltVon, DateTime? GeaendertAm,
    List<AuswahlEintrag> Mitarbeiter, bool DarfSchreiben, bool MitDeckblatt = true,
    string Art = "neu", int? AboId = null, string? AboNummer = null, bool AboProbe = false, DateOnly? AboVerlaengerungAm = null,
    int? Restmonate = null, DateTime? BestelltAm = null, int LaufzeitMonate = 12,
    string? Bestellnummer = null, bool EinmaligBerechnet = false);
