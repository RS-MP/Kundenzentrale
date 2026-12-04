namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// rausoft-Benutzer. Authentifizierung läuft über die lokale AD
/// (Windows-Authentifizierung) oder Entra ID — hier liegen keine Passwörter
/// oder Tokens, nur die Zuordnung Konto → interner Datensatz.
/// </summary>
public class Mitarbeiter
{
    public int Id { get; set; }

    /// <summary>Objekt-ID des M365-Kontos in Entra ID (falls Entra genutzt wird).</summary>
    public Guid? EntraObjectId { get; set; }

    /// <summary>Windows-Konto in der lokalen AD, z. B. "RS\mp" (falls Windows-Auth genutzt wird).</summary>
    public string? WindowsKonto { get; set; }

    /// <summary>Filter „gehört dieses Konto zu diesem Mitarbeiter?" — eine Stelle für alle Abfragen.</summary>
    public static System.Linq.Expressions.Expression<Func<Mitarbeiter, bool>> KontoFilter(
        Guid? entraObjectId, string? windowsKonto) =>
        m => (entraObjectId != null && m.EntraObjectId == entraObjectId)
             || (windowsKonto != null && m.WindowsKonto == windowsKonto);

    public required string Anzeigename { get; set; }

    public required string Email { get; set; }

    public int? BereichId { get; set; }
    public Bereich? Bereich { get; set; }

    public MitarbeiterRolle Rollen { get; set; }

    /// <summary>
    /// Wiki-Themen, die dieser Redakteur pflegen darf (Schlüssel aus WikiThema,
    /// kommagetrennt). Leer = keine. Wirkt nur mit der Rolle WikiRedaktion.
    /// </summary>
    public string? WikiThemen { get; set; }

    /// <summary>Deaktivieren statt Löschen — Timeline und Audit-Log referenzieren Mitarbeiter dauerhaft.</summary>
    public bool Aktiv { get; set; } = true;

    /// <summary>
    /// E-Mail-Signatur (HTML, gesäubert) für Mails, die die Kundenzentrale vorbereitet. Über
    /// Graph angelegte Mails bekommen von Outlook keine Signatur — jeder Mitarbeiter hinterlegt
    /// seine hier einmal (aus Odoo geholt oder aus Outlook eingefügt).
    /// </summary>
    public string? MailSignaturHtml { get; set; }

    /// <summary>
    /// Eigene Ansicht der Kundenakte: Reihenfolge und zugeklappte Blöcke
    /// (Regeln: AkteAnsicht in den Dtos). Leer = Standard.
    /// </summary>
    public string? AkteAnsicht { get; set; }
}

[Flags]
public enum MitarbeiterRolle
{
    Keine = 0,
    Admin = 1,
    Vertrieb = 2,
    Support = 4,
    Buchhaltung = 8,
    /// <summary>Verwaltet und gibt Vertragsvorlagen frei.</summary>
    Compliance = 16,
    /// <summary>
    /// Darf vertrauliche Vertragsbestandteile (z. B. Sondervereinbarungen, Partnerverträge)
    /// vollständig lesen und pflegen. Bewusst NICHT in Admin enthalten — technische
    /// Administration heißt nicht Einsicht in vertrauliche Verträge.
    /// </summary>
    VertraulicheVertraege = 32,
    /// <summary>
    /// Pflegt das Wiki — aber nur die Themen, die in <see cref="Mitarbeiter.WikiThemen"/>
    /// freigegeben sind (z. B. nur Sanktionslisten). Admin und Compliance dürfen alles.
    /// </summary>
    WikiRedaktion = 64,
    /// <summary>
    /// Darf den Margenrechner öffnen und dessen Daten (Verkaufspreise, Einkaufsstaffel)
    /// pflegen. Bewusst NICHT in Admin, Vertrieb oder Compliance enthalten — nur
    /// einzeln vergebene Personen sehen Einkaufspreise und Margen.
    /// </summary>
    Margenrechner = 128,
}
