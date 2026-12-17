using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Vertrieb;

/// <summary>
/// Eigenes Angebot (ANFORDERUNGEN.md, „Angebot — Vorgaben von MP“ und „was die Muster aus Odoo
/// zeigen“, 15.12.2026). Die Positionen kommen aus dem Produktkatalog oder werden von Hand
/// gepflegt — „es ist bei uns nicht immer alles Standard“: alte Produkte, eigene Schulungspreise,
/// Abzugspositionen mit Laufzeit.
/// <para>
/// Bis zum Stichtag der Umstellung führt Odoo die Angebote. Was hier entsteht, ist ein
/// Probe-Angebot zum Durchspielen: ohne S-Nummer (<see cref="Nummer"/> bleibt leer) und ohne
/// Versand — sonst gäbe es zwei Nummern je Vorgang.
/// </para>
/// </summary>
public class Angebot
{
    public int Id { get; set; }

    /// <summary>Angebotsnummer (S…) — erst ab dem Stichtag vergeben; vorher leer.</summary>
    public string? Nummer { get; set; }

    /// <summary>
    /// Fortlaufende Nummer der Probe-Angebote („Probe 12“). Eigene Zählung, weil die Datenbank-Id nach
    /// einem Neustart des Servers springen kann — „Probe 1002“ sähe nach einer echten Nummer aus.
    /// </summary>
    public int ProbeNr { get; set; }

    public int KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    public int? VerkaufschanceId { get; set; }
    public Verkaufschance? Verkaufschance { get; set; }

    /// <summary>„de“ oder „en“ — in dieser Sprache wird das Angebot erzeugt.</summary>
    public string Sprache { get; set; } = AngebotRegeln.Deutsch;

    public DateOnly Angebotsdatum { get; set; }
    public DateOnly GueltigBis { get; set; }

    public int? VerkaeuferId { get; set; }
    public Mitarbeiter? Verkaeufer { get; set; }

    /// <summary>Bestell- oder Vorgangsnummer des Kunden, falls er eine nennt.</summary>
    public string? Kundenreferenz { get; set; }

    public int ZahlungszielTage { get; set; } = AngebotRegeln.StandardZahlungsziel;

    public AngebotSteuerfall Steuerfall { get; set; }

    /// <summary>
    /// Wie die laufenden Preise angegeben sind: je Monat oder je Jahr (MP 15.12.2026). In Rechnung
    /// gestellt wird das Abo in beiden Fällen jährlich — siehe <see cref="AngebotRegeln.Summen"/>.
    /// </summary>
    public AngebotPreisangabe Preisangabe { get; set; }

    /// <summary>
    /// Das Deckblatt gehört immer dazu; die Nachschaltseiten (Leistungsumfang und Preise des SaaS)
    /// nur, wenn sie zum Angebot passen — bei einem alten Produkt nicht.
    /// </summary>
    public bool MitNachschaltseiten { get; set; } = true;

    /// <summary>Das Deckblatt ist die Regel; je Angebot abwählbar, wo es keinen Sinn ergibt (MP 15.12.2026).</summary>
    public bool MitDeckblatt { get; set; } = true;

    /// <summary>Text unter den Positionen; leer = Standardtext (<see cref="AngebotRegeln.StandardText"/>).</summary>
    public string? Text { get; set; }

    /// <summary>Preislisten-Version, aus der die Katalog-Positionen übernommen wurden.</summary>
    public int? PreislistenVersion { get; set; }

    /// <summary>Neu, Erweiterung (Upsell) oder Erneuerung — steht sichtbar am Angebot (MP 15.12.2026).</summary>
    public AngebotArt Art { get; set; }

    /// <summary>
    /// Das Abo, auf das sich Erweiterung oder Erneuerung bezieht; bei einem neuen Angebot das Abo,
    /// das aus der Bestellung entstanden ist.
    /// </summary>
    public int? AboId { get; set; }
    public Rausoft.Erp.Domain.Subscriptions.Abo? Abo { get; set; }

    /// <summary>Der Kunde hat bestellt — ab dann ist das Angebot nicht mehr änderbar.</summary>
    public DateTime? BestelltAm { get; set; }

    /// <summary>
    /// Einmalangebot (nur einmalige Positionen, kein Abo): Bestellnummer des Kunden für die Rechnung.
    /// Bei einem Angebot mit Abo steht die Bestellnummer am Abo.
    /// </summary>
    public string? Bestellnummer { get; set; }

