using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>
/// Ein Rechnungslauf (ANFORDERUNGEN.md, „Rechnungslauf im Schatten“): rechnet zu einem Stichtag
/// für alle eigenen Abos, was zu berechnen ist, und erzeugt die Rechnungen. Vor dem Stichtag der
/// Umstellung ist es ein Schattenlauf — Probe-Rechnungen ohne Nummer, nichts wird versendet,
/// weder an Kunden noch an DATEV.
/// </summary>
public class Rechnungslauf
{
    public int Id { get; set; }

    /// <summary>Berechnet wird, was bis zu diesem Tag fällig geworden ist.</summary>
    public DateOnly Stichtag { get; set; }

    public DateTime ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }
    public Mitarbeiter? ErstelltVon { get; set; }

    public List<Rechnung> Rechnungen { get; set; } = [];
}

/// <summary>
/// Ein Beleg: Rechnung (zu einem Abo oder zu einem bestellten Einmalangebot), Gutschrift oder Storno.
/// Eine Rechnung aus dem Lauf merkt sich, wie das Abo vor ihr stand — damit sich der Lauf
/// zurücknehmen lässt, solange er nicht festgeschrieben ist. Festgeschrieben ist ein Beleg
/// unveränderlich; korrigiert wird dann nur noch mit Gutschrift oder Storno (<see cref="Belegregeln"/>).
/// </summary>
public class Rechnung
{
    public int Id { get; set; }

    public RechnungArt Art { get; set; }

    /// <summary>Gutschrift und Storno: die Rechnung, auf die sich der Beleg bezieht.</summary>
    public int? BezugRechnungId { get; set; }
    public Rechnung? BezugRechnung { get; set; }

    /// <summary>Gutschrift und Storno: warum — steht auf dem Beleg.</summary>
    public string? Grund { get; set; }

    /// <summary>„de“ oder „en“ — in dieser Sprache entsteht das PDF.</summary>
    public string Sprache { get; set; } = AngebotRegeln.Deutsch;

    /// <summary>Festgeschrieben: ab dann unveränderlich, der Lauf lässt sich nicht mehr zurücknehmen.</summary>
    public DateTime? FestgeschriebenAm { get; set; }
    public int? FestgeschriebenVonId { get; set; }
    public Mitarbeiter? FestgeschriebenVon { get; set; }

    public DateTime ErstelltAm { get; set; }

    /// <summary>Rechnungsnummer — erst ab dem Stichtag der Umstellung vergeben; vorher leer.</summary>
    public string? Nummer { get; set; }

    /// <summary>Fortlaufende Nummer der Probe-Rechnungen („Probe-Rechnung 7“).</summary>
    public int ProbeNr { get; set; }

    /// <summary>Leer bei Gutschrift und Storno — sie entstehen von Hand, nicht im Lauf.</summary>
    public int? RechnungslaufId { get; set; }
    public Rechnungslauf? Rechnungslauf { get; set; }

    public int KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    public int? AboId { get; set; }
    public Abo? Abo { get; set; }

    /// <summary>Nummer des Abos zum Zeitpunkt der Rechnung — bleibt lesbar, auch wenn das Probe-Abo gelöscht wird.</summary>
    public string? AboNummer { get; set; }

    public DateOnly Rechnungsdatum { get; set; }

    /// <summary>Leistungszeitraum über alle Zeilen.</summary>
    public DateOnly? LeistungVon { get; set; }
    public DateOnly? LeistungBis { get; set; }

    /// <summary>Die Bestellnummer des Kunden, die für diesen Zeitraum gilt (<see cref="AboRegeln.BestellnummerFuer"/>).</summary>
    public string? Bestellnummer { get; set; }
    public string? Kundenreferenz { get; set; }

    public AngebotSteuerfall Steuerfall { get; set; }
    public int ZahlungszielTage { get; set; }

    public decimal Netto { get; set; }
    public decimal SteuerProzent { get; set; }
    public decimal Steuer { get; set; }
    public decimal Brutto { get; set; }

