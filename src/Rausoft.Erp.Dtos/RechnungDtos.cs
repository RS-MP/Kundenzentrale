namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Rechnungslauf im Schatten und Belege (ANFORDERUNGEN.md, „Rechnungslauf im
// Schatten“, „Belege“): Probe-Belege ohne Nummer, nichts wird versendet.
// Belegart: „rechnung“, „gutschrift“, „storno“. Zeilenart: „laufend“,
// „einmalig“, „gutschrift“. Preisangabe: „monat“ oder „jahr“. Sprache: „de“/„en“.
// ---------------------------------------------------------------------------

/// <param name="DarfLaufen">Buchhaltung oder Admin: Lauf durchführen, zurücknehmen, festschreiben; Gutschrift und Storno.</param>
public record RechnungZugang(bool DarfLesen, bool DarfLaufen);

/// <param name="Nr">Nummer der Zeile auf dem Beleg — damit wählt die Gutschrift ihre Zeilen.</param>
public record RechnungZeileAnsicht(
    string Art, string Bezeichnung, string? Beschreibung, decimal Menge, decimal Einzelpreis, string Preisangabe,
    int? Monate, DateOnly? Von, DateOnly? Bis, decimal Betrag, int Nr = 0);

/// <param name="Id">0 in der Vorschau — die Rechnung gibt es dann noch nicht.</param>
/// <param name="NeuerZeitraum">Die Rechnung eröffnet einen neuen Abrechnungszeitraum; der Verlängerungstermin rückt weiter.</param>
/// <param name="AngebotId">Rechnung ohne Abo: das bestellte Einmalangebot.</param>
/// <param name="Belege">Gutschriften und Storno zu dieser Rechnung.</param>
/// <param name="Rest">Was nach allen Gutschriften netto von der Rechnung übrig ist.</param>
/// <param name="LeitwegId">Leitweg-ID des Kunden (Behörde) — dann gibt es die Rechnung auch als XRechnung.</param>
/// <param name="XRechnungFehlt">Nur mit Leitweg-ID: was für die XRechnung fehlt; leer = sie lässt sich holen.</param>
/// <param name="ERechnungFehlt">Was für die E-Rechnung (ZUGFeRD) fehlt; leer = das PDF trägt das Rechnungs-XML.</param>
/// <param name="NeuBerechnenMoeglich">Beim Storno lässt sich der Stand davor wiederherstellen — der nächste Lauf rechnet dann neu.</param>
public record RechnungAnsicht(
    int Id, string Kennung, bool Probe, int? LaufId, DateOnly? LaufStichtag,
    int KundeId, string Kunde, string? Kundennummer, int? AboId, string? AboNummer,
    DateOnly Rechnungsdatum, DateOnly? LeistungVon, DateOnly? LeistungBis, string? Bestellnummer, string? Kundenreferenz,
    string Steuerfall, int ZahlungszielTage, DateOnly Faellig,
    decimal Netto, decimal SteuerProzent, decimal Steuer, decimal Brutto, bool NeuerZeitraum,
    List<RechnungZeileAnsicht> Zeilen,
    string Art = "rechnung", string Sprache = "de", DateTime? FestgeschriebenAm = null, string? FestgeschriebenVon = null,
    string? Grund = null, int? BezugId = null, string? BezugKennung = null, int? AngebotId = null, string? AngebotKennung = null,
    List<RechnungKurz>? Belege = null, bool Storniert = false, decimal Rest = 0, bool NeuBerechnenMoeglich = false,
    List<string>? ERechnungFehlt = null, string? LeitwegId = null, List<string>? XRechnungFehlt = null);

public record RechnungZurueckgehalten(int AboId, string AboNummer, int KundeId, string Kunde, string Grund);

/// <param name="Hinweise">Was in den Rechnungen fehlt, z. B. Positionen ohne Preis.</param>
public record RechnungslaufVorschau(
    DateOnly Stichtag, List<RechnungAnsicht> Rechnungen, List<RechnungZurueckgehalten> Zurueckgehalten, List<string> Hinweise, decimal Netto);

public record RechnungKurz(
    int Id, string Kennung, int KundeId, string Kunde, int? AboId, string? AboNummer, DateOnly Rechnungsdatum,
    DateOnly? LeistungVon, DateOnly? LeistungBis, string? Bestellnummer, decimal Netto, decimal Brutto,
    string Art = "rechnung", bool Festgeschrieben = false, bool Storniert = false, string? BezugKennung = null);

/// <param name="Zuruecknehmbar">Nicht festgeschrieben, und für jedes seiner Abos die jüngste Rechnung.</param>
/// <param name="Festgeschrieben">Alle Rechnungen des Laufs sind festgeschrieben.</param>
public record RechnungslaufEintrag(
    int Id, DateOnly Stichtag, DateTime ErstelltAm, string? ErstelltVon, decimal Netto, bool Zuruecknehmbar, List<RechnungKurz> Rechnungen,
    bool Festgeschrieben = false);

public record RechnungslaufStarten(DateOnly Stichtag);

/// <param name="NeuBerechnen">Abo (oder Einmalangebot) wieder auf den Stand vor der Rechnung stellen — der nächste Lauf berechnet neu.</param>
public record RechnungStornieren(string? Grund, bool NeuBerechnen);

/// <param name="Nr">Zeile der Rechnung.</param>
/// <param name="Betrag">Was gutgeschrieben wird — netto, positiv, höchstens der Betrag der Zeile.</param>
public record GutschriftZeileDaten(int Nr, decimal Betrag);

public record RechnungGutschreiben(string? Grund, List<GutschriftZeileDaten> Zeilen);

public record RechnungSpracheDaten(string Sprache);