    /// <summary>
    /// Laufzeit des Abos in Monaten — die Regel sind 12, ganz selten wünscht ein Kunde 6 (MP 15.12.2026).
    /// Berechnet wird je Laufzeit im Voraus; das Abo verlängert sich um dieselbe Dauer.
    /// </summary>
    public int LaufzeitMonate { get; set; } = AngebotRegeln.StandardLaufzeit;

    /// <summary>Die einmaligen Positionen des bestellten Angebots stehen schon auf einer Rechnung.</summary>
    public bool EinmaligBerechnet { get; set; }

    public List<AngebotPosition> Positionen { get; set; } = [];

    public DateTime ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }
    public Mitarbeiter? ErstelltVon { get; set; }
    public DateTime? GeaendertAm { get; set; }

    public byte[] RowVersion { get; set; } = [];
}

public class AngebotPosition
{
    public int Id { get; set; }
    public int AngebotId { get; set; }
    public Angebot? Angebot { get; set; }

    public int Reihenfolge { get; set; }

    /// <summary>Schlüssel der Katalog-Position (z. B. „saas.professional.5000“); leer = von Hand angelegt.</summary>
    public string? KatalogSchluessel { get; set; }

    public required string Bezeichnung { get; set; }

    /// <summary>Erläuterung unter der Bezeichnung, auch mehrzeilig.</summary>
    public string? Beschreibung { get; set; }

    public decimal Menge { get; set; } = 1;

    /// <summary>Netto; bei laufenden Positionen je Monat oder je Jahr laut <see cref="Angebot.Preisangabe"/>. Negativ = Abzug.</summary>
    public decimal Einzelpreis { get; set; }

    public bool Einmalig { get; set; }

    /// <summary>Laufende Position gilt nur so viele Monate (z. B. Verrechnung einer alten Lizenz über 24 Monate); leer = unbefristet.</summary>
    public int? BefristetMonate { get; set; }

    /// <summary>Rabatt auf diese Position: in Prozent oder als fester Betrag (MP 15.12.2026).</summary>
    public AngebotRabatt Rabatt { get; set; }

    /// <summary>Prozentsatz (0–100) oder fester Betrag für die ganze Position, in der Preisangabe des Angebots.</summary>
    public decimal RabattWert { get; set; }

    /// <summary>Der Rabatt gilt nur so viele Monate (z. B. 12 = im ersten Jahr); leer = dauerhaft. Nur bei laufenden Positionen.</summary>
    public int? RabattMonate { get; set; }
}

public enum AngebotRabatt
{
    Keiner = 0,
    Prozent = 1,
    /// <summary>Fester Betrag für die ganze Position (nicht je Einheit).</summary>
    Betrag = 2,
}

public enum AngebotArt
{
    Neu = 0,
    /// <summary>Zusätzliche Positionen zum laufenden Abo, anteilig bis zur nächsten Verlängerung.</summary>
    Erweiterung = 1,
    /// <summary>Die Positionen des Abos für den nächsten Zeitraum.</summary>
    Erneuerung = 2,
}

public enum AngebotPreisangabe
{
    JeMonat = 0,
    JeJahr = 1,
}

public enum AngebotSteuerfall
{
    /// <summary>19 % Umsatzsteuer.</summary>
    Inland = 0,
    /// <summary>Kunde im EU-Ausland mit USt-IdNr.: 0 %, Steuerschuld beim Empfänger.</summary>
    EuAusland = 1,
    /// <summary>Kunde außerhalb der EU: 0 %.</summary>
    Drittland = 2,
}

/// <param name="Jahresbetrag">Was für die laufenden Positionen im ersten Jahr berechnet wird — unabhängig von der Preisangabe.</param>
public record AngebotSummen(decimal Einmalig, decimal Laufend, decimal Jahresbetrag, decimal SteuerProzent);

/// <summary>Regeln des Angebots, ohne Datenbank prüfbar.</summary>
public static class AngebotRegeln
{
    public const string Deutsch = "de";
    public const string Englisch = "en";

    public const int StandardZahlungsziel = 15;
    public const int StandardGueltigTage = 30;
    public const int StandardLaufzeit = 12;
    public const int MaxLaufzeit = 60;
    /// <summary>Katalog-Schlüssel einer Abzugsposition beim Wechsel: „abzug.“ + Schlüssel der Position, die sie ersetzt.</summary>
    public const string AbzugPraefix = "abzug.";
    public const int MaxPositionen = 60;
    public const int MaxBezeichnung = 300;
    public const int MaxBeschreibung = 2000;
    public const int MaxText = 4000;
    public const decimal MaxBetrag = 10_000_000m;