    /// <summary>Die Rechnung hat einen neuen Abrechnungszeitraum eröffnet und den Verlängerungstermin weitergeschoben.</summary>
    public bool NeuerZeitraum { get; set; }

    // --- Stand des Abos vor dieser Rechnung (zum Zurücknehmen) ---
    public DateOnly? VorherNaechsteVerlaengerung { get; set; }
    public DateOnly? VorherAbgerechnetBis { get; set; }
    public string? VorherBestellnummer { get; set; }
    public string? VorherFolgeBestellnummer { get; set; }

    public List<RechnungPosition> Positionen { get; set; } = [];
}

public class RechnungPosition
{
    public int Id { get; set; }

    public int RechnungId { get; set; }
    public Rechnung? Rechnung { get; set; }

    public int Reihenfolge { get; set; }

    public RechnungZeile Art { get; set; }

    public required string Bezeichnung { get; set; }
    public string? Beschreibung { get; set; }

    public decimal Menge { get; set; }

    /// <summary>Netto je Monat oder je Jahr wie am Abo; bei einmaligen Zeilen der Preis selbst.</summary>
    public decimal Einzelpreis { get; set; }

    public AngebotPreisangabe Preisangabe { get; set; }

    /// <summary>Abo-Monate, für die berechnet (oder gutgeschrieben) wird; leer bei einmaligen Zeilen.</summary>
    public int? Monate { get; set; }
    public DateOnly? Von { get; set; }
    public DateOnly? Bis { get; set; }

    /// <summary>Netto, negativ bei einer Gutschrift.</summary>
    public decimal Betrag { get; set; }

    /// <summary>Die Abo-Position hinter der Zeile und ihr Abrechnungsstand vor dieser Rechnung (zum Zurücknehmen).</summary>
    public int? AboPositionId { get; set; }
    public DateOnly? VorherAbgerechnetBis { get; set; }

    /// <summary>Einmalige Zeile: das Angebot, aus dem sie stammt.</summary>
    public int? AngebotId { get; set; }
}

public enum RechnungArt
{
    Rechnung = 0,
    /// <summary>Rechnungskorrektur: schreibt einen Teil einer festgeschriebenen Rechnung gut.</summary>
    Gutschrift = 1,
    /// <summary>Hebt eine festgeschriebene Rechnung ganz auf.</summary>
    Storno = 2,
}

/// <summary>
/// Gutschrift und Storno zu einer festgeschriebenen Rechnung — ohne Datenbank prüfbar. Das Original
/// bleibt, wie es ist; der neue Beleg trägt die Gegenbeträge und den Bezug.
/// </summary>
public static class Belegregeln
{
    /// <summary>
    /// Vor dem Stichtag der Umstellung tragen festgeschriebene Belege eine Probe-Nummer:
    /// „PROBE-2026-0001“, je Jahr des Belegdatums neu ab 0001 (MP 17.12.2026). Rechnung, Gutschrift
    /// und Storno teilen sich eine Zählung.
    /// </summary>
    public const string ProbePraefix = "PROBE";

    public static string NummernkreisSchluessel(int jahr) => $"Rechnung-{jahr}";

    public static string NummernPraefix(int jahr) => $"{ProbePraefix}-{jahr}-";

    public const string NummernFormat = "D4";

    /// <summary>Ein Probe-Beleg: noch ohne Nummer oder mit Probe-Nummer — er wird nie versendet und lässt sich wegräumen.</summary>
    public static bool IstProbe(string? nummer) =>
        string.IsNullOrWhiteSpace(nummer) || nummer.StartsWith(ProbePraefix + "-", StringComparison.OrdinalIgnoreCase);

    /// <param name="Reihenfolge">Zeile der Rechnung (<see cref="RechnungPosition.Reihenfolge"/>).</param>
    /// <param name="Betrag">Was gutgeschrieben wird, netto und positiv.</param>
    public sealed record GutschriftZeile(int Reihenfolge, decimal Betrag);

