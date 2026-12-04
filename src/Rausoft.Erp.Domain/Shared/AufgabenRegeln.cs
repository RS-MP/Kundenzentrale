namespace Rausoft.Erp.Domain.Shared;

/// <summary>Was die Regeln über eine Aufgabe wissen müssen.</summary>
/// <param name="ZustaendigPersonBereichId">Bereich der zuständigen Person (für die Vertretung im selben Bereich).</param>
public readonly record struct AufgabenLage(
    int? VorgangId, int? OdooId, int? ErstelltVonId, int? ZustaendigId, int? ZustaendigBereichId, int? ZustaendigPersonBereichId);

/// <summary>Wer gerade handelt.</summary>
public readonly record struct AufgabenBetrachter(int? Id, int? BereichId, bool IstAdmin);

/// <summary>
/// Wer an einer Aufgabe was darf (Entscheidung MP 04.12.2026, löst die Regel vom 30.10.2026 ab):
/// Der <b>Auftrag</b> (Titel, Beschreibung, Art, Vorgang) gehört dem, der die Aufgabe angelegt hat —
/// nur er (oder ein Admin) ändert oder löscht ihn. Die <b>Bearbeitung</b> gehört dem Zuständigen:
/// erledigen, Termin verschieben, weitergeben, zurückgeben. Kollegen aus demselben Bereich müssen
/// eine Aufgabe erst sichtbar übernehmen. Alle anderen dürfen nur eine Notiz dazuschreiben.
/// Jede dieser Handlungen steht im Verlauf der Aufgabe (<see cref="AufgabenEreignis"/>).
/// <para>
/// Das gilt für in der Kundenzentrale angelegte Aufgaben ohne Vorgang. Vorgangsschritte pflegt der
/// Vorgang. Aus Odoo übernommene Aufgaben gleicht der Odoo-Import ab: Sie sind nicht änderbar,
/// erledigen und übernehmen darf sie wie bisher jeder.
/// </para>
/// </summary>
public static class AufgabenRegeln
{
    /// <summary>In der Kundenzentrale angelegt und kein Vorgangsschritt.</summary>
    public static bool IstEigene(AufgabenLage a) => a.VorgangId is null && a.OdooId is null;

    /// <summary>Die Aufgabe liegt bei mir — oder unbesetzt im Pool meines Bereichs.</summary>
    public static bool IstZustaendig(AufgabenLage a, AufgabenBetrachter b) =>
        b.Id is not null
        && (a.ZustaendigId == b.Id
            || (a.ZustaendigId is null && a.ZustaendigBereichId is not null && a.ZustaendigBereichId == b.BereichId));

    /// <summary>
    /// Auftraggeber: wer angelegt hat, oder ein Admin. Automatisch entstandene Aufgaben (ohne
    /// Ersteller, z. B. Nachfassen zu einem Angebot) gehören dem Zuständigen.
    /// </summary>
    public static bool IstAuftraggeber(AufgabenLage a, AufgabenBetrachter b) =>
        IstEigene(a)
        && (b.IstAdmin
            || (b.Id is not null && a.ErstelltVonId == b.Id)
            || (a.ErstelltVonId is null && IstZustaendig(a, b)));

    /// <summary>Titel, Beschreibung, Art und Vorgang ändern.</summary>
    public static bool DarfAuftragAendern(AufgabenLage a, AufgabenBetrachter b) => IstAuftraggeber(a, b);

    /// <summary>Termin verschieben und weitergeben.</summary>
    public static bool DarfSteuern(AufgabenLage a, AufgabenBetrachter b) =>
        IstEigene(a) && (IstAuftraggeber(a, b) || IstZustaendig(a, b));

    /// <summary>Erledigen und wieder öffnen (Vorgangsschritte laufen über den Vorgang).</summary>
    public static bool DarfErledigen(AufgabenLage a, AufgabenBetrachter b) =>
        a.VorgangId is null && (a.OdooId is not null || IstAuftraggeber(a, b) || IstZustaendig(a, b));

    /// <summary>
    /// An sich nehmen: aus dem Pool des eigenen Bereichs, als Vertretung für einen Kollegen im
    /// eigenen Bereich, die selbst vergebene Aufgabe zurück, oder als Admin.
    /// </summary>
    public static bool DarfUebernehmen(AufgabenLage a, AufgabenBetrachter b) =>
        a.VorgangId is null && b.Id is not null && a.ZustaendigId != b.Id
        && (a.OdooId is not null
            || b.IstAdmin
            || a.ErstelltVonId == b.Id
            || (b.BereichId is not null
                && (a.ZustaendigBereichId == b.BereichId || a.ZustaendigPersonBereichId == b.BereichId)));

    public static bool DarfLoeschen(AufgabenLage a, AufgabenBetrachter b) => IstAuftraggeber(a, b);

    /// <summary>Statt zu löschen: mit Begründung an den zurück, der die Aufgabe angelegt hat.</summary>
    public static bool DarfZurueckgeben(AufgabenLage a, AufgabenBetrachter b) =>
        IstEigene(a) && IstZustaendig(a, b)
        && a.ErstelltVonId is not null && a.ErstelltVonId != b.Id && a.ZustaendigId != a.ErstelltVonId;

    /// <summary>Notiz oder Rückfrage an der Aufgabe — jeder aktive Mitarbeiter.</summary>
    public static bool DarfNotiz(AufgabenLage a, AufgabenBetrachter b) => IstEigene(a) && b.Id is not null;
}
