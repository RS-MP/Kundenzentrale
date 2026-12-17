using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>Wo ein Abo mit Blick auf die nächste Verlängerung steht.</summary>
public enum AboLage
{
    /// <summary>Verlängert sich von selbst — die Rechnung kommt ohne Zutun.</summary>
    Automatisch,
    /// <summary>Nur mit Bestellung, der Ablauf liegt noch weiter weg als der Vorlauf.</summary>
    NochNichtFaellig,
    /// <summary>Nur mit Bestellung, der Ablauf rückt näher: Der Kunde braucht ein Erneuerungsangebot.</summary>
    ErneuerungFaellig,
    /// <summary>Die Bestellung für den nächsten Zeitraum ist eingetragen.</summary>
    BestellungLiegtVor,
    /// <summary>Abgelaufen ohne Bestellung: Das Abo läuft weiter, die Rechnung wird zurückgehalten.</summary>
    RechnungZurueckgehalten,
    /// <summary>Gekündigt oder beendet: Das Abo endet an seinem Enddatum, eine Verlängerung gibt es nicht mehr.</summary>
    Gekuendigt,
}

/// <param name="Pausiert">„Bestellung ist auf dem Weg“ — bis zum Ende der Pause keine Aufgabe, keine Nachricht.</param>
public readonly record struct AboStand(AboLage Lage, bool Pausiert);

/// <summary>
/// Regeln des eigenen Abos (ANFORDERUNGEN.md, „Abo: Erneuerung, Upsell und Bestellnummer“), ohne
/// Datenbank prüfbar: anteilige Berechnung nach Monaten, welche Bestellnummer auf welche Rechnung
/// gehört und wann ein Abo mit Ablaufdatum ein Erneuerungsangebot braucht.
/// </summary>
public static class AboRegeln
{
    /// <summary>So viele Tage vor dem Ablauf entsteht die Aufgabe „Erneuerungsangebot erstellen“ (MP 15.12.2026).</summary>
    public const int VorlaufTage = 90;

    /// <summary>So lange lässt sich der Fall pausieren, wenn die Bestellung unterwegs ist (MP 15.12.2026).</summary>
    public const int PauseTage = 30;

    public const int MaxReferenz = 100;

    /// <summary>
    /// Monate von <paramref name="von"/> bis <paramref name="bis"/> (ausschließlich). Gerechnet wird in
    /// Abo-Monaten ab dem Tag des Startdatums (Abo vom 11.12.: 11.12.–10.01., 11.01.–10.02. …), nie
    /// taggenau — „es gibt bei uns keine halben Monate“ (MP 15.12.2026). <paramref name="bis"/> ist ein
    /// Verlängerungstermin und liegt damit auf einer Monatsgrenze; der Abo-Monat, in den
    /// <paramref name="von"/> fällt, zählt ganz.
    /// </summary>
    public static int MonateBis(DateOnly von, DateOnly bis)
    {
        if (bis <= von)
            return 0;
        var monate = (bis.Year - von.Year) * 12 + bis.Month - von.Month;
        return bis.Day > von.Day ? monate + 1 : monate;
    }

    /// <summary>
    /// Für wie viele Monate eine Erweiterung bis zur regulären Verlängerung berechnet wird —
    /// mindestens einer, höchstens das Intervall. Ohne Verlängerungstermin das ganze Intervall.
    /// </summary>
    public static int Restmonate(DateOnly ab, DateOnly? naechsteVerlaengerung, int intervallMonate)
    {
        var intervall = intervallMonate > 0 ? intervallMonate : 12;
        return naechsteVerlaengerung is { } termin ? Math.Clamp(MonateBis(ab, termin), 1, intervall) : intervall;
    }

    /// <summary>
    /// Beginn des Abo-Monats, in den <paramref name="tag"/> fällt — ab dann wird eine Erweiterung berechnet.
    /// Abo-Monate zählen vom Verlängerungstermin zurück (gleicher Tag im Monat wie das Startdatum).
    /// </summary>
    public static DateOnly MonatsBeginn(DateOnly tag, DateOnly naechsteVerlaengerung) =>
        tag >= naechsteVerlaengerung ? naechsteVerlaengerung : naechsteVerlaengerung.AddMonths(-MonateBis(tag, naechsteVerlaengerung));

    /// <summary>Betrag einer laufenden Summe für eine Anzahl Monate.</summary>
    public static decimal Anteilig(decimal laufend, AngebotPreisangabe preisangabe, int monate) =>
        preisangabe == AngebotPreisangabe.JeMonat
            ? laufend * monate
            : Math.Round(laufend * monate / 12m, 2, MidpointRounding.AwayFromZero);

    public static bool Gilt(DateOnly? gueltigAb, DateOnly? gueltigBis, DateOnly tag) =>
        (gueltigAb is null || gueltigAb <= tag) && (gueltigBis is null || tag <= gueltigBis);

