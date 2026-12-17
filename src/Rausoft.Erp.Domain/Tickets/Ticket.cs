using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Tickets;

public enum TicketStatus
{
    /// <summary>Eingegangen, noch von niemandem angefasst.</summary>
    Neu = 0,
    InArbeit = 1,
    /// <summary>Wir haben geantwortet und warten auf den Kunden.</summary>
    WartetAufKunde = 2,
    Erledigt = 3,
}

public enum TicketNachrichtArt
{
    /// <summary>Mail aus dem Support-Postfach.</summary>
    Eingehend = 0,
    /// <summary>Antwort aus der Kundenzentrale über das Support-Postfach.</summary>
    Ausgehend = 1,
    /// <summary>Interne Notiz — geht nie an den Kunden.</summary>
    Notiz = 2,
    /// <summary>Vermerk der Kundenzentrale: zugewiesen, Status geändert, Kunde zugeordnet.</summary>
    Ereignis = 3,
}

/// <summary>
/// Support-Ticket (ANFORDERUNGEN.md, „Ticketsystem“): entsteht aus einer Mail an das
/// Support-Postfach; alle weiteren Mails desselben Gesprächsfadens, die Antworten aus der
/// Kundenzentrale und interne Notizen hängen als <see cref="TicketNachricht"/> daran.
/// Ohne Zuständigen liegt das Ticket im Pool: Jeder mit der Rolle Support sieht es und kann
/// es sich nehmen oder jemandem zuweisen.
/// </summary>
public class Ticket
{
    public int Id { get; set; }

    /// <summary>Betreff der ersten Mail, ohne „AW:“ und ohne Ticketnummer.</summary>
    public required string Betreff { get; set; }

    public TicketStatus Status { get; set; } = TicketStatus.Neu;

    /// <summary>Kunde, wenn die Absenderadresse eindeutig zu einem gehört oder ein Mitarbeiter ihn gewählt hat.</summary>
    public int? KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    public int? AnsprechpartnerId { get; set; }

    /// <summary>Wer das Ticket eröffnet hat — an diese Adresse gehen die Antworten.</summary>
    public required string AbsenderAdresse { get; set; }
    public string? AbsenderName { get; set; }

    /// <summary>
    /// Wer außer dem Absender die Antworten bekommt (Cc), mit „; “ getrennt: die übrigen Beteiligten der
    /// ersten Mail, später Hinzugekommene — und was ein Mitarbeiter im Ticket einträgt.
    /// </summary>
    public string? CcAdressen { get; set; }

    /// <summary>Leer = im Pool.</summary>
    public int? ZustaendigId { get; set; }
    public Mitarbeiter? Zustaendig { get; set; }

    public DateTime ErstelltAm { get; set; }

    /// <summary>Letzte Mail hinein oder hinaus (Notizen und Vermerke zählen nicht) — danach ist die Liste sortiert.</summary>
    public DateTime LetzteNachrichtAm { get; set; }

    public DateTime? ErledigtAm { get; set; }
    public int? ErledigtVonId { get; set; }

    /// <summary>
    /// Seit wann eine Mail des Kunden da ist, die der Zuständige (im Pool: irgendwer aus dem
    /// Support) noch nicht geöffnet hat — Kennzeichen „Neu“ in Liste und Menü.
    /// </summary>
    public DateTime? NeuesSeit { get; set; }

    public List<TicketNachricht> Nachrichten { get; set; } = [];
}

public class TicketNachricht
{
    public int Id { get; set; }

    public int TicketId { get; set; }
    public Ticket? Ticket { get; set; }

    public TicketNachrichtArt Art { get; set; }

    public DateTime Zeitpunkt { get; set; }

    /// <summary>Wer geantwortet, notiert oder etwas geändert hat; leer bei eingehenden Mails und beim Abruf.</summary>
    public int? MitarbeiterId { get; set; }
    public Mitarbeiter? Mitarbeiter { get; set; }

    public string? Von { get; set; }
    public string? VonName { get; set; }

    /// <summary>Empfänger, mit „; “ getrennt.</summary>
    public string? An { get; set; }
    public string? Cc { get; set; }

    public string? Betreff { get; set; }

    /// <summary>Formatierter Text, gesäubert (<see cref="OdooMailvorlage.Saeubern"/>); angezeigt nur im abgeschotteten Rahmen.</summary>
    public string? InhaltHtml { get; set; }

    /// <summary>Reiner Text: bei Mails ohne HTML der Inhalt, bei Notizen und Vermerken der Text.</summary>
    public string? InhaltText { get; set; }

    /// <summary>
    /// Message-ID der Mail ohne spitze Klammern (<see cref="TicketRegeln.Kennung"/>). Über sie
    /// finden Antworten ihr Ticket, und keine Mail wird zweimal eingelesen.
    /// </summary>
    public string? MessageId { get; set; }

    /// <summary>Abwesenheitsnotiz oder Unzustellbarkeitsmeldung — hängt am Ticket, ändert aber dessen Status nicht.</summary>
    public bool Automatisch { get; set; }

    /// <summary>Was beim Einlesen oder Senden nicht ging, z. B. ausgelassene Anhänge.</summary>
    public string? Hinweis { get; set; }

    /// <summary>
    /// Wann die Mail beim Aufräumen aus dem Postfach gelöscht wurde (oder dort nicht mehr zu finden war) —
    /// danach liegt sie nur noch hier. Leer = sie liegt noch im Postfach.
    /// </summary>
    public DateTime? PostfachGeloeschtAm { get; set; }

    public List<TicketAnhang> Anhaenge { get; set; } = [];
}

/// <summary>
/// Anhang einer Ticket-Mail. Liegt in der Datenbank: Ein Ticket hat oft (noch) keinen Kunden
/// und damit keinen Platz in der Dokumentablage, und so braucht auch das Testsystem kein
/// eigenes Verzeichnis. Das Original bleibt zusätzlich im Postfach.
/// </summary>
public class TicketAnhang
{
    public int Id { get; set; }

    public int TicketNachrichtId { get; set; }
    public TicketNachricht? Nachricht { get; set; }

    /// <summary>Bereits bereinigt (<see cref="Dateinamen.Sicher"/>).</summary>
    public required string Dateiname { get; set; }

    public long Groesse { get; set; }

    /// <summary>Content-ID eines in den Text eingebetteten Bildes (ohne spitze Klammern) — z. B. ein eingefügtes Bildschirmfoto.</summary>
    public string? ContentId { get; set; }

    public byte[] Inhalt { get; set; } = [];
}
