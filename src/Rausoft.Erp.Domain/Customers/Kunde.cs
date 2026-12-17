namespace Rausoft.Erp.Domain.Customers;

/// <summary>
/// Kundenstammsatz. Leitplanke: Kunde ≠ Ansprechpartner ≠ Adresse ≠ Rechnungsempfänger.
/// Die beiden Partner-Verweise bilden die realen Modelle ab:
/// CSB (Vermittlung mit Tipp-Provision, Kunde bleibt Rechnungspartner) und
/// FineSolutions (Partner ist Rechnungsempfänger, Endkunde wird trotzdem als Kunde geführt).
/// </summary>
public class Kunde
{
    public int Id { get; set; }

    /// <summary>
    /// Kundennummer. Aus Odoo übernommen (KundenNr) oder von der Kundenzentrale aus dem
    /// Nummernkreis vergeben; ohne KundenNr vorläufig die Odoo-ID — siehe <see cref="Kundennummern"/>.
    /// </summary>
    public required string Kundennummer { get; set; }

    /// <summary>Gesetzt, wenn die Kundenzentrale die Nummer selbst vergeben hat.</summary>
    public DateTime? KundennummerVergebenAm { get; set; }

    /// <summary>
    /// Die hier vergebene Nummer steht noch nicht im echten Odoo. Der Import nimmt die
    /// Markierung weg, sobald Odoo dieselbe Nummer führt.
    /// </summary>
    public bool KundennummerOdooOffen { get; set; }

    /// <summary>Warum die Nummer noch nicht in Odoo steht (Klartext für die Akte).</summary>
    public string? KundennummerOdooHinweis { get; set; }

    public required string Firmenname { get; set; }

    public string? Kundengruppe { get; set; }

    public Betriebsart? Betriebsart { get; set; }

    public KundenStatus Status { get; set; } = KundenStatus.Aktiv;

    /// <summary>Tipp-Geber (CSB-Modell); Kunde bleibt selbst Rechnungspartner.</summary>
    public int? VermitteltDurchPartnerId { get; set; }
    public Partner? VermitteltDurchPartner { get; set; }

    /// <summary>Gesetzt = „Rechnung an Partner" (FineSolutions-Modell); leer = Rechnung an den Kunden selbst.</summary>
    public int? RechnungsempfaengerPartnerId { get; set; }
    public Partner? RechnungsempfaengerPartner { get; set; }

    /// <summary>Umsatzsteuer-Identifikationsnummer, z. B. "DE262976662" — für Rechnungen/ZUGFeRD.</summary>
    public string? UStIdNr { get; set; }

    /// <summary>
    /// Leitweg-ID einer Behörde (z. B. "991-12345-67") — damit lässt sich die Rechnung als XRechnung
    /// ausgeben. Von Hand gepflegt, kein Import überschreibt sie.
    /// </summary>
    public string? LeitwegId { get; set; }

    /// <summary>
    /// Manuell in der Kundenzentrale gepflegte Merkmale (z. B. "Insolvenz"),
    /// mit " · " getrennt. Bleiben stehen, bis sie bewusst geändert werden;
    /// kein Import überschreibt sie.
    /// </summary>
    public string? Merkmale { get; set; }

    /// <summary>
    /// Wird vom Import gesetzt, wenn sich der Kunde in Odoo geändert hat,
    /// während ein Merkmal vergeben ist — Signal, das Merkmal zu prüfen.
    /// Manuelles Speichern der Merkmale setzt es zurück.
    /// </summary>
    public bool MerkmalePruefen { get; set; }

    /// <summary>
    /// Gesetzt = der Kunde hat eine Individualentwicklung erhalten; der Text
    /// beschreibt, was entwickelt wurde (FEEDBACK Nr. 2). Manuell gepflegt,
    /// kein Import überschreibt das Feld.
    /// </summary>
    public string? Individualentwicklung { get; set; }

    /// <summary>
    /// Manuell archiviert (z. B. Einmalkauf, Insolvenz). Archivierte Kunden
    /// sind aus den Standard-Listen ausgeblendet. Neue Geschäftsaktivität
    /// (laufendes Abo aus Odoo, neuer Vertrag) holt den Kunden automatisch
    /// aus dem Archiv zurück.
    /// </summary>
    public DateTime? ArchiviertAm { get; set; }

    /// <summary>ID.prove-Server, auf dem der Kunde betrieben wird (Shared/Private Cloud).</summary>
    public int? ServerId { get; set; }
    public Domain.Servers.Server? Server { get; set; }

    /// <summary>Mandanten-Kennung des Kunden auf dem Server (intern — verlässt das Haus nie).</summary>
    public string? MandantenKennung { get; set; }

    /// <summary>Referenz auf den Odoo-Datensatz für den Import und die Übergangszeit.</summary>
    public int? OdooId { get; set; }

    public string? Notiz { get; set; }

    public List<Ansprechpartner> Ansprechpartner { get; set; } = [];
    public List<Adresse> Adressen { get; set; } = [];

    public byte[] RowVersion { get; set; } = [];
}

public enum Betriebsart
{
    SharedCloud = 0,
    PrivateCloud = 1,
    OnPrem = 2,
}

public enum KundenStatus
{
    Aktiv = 0,
    Inaktiv = 1,
    /// <summary>
    /// In der Kundenzentrale angelegt, noch kein Kunde (MP 17.12.2026): trägt eine Interessenten-Nummer
    /// („I-0001“), steht nicht in Odoo. Wird er Kunde, übernimmt der Odoo-Import den Eintrag über
    /// die verbundene Odoo-ID und setzt Status und Kundennummer.
    /// </summary>
    Interessent = 2,
}
