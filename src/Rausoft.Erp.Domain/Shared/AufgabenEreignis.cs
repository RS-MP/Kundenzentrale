namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// Verlauf an der Aufgabe (Entscheidung MP 04.12.2026): Jede Änderung an Auftrag, Termin und
/// Zuständigkeit, jedes Erledigen, Zurückgeben und jede Notiz steht sichtbar an der Aufgabe —
/// niemand ändert eine Aufgabe, ohne dass die anderen es sehen.
/// </summary>
public class AufgabenEreignis
{
    public int Id { get; set; }

    public int AufgabeId { get; set; }
    public Aufgabe? Aufgabe { get; set; }

    public DateTime Zeitpunkt { get; set; }

    public int? MitarbeiterId { get; set; }
    public Mitarbeiter? Mitarbeiter { get; set; }

    public AufgabenEreignisArt Art { get; set; }

    /// <summary>Was sich geändert hat (alt → neu) bzw. der Text der Notiz oder Begründung.</summary>
    public required string Text { get; set; }
}

public enum AufgabenEreignisArt
{
    Notiz = 0,
    AuftragGeaendert = 1,
    TerminVerschoben = 2,
    Weitergegeben = 3,
    Uebernommen = 4,
    Zurueckgegeben = 5,
    Erledigt = 6,
    WiederGeoeffnet = 7,
}