    /// <summary>Was von der Rechnung nach allen bisherigen Gutschriften noch offen steht (netto).</summary>
    public static decimal Rest(decimal nettoRechnung, IEnumerable<decimal> nettoBisherigerBelege) =>
        nettoRechnung + nettoBisherigerBelege.Sum();

    /// <returns>Fehlertext — oder leer, wenn sich die Rechnung stornieren lässt.</returns>
    public static string? StornoPruefen(Rechnung original, bool hatBelege)
    {
        if (original.Art != RechnungArt.Rechnung)
            return "Stornieren lässt sich nur eine Rechnung — keine Gutschrift und kein Storno.";
        if (original.FestgeschriebenAm is null)
            return "Die Rechnung ist noch nicht festgeschrieben — bitte den Lauf zurücknehmen statt zu stornieren.";
        if (hatBelege)
            return "Zu dieser Rechnung gibt es schon eine Gutschrift oder ein Storno.";
        return null;
    }

    /// <returns>Fehlertext — oder leer, wenn die Gutschrift so möglich ist.</returns>
    public static string? GutschriftPruefen(Rechnung original, IReadOnlyCollection<GutschriftZeile> zeilen,
        IEnumerable<decimal> nettoBisherigerBelege, bool storniert)
    {
        if (original.Art != RechnungArt.Rechnung)
            return "Eine Gutschrift bezieht sich immer auf eine Rechnung.";
        if (original.FestgeschriebenAm is null)
            return "Die Rechnung ist noch nicht festgeschrieben — bitte den Lauf zurücknehmen und neu rechnen.";
        if (storniert)
            return "Die Rechnung ist storniert.";
        if (zeilen.Count == 0)
            return "Bitte mindestens eine Zeile mit Betrag wählen.";
        if (zeilen.GroupBy(z => z.Reihenfolge).Any(g => g.Count() > 1))
            return "Jede Zeile kann nur einmal gewählt werden.";
        foreach (var z in zeilen)
        {
            var zeile = original.Positionen.FirstOrDefault(p => p.Reihenfolge == z.Reihenfolge);
            if (zeile is null || zeile.Betrag <= 0)
                return "Gutschreiben lässt sich nur eine Zeile mit positivem Betrag.";
            if (z.Betrag <= 0 || decimal.Round(z.Betrag, 2) != z.Betrag)
                return $"„{zeile.Bezeichnung}“: Bitte einen Betrag über 0 mit höchstens zwei Nachkommastellen eintragen.";
            if (z.Betrag > zeile.Betrag)
                return $"„{zeile.Bezeichnung}“: Mehr als der Betrag der Zeile lässt sich nicht gutschreiben.";
        }
        if (zeilen.Sum(z => z.Betrag) > Rest(original.Netto, nettoBisherigerBelege))
            return "Mit den bisherigen Gutschriften zusammen wäre das mehr, als die Rechnung netto ausmacht.";
        return null;
    }

