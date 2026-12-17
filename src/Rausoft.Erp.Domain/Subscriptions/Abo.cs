using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>
/// Abonnement eines Kunden (aus Odoo sale.order mit is_subscription importiert).
/// Importierte Abos tragen keine Preise — bei ihnen geht es um Laufzeiten und die gebuchten
/// Lizenzen („Betrieb &amp; Lizenzen" der Akte).
/// <para>
/// Seit 15.12.2026 auch das eigene Abo (ANFORDERUNGEN.md, „Abo — gebaut“): mit Preisen,
/// Verlängerungsart und Bestellnummern, vor dem Stichtag als <see cref="Probe"/>-Abo aus einem
/// Probe-Angebot. Regeln: <see cref="AboRegeln"/>. Der Rechnungslauf kommt als nächster Schritt.
/// </para>
/// </summary>
public class Abo
{
    public int Id { get; set; }

    public int KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    /// <summary>Odoo-Auftragsnummer, z. B. "S01193".</summary>
    public required string Nummer { get; set; }

    public AboStatus Status { get; set; }

    /// <summary>Abrechnungs-/Verlängerungsintervall in Monaten (12 = jährlich).</summary>
    public int IntervallMonate { get; set; }

    public DateOnly? Beginn { get; set; }

    /// <summary>Vertraglicher Laufzeitbeginn (Odoo-Studio-Feld), falls gepflegt.</summary>
    public DateOnly? LaufzeitBeginn { get; set; }

    /// <summary>Nächste Verlängerung/Abrechnung.</summary>
    public DateOnly? NaechsteVerlaengerung { get; set; }

    public DateOnly? Ende { get; set; }

    /// <summary>sale.order-Id in Odoo (Import-Referenz).</summary>
    public int? OdooId { get; set; }

    // --- Historie (02.12.2026): Odoo führt jede Erneuerung und jedes Upsell als eigenen Auftrag,
    // der auf seinen Vorgänger zeigt. Daraus entsteht die Kette eines Abos (AboHistorie). ---

    /// <summary>Auftragsstatus in Odoo (sale.order.state): draft, sent, sale, cancel. Null = noch nicht nachgelesen.</summary>
    public string? OdooStatus { get; set; }

    /// <summary>Abo-Zustand in Odoo (subscription_state), z. B. „2_renewal“ = Erneuerungsangebot, „7_upsell“.</summary>
    public string? OdooAboStatus { get; set; }

    /// <summary>Odoo-Id des Auftrags, aus dem dieser als Erneuerung oder Upsell entstand (subscription_id).</summary>
    public int? VorgaengerOdooId { get; set; }

    /// <summary>Odoo-Id des ersten Auftrags der Kette (origin_order_id).</summary>
    public int? UrsprungOdooId { get; set; }

    /// <summary>Auftragsdatum in Odoo (date_order) — bei einem Angebot der Tag, an dem es angelegt wurde.</summary>
    public DateOnly? Auftragsdatum { get; set; }

    // --- Eigenes Abo (15.12.2026, ANFORDERUNGEN.md „Abo: Erneuerung, Upsell und Bestellnummer“) ---

    /// <summary>
    /// Hier entstanden, vor dem Stichtag der Umstellung: ein Abo zum Durchspielen. Es trägt die Kennung
    /// seines Probe-Angebots statt einer S-Nummer und erscheint nirgends in der Kundenakte — ein
    /// Abfragefilter im ErpDbContext blendet Probe-Abos überall aus, außer auf den Abo-Seiten.
    /// </summary>
    public bool Probe { get; set; }

    public AboVerlaengerung Verlaengerung { get; set; }

    /// <summary>Referenz des Kunden aus dem Angebot (Vorgangs- oder Anfragenummer).</summary>
    public string? Kundenreferenz { get; set; }

    /// <summary>Bestellnummer des Kunden für den laufenden Zeitraum — oder dauerhaft, siehe <see cref="BestellnummerDauerhaft"/>.</summary>
    public string? Bestellnummer { get; set; }

    /// <summary>Die Bestellnummer gilt auch für die Folgejahre und steht auf jeder Rechnung.</summary>
    public bool BestellnummerDauerhaft { get; set; }

    /// <summary>Bestellnummer für den Zeitraum ab <see cref="NaechsteVerlaengerung"/> — liegt sie vor, kann die nächste Rechnung gestellt werden.</summary>
    public string? FolgeBestellnummer { get; set; }

    /// <summary>„Bestellung ist auf dem Weg“: bis zu diesem Tag keine Aufgabe und keine Nachricht (30 Tage).</summary>
    public DateOnly? BestellungPausiertBis { get; set; }

