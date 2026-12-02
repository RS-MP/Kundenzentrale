using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>
/// Abonnement eines Kunden (aus Odoo sale.order mit is_subscription importiert).
/// Phase-1-Vorgriff auf Phase 4: bewusst ohne Preise — hier geht es um
/// Laufzeiten und die gebuchten Lizenzen („Betrieb &amp; Lizenzen" der Akte).
/// Die Fakturierungsseite (Preise, Rechnungen) kommt in Phase 4 dazu.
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

    public List<AboPosition> Positionen { get; set; } = [];
}

/// <summary>Gebuchte Position (Lizenz/Modul/Leistung) eines Abos.</summary>
public class AboPosition
{
    public int Id { get; set; }

    public int AboId { get; set; }
    public Abo? Abo { get; set; }

    public required string Produkt { get; set; }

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