    /// <summary>Wie das Angebot heißt, solange es keine Nummer hat — erkennbar keine Angebotsnummer.</summary>
    public static string Kennung(string? nummer, int probeNr) => string.IsNullOrWhiteSpace(nummer) ? $"Probe {probeNr}" : nummer;

    /// <summary>Land in der Anschrift; das eigene Land (DE) ausgeschrieben, unbekannte Codes bleiben stehen.</summary>
    public static string? Land(string? code, string sprache)
    {
        var englisch = sprache == Englisch;
        return code?.Trim().ToUpperInvariant() switch
        {
            null or "" => null,
            "DE" => englisch ? "Germany" : "Deutschland",
            "AT" => englisch ? "Austria" : "Österreich",
            "CH" => englisch ? "Switzerland" : "Schweiz",
            "SE" => englisch ? "Sweden" : "Schweden",
            "NL" => englisch ? "Netherlands" : "Niederlande",
            "FR" => englisch ? "France" : "Frankreich",
            "IT" => englisch ? "Italy" : "Italien",
            "GB" => englisch ? "United Kingdom" : "Vereinigtes Königreich",
            "US" => englisch ? "United States" : "USA",
            var anderer => anderer,
        };
    }

    public static decimal SteuerProzent(AngebotSteuerfall fall) => fall == AngebotSteuerfall.Inland ? 19m : 0m;

