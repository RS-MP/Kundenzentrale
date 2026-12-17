namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Outlook-Anbindung, Durchstich (ANFORDERUNGEN.md, E-Mail): Entwurf im eigenen
// Postfach über Microsoft Graph und Add-in „In Kundenakte".
// ---------------------------------------------------------------------------

/// <param name="TenantId">Verzeichnis-ID (Mandant) der App-Registrierung in Entra ID.</param>
/// <param name="ClientId">Anwendungs-ID der App-Registrierung — keine Geheimnisse, die Anmeldung läuft im Browser des Mitarbeiters.</param>
/// <param name="AnmeldeHinweis">E-Mail-Adresse des Mitarbeiters, damit Microsoft das richtige Konto vorschlägt.</param>
/// <param name="EmpfaengerErzwungen">Testsystem: Entwürfe gehen nur an diese Adresse.</param>
public record OutlookKonfiguration(
    bool Eingerichtet, string? TenantId, string? ClientId, string? AnmeldeHinweis, string Angemeldet,
    bool Testsystem, string? EmpfaengerErzwungen);

/// <param name="KundeId">Der Mitarbeiter hat den Kunden selbst gewählt — dann gilt dieser statt der Suche über Adresse und Domäne.</param>
public record OutlookMail(string? Absender, List<string>? Empfaenger, string? Betreff, string? MessageId, int? KundeId = null);

/// <summary>Treffer der Kundensuche im Add-in — nur was zum Erkennen des Kunden nötig ist.</summary>
public record OutlookKundenTreffer(int Id, string Firmenname, string Kundennummer, string? Ort);

/// <param name="Mehr">Es gibt mehr Treffer als gezeigt — genauer suchen.</param>
public record OutlookKundenSuche(List<OutlookKundenTreffer> Treffer, bool Mehr);

/// <param name="Art">"adresse" · "domaene" · "mehrdeutig" · "keine" · "intern" · "gewaehlt"</param>
/// <param name="Dokumentarten">Dokumentarten für einen Vertrag von vor der Kundenzentrale (neues Dokument).</param>
public record OutlookZuordnung(string Angemeldet, string Art, List<OutlookKunde> Kunden, string Hinweis,
    List<string>? Dokumentarten = null);

/// <param name="Hinweise">Achtung-Hinweise am Kunden — stehen auch im Outlook-Aufgabenbereich.</param>
/// <param name="Vertraege">Verträge, deren unterschriebene Fassung noch fehlt — an ihnen lässt sich ein PDF-Anhang der Mail ablegen.</param>
/// <param name="Akten">Alle Vertragsakten des Kunden — für Verträge von vor der Kundenzentrale, die als neues Dokument hineingehören.</param>
public record OutlookKunde(int Id, string Firmenname, string Kundennummer, string? Ansprechpartner, List<string>? Hinweise = null,
    List<OutlookVertrag>? Vertraege = null, List<OutlookAkte>? Akten = null, bool SchonUebernommen = false);

/// <param name="Wartet">Ein Vorgangsschritt wartet auf die Unterschrift dieses Vertrags (Sperre am Kunden).</param>
public record OutlookVertrag(int BestandteilId, int VertragId, string Vertragsnummer, string Titel, bool Wartet);

/// <param name="Bezeichnung">Frei vergebener Name der Akte — für alle sichtbar.</param>
/// <param name="Status">Entwurf · Aktiv · Gekündigt · Beendet</param>
/// <param name="Wartet">Ein Vorgangsschritt wartet auf die Unterschrift dieses Vertrags (Sperre am Kunden).</param>
public record OutlookAkte(int VertragId, string Vertragsnummer, string? Bezeichnung, string Status, bool Wartet);

/// <summary>
/// PDF-Anhang der geöffneten Mail als unterschriebenen Vertrag ablegen. Genau eines von
/// <paramref name="BestandteilId"/> (der Entwurf kam aus der Kundenzentrale),
/// <paramref name="VertragId"/> (neues Dokument in einer vorhandenen Akte) oder
/// <paramref name="NeueAkte"/> — die beiden letzten für Verträge von vor der Kundenzentrale,
/// mit <paramref name="Typ"/> (Dokumentart) und <paramref name="Titel"/>.
/// </summary>
/// <param name="InhaltBase64">Der Anhang, wie Outlook ihn dem Add-in gibt.</param>
public record OutlookVertragAblegen(
    int KundeId, int? BestandteilId, DateOnly UnterzeichnetAm, string? Dateiname, string? InhaltBase64,
    string? Absender, string? Betreff, DateTimeOffset? Empfangen,
    int? VertragId = null, bool NeueAkte = false, string? Typ = null, string? Titel = null);

/// <param name="SchritteErledigt">Vorgangsschritte, die sich mit der Unterschrift erledigt haben.</param>
/// <param name="NochGesperrt">Was am Kunden danach noch gesperrt ist (andere Verträge) — leer, wenn nichts mehr.</param>
/// <param name="Titel">Titel des Dokuments, an dem abgelegt wurde.</param>
/// <param name="AkteNeu">Die Vertragsakte ist dabei neu entstanden — Laufzeit und Kündigungsfrist fehlen noch.</param>
public record OutlookVertragAbgelegt(
    int VertragId, string Vertragsnummer, int Version, string Dateiname, int SchritteErledigt, List<string> NochGesperrt,
    string Titel = "", bool AkteNeu = false);

/// <param name="InhaltBase64">Der Anhang, wie Outlook ihn dem Add-in gibt.</param>
public record OutlookAnhang(string? Dateiname, string? InhaltBase64);

/// <summary>
/// Die geöffnete Mail in den Verlauf des Kunden übernehmen: Text und Anhänge. Alles kommt vom
/// Add-in aus der geöffneten Mail — die Kundenzentrale greift nicht aufs Postfach zu.
/// </summary>
/// <param name="Text">Mailtext als reiner Text (kein HTML).</param>
/// <param name="Ausgelassen">Namen der Anhänge, die das Add-in nicht mitschickt (zu groß, nicht lesbar) — stehen als Hinweis im Eintrag.</param>
public record OutlookMailUebernehmen(
    int KundeId, string? Absender, string? AbsenderName, List<string>? An, List<string>? Cc,
    string? Betreff, string? MessageId, DateTimeOffset? Empfangen, string? Text,
    List<OutlookAnhang>? Anhaenge = null, List<string>? Ausgelassen = null,
    /// <summary>Mailtext als HTML — daraus entsteht der Text mit Absätzen; Outlooks reiner Text verliert die Zeilenumbrüche.</summary>
    string? Html = null,
    /// <summary>Die Mail steht schon in der Akte: nur ihren Text neu einlesen (Anhänge bleiben, wie sie sind).</summary>
    bool NeuEinlesen = false);

/// <param name="Richtung">"Eingehend" oder "Ausgehend" — wie die Mail im Verlauf steht.</param>
public record OutlookMailUebernommen(int AktivitaetId, int Anhaenge, string Richtung);