    /// <summary>
    /// Was für den Zeitraum ab <paramref name="zeitraumBeginn"/> (ein Intervall lang) zu berechnen
    /// ist: jede Position für die Monate, die sie in diesem Zeitraum gilt. Positionen ohne Preis
    /// (aus Odoo ohne Preis importiert) zählen nicht mit.
    /// </summary>
    public static decimal Zeitraumbetrag(
        IEnumerable<(decimal Menge, decimal? Einzelpreis, DateOnly? GueltigAb, DateOnly? GueltigBis)> positionen,
        AngebotPreisangabe preisangabe, DateOnly zeitraumBeginn, int intervallMonate = 12)
    {
        var intervall = intervallMonate > 0 ? intervallMonate : 12;
        var ende = zeitraumBeginn.AddMonths(intervall);
        decimal summe = 0;
        foreach (var p in positionen)
        {
            if (p.Einzelpreis is not { } preis)
                continue;
            var von = p.GueltigAb is { } ab && ab > zeitraumBeginn ? ab : zeitraumBeginn;
            var bis = p.GueltigBis is { } letzter && letzter.AddDays(1) < ende ? letzter.AddDays(1) : ende;
            var monate = Math.Clamp(MonateBis(von, bis), 0, intervall);
            summe += Anteilig(AngebotRegeln.Betrag(p.Menge, preis), preisangabe, monate);
        }
        return summe;
    }

    /// <summary>
    /// Die Bestellnummer, die auf die Rechnung für den Zeitraum ab <paramref name="zeitraumBeginn"/>
    /// gehört: die dauerhafte immer, sonst die des laufenden Zeitraums bzw. — ab der nächsten
    /// Verlängerung — die neue.
    /// </summary>
    public static string? BestellnummerFuer(
        string? bestellnummer, bool dauerhaft, string? folgeBestellnummer, DateOnly? naechsteVerlaengerung, DateOnly zeitraumBeginn)
    {
        if (dauerhaft)
            return Leer(bestellnummer);
        return naechsteVerlaengerung is { } termin && zeitraumBeginn >= termin ? Leer(folgeBestellnummer) : Leer(bestellnummer);
    }

    public static AboStand Stand(
        AboVerlaengerung verlaengerung, string? folgeBestellnummer, DateOnly? naechsteVerlaengerung,
        DateOnly? pausiertBis, DateOnly heute, DateOnly? ende = null)
    {
        if (ende is not null)
            return new(AboLage.Gekuendigt, false);
        if (verlaengerung == AboVerlaengerung.Automatisch)
            return new(AboLage.Automatisch, false);
        if (Leer(folgeBestellnummer) is not null)
            return new(AboLage.BestellungLiegtVor, false);
        if (naechsteVerlaengerung is not { } termin)
            return new(AboLage.NochNichtFaellig, false);
        var pausiert = pausiertBis is { } bis && bis >= heute;
        if (heute >= termin)
            return new(AboLage.RechnungZurueckgehalten, pausiert);
        return heute >= termin.AddDays(-VorlaufTage)
            ? new(AboLage.ErneuerungFaellig, pausiert)
            : new(AboLage.NochNichtFaellig, false);
    }

    /// <summary>Die Lage in einem Satz, wie sie in der Liste und auf der Seite des Abos steht.</summary>
    public static string StandText(AboStand stand, DateOnly? naechsteVerlaengerung, DateOnly? pausiertBis, DateOnly? ende = null)
    {
        if (stand.Lage == AboLage.Gekuendigt)
            return ende is { } letzter ? $"Endet am {letzter:dd.MM.yyyy} — danach wird nichts mehr berechnet, der Zugang des Kunden wird deaktiviert." : "Beendet.";
        var termin = naechsteVerlaengerung is { } t ? t.ToString("dd.MM.yyyy") : "—";
        var pause = stand.Pausiert && pausiertBis is { } bis ? $" · pausiert bis {bis:dd.MM.yyyy}, Bestellung ist unterwegs" : "";
        return stand.Lage switch
        {
            AboLage.Automatisch => naechsteVerlaengerung is null
                ? "Verlängert sich automatisch."
                : $"Verlängert sich automatisch am {termin} — die Rechnung kommt ohne Zutun.",
            AboLage.NochNichtFaellig => naechsteVerlaengerung is null
                ? "Nur mit neuer Bestellung — ein Ablaufdatum ist nicht eingetragen."
                : $"Läuft am {termin} ab. Das Erneuerungsangebot wird {VorlaufTage} Tage vorher fällig.",
            AboLage.ErneuerungFaellig => $"Läuft am {termin} ab — der Kunde braucht ein Erneuerungsangebot, um bestellen zu können.{pause}",
            AboLage.BestellungLiegtVor => $"Bestellung für den Zeitraum ab {termin} liegt vor — die Rechnung kann gestellt werden.",
            _ => $"Am {termin} abgelaufen, ohne neue Bestellung: Das Abo läuft weiter, die Rechnung wird zurückgehalten.{pause}",
        };
    }

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