    public static decimal Betrag(decimal menge, decimal einzelpreis) =>
        Math.Round(menge * einzelpreis, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Summen der Gruppen. Der Jahresbetrag rechnet eine befristete Position nur für die Monate,
    /// die sie im ersten Jahr gilt; bei Preisangabe je Jahr zählt sie anteilig nach Monaten.
    /// </summary>
    public static AngebotSummen Summen(
        IEnumerable<(decimal Menge, decimal Einzelpreis, bool Einmalig, int? BefristetMonate)> positionen,
        AngebotPreisangabe preisangabe, AngebotSteuerfall steuerfall, int laufzeitMonate = 12)
    {
        // Erweiterung: berechnet wird nur bis zur regulären Verlängerung des Abos (laufzeitMonate < 12)
        var basis = Math.Clamp(laufzeitMonate, 0, MaxLaufzeit);
        decimal einmalig = 0, laufend = 0, jahr = 0;
        foreach (var p in positionen)
        {
            var betrag = Betrag(p.Menge, p.Einzelpreis);
            if (p.Einmalig)
            {
                einmalig += betrag;
                continue;
            }
            laufend += betrag;
            var monate = Math.Clamp(p.BefristetMonate ?? basis, 0, basis);
            jahr += preisangabe == AngebotPreisangabe.JeMonat
                ? betrag * monate
                : Math.Round(betrag * monate / 12m, 2, MidpointRounding.AwayFromZero);
        }
        return new AngebotSummen(einmalig, laufend, jahr, SteuerProzent(steuerfall));
    }

    /// <summary>Text unter den Positionen, wenn keiner eingetragen ist (Wortlaut der bisherigen Angebote).</summary>
    public static string StandardText(string sprache, bool mitNachschaltseiten, AngebotSteuerfall steuerfall, bool mitLaufendem = true,
        string? bezug = null, int laufzeitMonate = StandardLaufzeit)
    {
        var englisch = sprache == Englisch;
        // Ein reines Einmalangebot hat kein Abo — der Satz zur Mindestlaufzeit wäre dort falsch
        var teile = new List<string>();
        // Erweiterung und Erneuerung beziehen sich auf ein laufendes Abo: dessen Laufzeit gilt, keine neue Mindestlaufzeit
        if (!string.IsNullOrWhiteSpace(bezug))
            teile.Add(bezug);
        else if (mitLaufendem)
            teile.Add(laufzeitMonate == 12
                ? (englisch
                    ? "The minimum contract term is 12 months and renews automatically for a further year at a time."
                    : "Die Mindestvertragslaufzeit beträgt 12 Monate und verlängert sich automatisch um jeweils ein weiteres Jahr.")
                : (englisch
                    ? $"The minimum contract term is {laufzeitMonate} months and renews automatically for a further {laufzeitMonate} months at a time."
                    : $"Die Mindestvertragslaufzeit beträgt {laufzeitMonate} Monate und verlängert sich automatisch um jeweils weitere {laufzeitMonate} Monate."));
        if (mitNachschaltseiten)
            teile.Add(englisch
                ? "Details of the scope of services and the system requirements can be found on the following pages."
                : "Detaillierte Informationen zum Leistungsumfang und zu den Systemanforderungen finden Sie auf den folgenden Seiten.");
        teile.Add(steuerfall == AngebotSteuerfall.Inland
            ? (englisch ? "All prices are subject to 19 % VAT." : "Alle Preise verstehen sich zzgl. 19 % MwSt.")
            : (englisch ? "All prices are net prices." : "Alle Preise sind Nettopreise."));
        return string.Join(" ", teile);
    }

    /// <summary>
    /// Der Satz, der eine Erweiterung oder Erneuerung an ihr Abo bindet — er steht im Standardtext
    /// und damit im PDF. Die Erweiterung weist den anteiligen Betrag bis zur regulären Verlängerung
    /// aus (nach Monaten). Für ein neues Angebot <c>null</c>.
    /// </summary>
    public static string? BezugText(string sprache, AngebotArt art, string aboNummer, DateOnly? verlaengerungAm,
        int restmonate, decimal anteilig, int intervallMonate = 12)
    {
        var englisch = sprache == Englisch;
        var kultur = System.Globalization.CultureInfo.GetCultureInfo(englisch ? "en-GB" : "de-DE");
        string Tag(DateOnly d) => englisch ? d.ToString("d MMMM yyyy", kultur) : d.ToString("dd.MM.yyyy", kultur);
        var betrag = englisch ? "EUR " + anteilig.ToString("N2", kultur) : anteilig.ToString("N2", kultur) + " €";
        switch (art)
        {
            case AngebotArt.Erweiterung when verlaengerungAm is { } termin:
                return englisch
                    ? $"This quotation extends your current subscription {aboNummer}. Until its regular renewal on {Tag(termin)} the additional recurring items are charged pro rata for {restmonate} {(restmonate == 1 ? "month" : "months")}: {betrag}. From the renewal onwards they are invoiced together with the subscription."
                    : $"Dieses Angebot erweitert Ihr laufendes Abonnement {aboNummer}. Bis zur regulären Verlängerung am {Tag(termin)} werden die zusätzlichen laufenden Positionen anteilig für {restmonate} {(restmonate == 1 ? "Monat" : "Monate")} berechnet: {betrag}. Ab der Verlängerung werden sie zusammen mit dem Abonnement berechnet.";
            case AngebotArt.Erweiterung:
                return englisch
                    ? $"This quotation extends your current subscription {aboNummer}."
                    : $"Dieses Angebot erweitert Ihr laufendes Abonnement {aboNummer}.";
            case AngebotArt.Erneuerung when verlaengerungAm is { } termin:
                var bis = termin.AddMonths(intervallMonate > 0 ? intervallMonate : 12).AddDays(-1);
                return englisch
                    ? $"This quotation renews your subscription {aboNummer} for the period from {Tag(termin)} to {Tag(bis)}."
                    : $"Dieses Angebot verlängert Ihr Abonnement {aboNummer} für den Zeitraum vom {Tag(termin)} bis {Tag(bis)}.";
            case AngebotArt.Erneuerung:
                return englisch
                    ? $"This quotation renews your subscription {aboNummer} for a further year."
                    : $"Dieses Angebot verlängert Ihr Abonnement {aboNummer} um ein weiteres Jahr.";
            default:
                return null;
        }
    }

    /// <summary>Rabatt einer Position als positiver Betrag; 0 ohne Rabatt. Ein fester Betrag gilt für die ganze Position.</summary>
    public static decimal RabattBetrag(decimal menge, decimal einzelpreis, AngebotRabatt art, decimal wert) => art switch
    {
        AngebotRabatt.Prozent => Math.Round(Betrag(menge, einzelpreis) * wert / 100m, 2, MidpointRounding.AwayFromZero),
        AngebotRabatt.Betrag => Math.Round(wert, 2, MidpointRounding.AwayFromZero),
        _ => 0m,
    };

    /// <summary>Die Zeile, als die ein Rabatt im PDF, im Abo und auf der Rechnung steht.</summary>
    public static string RabattText(string sprache, AngebotRabatt art, decimal wert, int? monate, string bezeichnung)
    {
        var englisch = sprache == Englisch;
        var kultur = System.Globalization.CultureInfo.GetCultureInfo(englisch ? "en-GB" : "de-DE");
        var satz = art == AngebotRabatt.Prozent ? $" {wert.ToString("0.##", kultur)} %" : "";
        var dauer = monate is { } m ? (englisch ? $" (for {m} {(m == 1 ? "month" : "months")})" : $" (für {m} {(m == 1 ? "Monat" : "Monate")})") : "";
        var text = englisch ? $"Discount{satz} on {bezeichnung}{dauer}" : $"Rabatt{satz} auf {bezeichnung}{dauer}";
        return text.Length <= MaxBezeichnung ? text : text[..MaxBezeichnung];
    }

    /// <summary>
    /// Positionen samt ihren Rabatten als Rechenzeilen für <see cref="Summen"/>: Der Rabatt ist eine eigene
    /// negative Zeile — einmalig wie seine Position, sonst für seine Monate (höchstens so lange wie die Position).
    /// </summary>
    public static IEnumerable<(decimal Menge, decimal Einzelpreis, bool Einmalig, int? BefristetMonate)> Rechenzeilen(
        IEnumerable<(decimal Menge, decimal Einzelpreis, bool Einmalig, int? BefristetMonate, AngebotRabatt Rabatt, decimal RabattWert, int? RabattMonate)> positionen)
    {
        foreach (var p in positionen)
        {
            yield return (p.Menge, p.Einzelpreis, p.Einmalig, p.BefristetMonate);
            var rabatt = RabattBetrag(p.Menge, p.Einzelpreis, p.Rabatt, p.RabattWert);
            if (rabatt != 0)
                yield return (1m, -rabatt, p.Einmalig, p.Einmalig ? null : RabattDauer(p.BefristetMonate, p.RabattMonate));
        }
    }

    /// <summary>Wie lange ein Rabatt wirkt: seine Monate, aber nie länger als die Position selbst; leer = dauerhaft.</summary>
    public static int? RabattDauer(int? befristetMonate, int? rabattMonate) => (befristetMonate, rabattMonate) switch
    {
        ({ } b, { } r) => Math.Min(b, r),
        ({ } b, null) => b,
        (null, var r) => r,
    };

    /// <summary>Was an einem Rabatt nicht passt; <c>null</c>, wenn alles in Ordnung ist.</summary>
    public static string? RabattPruefen(int nummer, AngebotRabatt art, decimal wert, int? monate, bool einmalig)
    {
        if (art == AngebotRabatt.Keiner)
            return null;
        if (wert < 0 || (art == AngebotRabatt.Prozent && wert > 100) || wert > MaxBetrag)
            return $"Position {nummer}: Der Rabatt liegt zwischen 0 und 100 % bzw. ist ein positiver Betrag.";
        if (monate is { } m && (einmalig || m is < 1 or > 120))
            return $"Position {nummer}: Befristen lässt sich nur der Rabatt einer laufenden Position, auf 1 bis 120 Monate.";
        return null;
    }

    /// <summary>Was zum Speichern fehlt oder nicht passt; <c>null</c>, wenn alles in Ordnung ist.</summary>
    public static string? Pruefen(
        string? sprache, DateOnly angebotsdatum, DateOnly gueltigBis, int zahlungszielTage, string? text,
        IReadOnlyCollection<(string? Bezeichnung, string? Beschreibung, decimal Menge, decimal Einzelpreis, bool Einmalig, int? BefristetMonate)> positionen)
    {
        if (sprache is not (Deutsch or Englisch))
            return "Das Angebot gibt es auf Deutsch oder Englisch.";
        if (gueltigBis < angebotsdatum)
            return "„Gültig bis“ liegt vor dem Angebotsdatum.";
        if (zahlungszielTage is < 0 or > 365)
            return "Das Zahlungsziel liegt zwischen 0 und 365 Tagen.";
        if (text is { Length: > MaxText })
            return $"Der Text unter den Positionen ist zu lang (höchstens {MaxText} Zeichen).";
        if (positionen.Count > MaxPositionen)
            return $"Ein Angebot hat höchstens {MaxPositionen} Positionen.";
        var nummer = 0;
        foreach (var p in positionen)
        {
            nummer++;
            if (string.IsNullOrWhiteSpace(p.Bezeichnung) || p.Bezeichnung.Trim().Length > MaxBezeichnung)
                return $"Position {nummer} braucht eine Bezeichnung (höchstens {MaxBezeichnung} Zeichen).";
            if (p.Beschreibung is { Length: > MaxBeschreibung })
                return $"Die Erläuterung von Position {nummer} ist zu lang (höchstens {MaxBeschreibung} Zeichen).";
            if (p.Menge <= 0 || p.Menge > 100_000m)
                return $"Position {nummer}: Die Menge muss größer als 0 sein.";
            if (Math.Abs(p.Einzelpreis) > MaxBetrag)
                return $"Position {nummer}: Der Preis ist zu groß.";
            if (p.BefristetMonate is { } monate && (p.Einmalig || monate is < 1 or > 120))
                return $"Position {nummer}: Befristen lässt sich nur eine laufende Position, auf 1 bis 120 Monate.";
        }
        return null;
    }
}