    /// <summary>Das Storno: jede Zeile der Rechnung mit Gegenbetrag.</summary>
    public static Rechnung Storno(Rechnung original, DateOnly datum, string? grund) =>
        Beleg(original, RechnungArt.Storno, datum, grund,
            original.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).Select(p => (p, -p.Betrag)));

    /// <summary>Die Gutschrift: die gewählten Zeilen mit dem gewählten Betrag, negativ.</summary>
    public static Rechnung Gutschrift(Rechnung original, DateOnly datum, string? grund, IEnumerable<GutschriftZeile> zeilen) =>
        Beleg(original, RechnungArt.Gutschrift, datum, grund,
            zeilen.OrderBy(z => z.Reihenfolge).Select(z => (original.Positionen.First(p => p.Reihenfolge == z.Reihenfolge), -z.Betrag)));

    private static Rechnung Beleg(Rechnung original, RechnungArt art, DateOnly datum, string? grund,
        IEnumerable<(RechnungPosition Zeile, decimal Betrag)> zeilen)
    {
        var beleg = new Rechnung
        {
            Art = art,
            BezugRechnungId = original.Id,
            Grund = string.IsNullOrWhiteSpace(grund) ? null : grund.Trim(),
            Sprache = original.Sprache,
            KundeId = original.KundeId,
            AboId = original.AboId,
            AboNummer = original.AboNummer,
            Rechnungsdatum = datum,
            LeistungVon = original.LeistungVon,
            LeistungBis = original.LeistungBis,
            Bestellnummer = original.Bestellnummer,
            Kundenreferenz = original.Kundenreferenz,
            Steuerfall = original.Steuerfall,
            ZahlungszielTage = original.ZahlungszielTage,
            SteuerProzent = original.SteuerProzent,
        };
        var nr = 0;
        foreach (var (p, betrag) in zeilen)
        {
            // Volle Zeile: Einzelpreis und Monate wie im Original, die Menge mit Minus — so stimmt Menge × Preis
            // mit dem Betrag überein; Teilbetrag: eine Einheit zum Betrag
            var voll = betrag == -p.Betrag;
            beleg.Positionen.Add(new RechnungPosition
            {
                Reihenfolge = ++nr,
                Art = p.Art switch
                {
                    RechnungZeile.Einmalig => RechnungZeile.Einmalig,
                    RechnungZeile.Gutschrift => RechnungZeile.Laufend,
                    _ => RechnungZeile.Gutschrift,
                },
                Bezeichnung = p.Bezeichnung,
                Beschreibung = p.Beschreibung,
                Menge = voll ? -p.Menge : 1,
                Einzelpreis = voll ? p.Einzelpreis : betrag,
                Preisangabe = p.Preisangabe,
                Monate = voll ? p.Monate : null,
                Von = p.Von,
                Bis = p.Bis,
                Betrag = betrag,
            });
        }
        Summen(beleg);
        return beleg;
    }

    /// <summary>Netto, Steuer und Brutto aus den Zeilen; der Steuersatz steht schon am Beleg.</summary>
    public static void Summen(Rechnung r)
    {
        r.Netto = r.Positionen.Sum(z => z.Betrag);
        r.Steuer = Math.Round(r.Netto * r.SteuerProzent / 100m, 2, MidpointRounding.AwayFromZero);
        r.Brutto = r.Netto + r.Steuer;
    }
}

public enum RechnungZeile
{
    /// <summary>Laufende Position für einen Zeitraum — der erste, ein neuer oder der Rest nach einer Erweiterung.</summary>
    Laufend = 0,
    /// <summary>Einmalige Position aus dem bestellten Angebot (z. B. Schulung).</summary>
    Einmalig = 1,
    /// <summary>Schon berechnete Monate einer Position, die vorzeitig endet (Wechsel von Volumen oder Stufe).</summary>
    Gutschrift = 2,
}

/// <summary>
/// Was für ein Abo zu einem Stichtag zu berechnen ist — ohne Datenbank prüfbar. Jede Position trägt,
/// bis wann sie abgerechnet ist; daraus ergeben sich von selbst die erste Rechnung, der neue
/// Zeitraum, die Nachberechnung einer Erweiterung und die Gutschrift einer abgelösten Position.
/// Gerechnet wird in ganzen Abo-Monaten ab dem Tag des Startdatums (<see cref="AboRegeln.MonateBis"/>).
/// </summary>
public static class Abrechnung
{
    public sealed record AboStand(
        DateOnly Beginn, DateOnly NaechsteVerlaengerung, int IntervallMonate, DateOnly? AbgerechnetBis, DateOnly? Ende,
        AboVerlaengerung Verlaengerung, string? FolgeBestellnummer, AngebotPreisangabe Preisangabe);

    public sealed record PositionStand(
        int Id, decimal Menge, decimal? Einzelpreis, DateOnly? GueltigAb, DateOnly? GueltigBis, DateOnly? AbgerechnetBis);

    /// <param name="NeuAbgerechnetBis">Stand der Position nach dieser Rechnung; leer = (wieder) nichts berechnet.</param>
    public sealed record Zeile(int PositionId, RechnungZeile Art, DateOnly Von, DateOnly Bis, int Monate, decimal Betrag, DateOnly? NeuAbgerechnetBis);