    /// <summary>Verlängerungstermin, für den die Aufgabe „Erneuerungsangebot erstellen“ schon angelegt ist.</summary>
    public DateOnly? ErneuerungGemeldetFuer { get; set; }

    public int? ErneuerungsAufgabeId { get; set; }
    public Rausoft.Erp.Domain.Shared.Aufgabe? ErneuerungsAufgabe { get; set; }

    /// <summary>Verlängerungstermin, zu dem „abgelaufen ohne Bestellung“ schon gemeldet ist.</summary>
    public DateOnly? AblaufGemeldetFuer { get; set; }

    /// <summary>Wie die Preise der Positionen angegeben sind; berechnet wird jährlich im Voraus.</summary>
    public Rausoft.Erp.Domain.Vertrieb.AngebotPreisangabe Preisangabe { get; set; }

    public Rausoft.Erp.Domain.Vertrieb.AngebotSteuerfall Steuerfall { get; set; }

    public int ZahlungszielTage { get; set; }

    public int? VerkaeuferId { get; set; }
    public Rausoft.Erp.Domain.Shared.Mitarbeiter? Verkaeufer { get; set; }

    public DateTime? ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }

    // --- Kündigung und Ende (MP 15.12.2026): Der Kunde muss in der Shared Cloud deaktiviert werden ---

    /// <summary>Tag, an dem die Kündigung (oder das Beenden nach Ablauf) eingetragen wurde; das Abo endet an <see cref="Ende"/>.</summary>
    public DateOnly? GekuendigtAm { get; set; }

    public string? KuendigungGrund { get; set; }

    /// <summary>Vorgang, der zum Ende angestoßen wurde (Deaktivierung in der Shared Cloud).</summary>
    public int? EndeVorgangId { get; set; }
    public Rausoft.Erp.Domain.Vorgaenge.Vorgang? EndeVorgang { get; set; }

    /// <summary>Letzter Tag, bis zu dem das Abo berechnet ist (Rechnungslauf); leer = noch keine Rechnung.</summary>
    public DateOnly? AbgerechnetBis { get; set; }

    public List<AboProtokoll> Protokoll { get; set; } = [];

    public List<AboPosition> Positionen { get; set; } = [];
}

/// <summary>Gebuchte Position (Lizenz/Modul/Leistung) eines Abos.</summary>
public class AboPosition
{
    public int Id { get; set; }

    public int AboId { get; set; }
    public Abo? Abo { get; set; }

    public required string Produkt { get; set; }

    public int Reihenfolge { get; set; }

    /// <summary>Schlüssel der Katalog-Position; leer = von Hand oder aus Odoo.</summary>
    public string? KatalogSchluessel { get; set; }

    public string? Beschreibung { get; set; }

    /// <summary>Netto je Monat oder je Jahr laut <see cref="Abo.Preisangabe"/>; leer = unbekannt (aus Odoo ohne Preis importiert).</summary>
    public decimal? Einzelpreis { get; set; }

    /// <summary>Erster Tag, an dem die Position gilt (Erweiterung im laufenden Jahr); leer = seit Beginn.</summary>
    public DateOnly? GueltigAb { get; set; }

    /// <summary>Letzter Tag, an dem die Position gilt (befristet oder durch eine Erneuerung ersetzt); leer = unbefristet.</summary>
    public DateOnly? GueltigBis { get; set; }

    /// <summary>Letzter Tag, bis zu dem diese Position berechnet ist — daran erkennt der Rechnungslauf Nachberechnung und Gutschrift.</summary>
    public DateOnly? AbgerechnetBis { get; set; }

    public decimal Menge { get; set; }
}

public enum AboStatus
{
    Entwurf = 0,
    Laufend = 1,
    /// <summary>Durch ein neueres Abo abgelöst (Odoo "renewed").</summary>
    Abgeloest = 2,
    Beendet = 3,
}

/// <summary>Wie das Abo ins nächste Jahr kommt (MP 15.12.2026).</summary>
public enum AboVerlaengerung
{
    /// <summary>Die Regel: jedes Jahr automatisch eine Rechnung, ohne Angebot und ohne Bestellung.</summary>
    Automatisch = 0,
    /// <summary>Abo mit Ablaufdatum: Der Kunde braucht jedes Jahr ein Angebot und bestellt neu.</summary>
    NurMitBestellung = 1,
}

/// <summary>Was am Abo geschehen ist: angelegt, erweitert, Bestellung eingetragen, pausiert.</summary>
public class AboProtokoll
{
    public int Id { get; set; }

    public int AboId { get; set; }
    public Abo? Abo { get; set; }

    public DateTime Zeitpunkt { get; set; }

    public int? MitarbeiterId { get; set; }
    public Rausoft.Erp.Domain.Shared.Mitarbeiter? Mitarbeiter { get; set; }

    public required string Text { get; set; }
}