    /// <param name="AbgerechnetBis">Bis wann das Abo nach dieser Rechnung abgerechnet ist.</param>
    /// <param name="NeuerZeitraum">Die Verlängerung ist erreicht: Der nächste Zeitraum wird berechnet, der Termin rückt weiter.</param>
    /// <param name="Zurueckgehalten">Warum der fällige neue Zeitraum nicht berechnet wird (Bestellung fehlt).</param>
    /// <param name="OhnePreis">Positionen ohne Preis — sie fehlen in der Rechnung.</param>
    public sealed record Ergebnis(DateOnly? AbgerechnetBis, bool NeuerZeitraum, List<Zeile> Zeilen, string? Zurueckgehalten, int OhnePreis);

    public static Ergebnis Berechnen(AboStand abo, IEnumerable<PositionStand> positionen, DateOnly stichtag)
    {
        var intervall = abo.IntervallMonate > 0 ? abo.IntervallMonate : 12;
        var ziel = abo.AbgerechnetBis;
        var neuerZeitraum = false;
        string? zurueckgehalten = null;

        if (abo.AbgerechnetBis is null)
        {
            // Erste Rechnung: der Zeitraum ab Beginn, im Voraus
            if (abo.Beginn <= stichtag)
                ziel = abo.NaechsteVerlaengerung.AddDays(-1);
        }
        else if (abo.NaechsteVerlaengerung <= stichtag && abo.AbgerechnetBis < abo.NaechsteVerlaengerung)
        {
            if (abo.Ende is { } ende && ende < abo.NaechsteVerlaengerung)
            {
                // Gekündigt zum Ende des Zeitraums: keine weitere Rechnung
            }
            else if (abo.Verlaengerung == AboVerlaengerung.NurMitBestellung && string.IsNullOrWhiteSpace(abo.FolgeBestellnummer))
                zurueckgehalten = $"Am {abo.NaechsteVerlaengerung:dd.MM.yyyy} abgelaufen, die neue Bestellung des Kunden fehlt.";
            else
            {
                ziel = abo.NaechsteVerlaengerung.AddMonths(intervall).AddDays(-1);
                neuerZeitraum = true;
            }
        }

        var zeilen = new List<Zeile>();
        var ohnePreis = 0;
        if (ziel is not { } bis)
            return new Ergebnis(null, false, zeilen, zurueckgehalten, 0);

        foreach (var p in positionen)
        {
            if (p.Einzelpreis is not { } preis)
            {
                ohnePreis++;
                continue;
            }
            var start = p.GueltigAb is { } ab && ab > abo.Beginn ? ab : abo.Beginn;
            // Bis wann die Position berechnet sein soll; endet sie vor ihrem Start, ist nichts zu berechnen
            var soll = p.GueltigBis is { } letzter && letzter < bis ? letzter : bis;
            if (soll < start)
                soll = start.AddDays(-1);
            var ist = p.AbgerechnetBis ?? start.AddDays(-1);
            var betrag = AngebotRegeln.Betrag(p.Menge, preis);
            DateOnly? neu = soll < start ? null : soll;

            if (soll > ist)
            {
                var von = ist.AddDays(1);
                var monate = AboRegeln.MonateBis(von, soll.AddDays(1));
                zeilen.Add(new Zeile(p.Id, RechnungZeile.Laufend, von, soll, monate, AboRegeln.Anteilig(betrag, abo.Preisangabe, monate), neu));
            }
            else if (soll < ist)
            {
                // Schon berechnet, aber die Position endet früher (Wechsel): die restlichen Monate zurück
                var von = soll.AddDays(1);
                var monate = AboRegeln.MonateBis(von, ist.AddDays(1));
                zeilen.Add(new Zeile(p.Id, RechnungZeile.Gutschrift, von, ist, monate, -AboRegeln.Anteilig(betrag, abo.Preisangabe, monate), neu));
            }
        }
        return new Ergebnis(bis, neuerZeitraum, zeilen, zurueckgehalten, ohnePreis);
    }
}
