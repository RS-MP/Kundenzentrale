namespace Rausoft.Erp.Dtos;

/// <summary>Für Menüpunkt und Abzeichen: Darf der Angemeldete Tickets bearbeiten, und wie viele warten mit Neuem auf ihn (eigene und Pool)?</summary>
public record TicketZugang(bool Darf, int Neues);

public record TicketZeile(
    int Id, string Nummer, string Betreff, string Status, string StatusText,
    string Absender, string? AbsenderName, int? KundeId, string? Kunde,
    int? ZustaendigId, string? Zustaendig, DateTime ErstelltAm, DateTime LetzteNachrichtAm, bool Neues, string? Fundstelle = null);

/// <param name="Sicht">„meine“, „pool“, „offen“ oder „erledigt“ — wie abgefragt.</param>
public record TicketListe(
    List<TicketZeile> Zeilen, string Sicht, int Meine, int Pool, int Offen, int? IchId,
    bool Eingerichtet, DateTime? LetzterAbruf, string? LetzterFehler, bool AbrufImHintergrund);

public record TicketAnhangInfo(int Id, string Dateiname, long Groesse);

/// <param name="Art">„eingehend“, „ausgehend“, „notiz“ oder „ereignis“.</param>
public record TicketNachrichtInfo(
    int Id, string Art, DateTime Zeitpunkt, string? Von, string? VonName, string? An, string? Cc, string? Betreff,
    string? Html, string? Text, string? Mitarbeiter, bool Automatisch, string? Hinweis, List<TicketAnhangInfo> Anhaenge,
    /// <summary>Die unter der Mail zitierten früheren Mails — im Ticket eingeklappt. <see cref="Html"/> bzw. <see cref="Text"/> ist dann nur der neue Teil.</summary>
    string? ZitatHtml = null, string? ZitatText = null,
    /// <summary>Anfang des neuen Teils als reiner Text — die Zeile einer zugeklappten Nachricht.</summary>
    string? Vorschau = null);

public record TicketBaustein(int Id, string Name, string? Verwendung);

/// <summary>Ein Ticket in einer Zeile — für „Frühere Tickets“ und für die Kundenakte.</summary>
public record TicketKurz(int Id, string Nummer, string Betreff, string Status, string StatusText, DateTime LetzteNachrichtAm, string? Zustaendig);

/// <summary>Tickets eines Kunden für die Akte: die offenen als Zeilen, die erledigten als Zahl.</summary>
public record TicketsDesKunden(List<TicketKurz> Offen, int Erledigt);

/// <param name="DarfBearbeiten">Rolle Support oder Admin — alle anderen lesen nur.</param>
/// <param name="Fruehere">Andere Tickets desselben Kunden bzw. Absenders, die neuesten zuerst.</param>
public record TicketDetail(
    int Id, string Nummer, string Betreff, string Status, string StatusText,
    string Absender, string? AbsenderName, int? KundeId, string? Kunde, string? Kundennummer,
    int? ZustaendigId, string? Zustaendig, DateTime ErstelltAm, string? Cc,
    List<TicketNachrichtInfo> Nachrichten, List<AuswahlEintrag> Mitarbeiter, List<TicketBaustein> Bausteine, List<TicketKurz> Fruehere,
    int? IchId, bool DarfBearbeiten, bool VersandEingerichtet,
    /// <summary>Support darf löschen, solange nichts geantwortet wurde (Spam); danach nur ein Admin.</summary>
    bool DarfLoeschen = false);

public record TicketZuweisen(int? MitarbeiterId);
public record TicketStatusSetzen(string Status);
public record TicketNotiz(string Text);
public record TicketKundeSetzen(int? KundeId);

/// <summary>Vorbelegung des Antwortfelds: Anrede, Textbaustein mit gefüllten Platzhaltern, Signatur.</summary>
/// <param name="BausteinAnhaenge">Dateien des gewählten Textbausteins — sie gehen mit, solange sie angehakt bleiben.</param>
/// <param name="UmleitungHinweis">Gesetzt, wenn Antworten hier nicht an den Kunden gehen (Testsystem, Probebetrieb).</param>
public record TicketEntwurf(
    string Html, string An, string Betreff, List<string> Hinweise, List<TicketAnhangInfo>? BausteinAnhaenge = null, string? UmleitungHinweis = null);

/// <param name="An">Empfänger; wird wie <paramref name="Cc"/> am Ticket gespeichert, wenn er sich geändert hat.</param>
/// <param name="BausteinAnhangIds">Dateien eines Textbausteins, die mitgehen sollen.</param>
/// <param name="Anhaenge">Eigene Dateien zu dieser Antwort.</param>
public record TicketAntwort(
    string Html, string? An, string? Cc, bool MitZitat,
    List<int>? BausteinAnhangIds = null, List<TicketUpload>? Anhaenge = null);

public record TicketUpload(string? Dateiname, string? InhaltBase64);

/// <summary>Wer die Antworten auf dieses Ticket bekommt.</summary>
public record TicketEmpfaenger(string? An, string? Cc);

// --- Antwortvorlagen (Textbausteine mit Verwendung „Ticket“) --------------------------

public record TicketVorlageZeile(int Id, string Name, DateTime GeaendertAm, string? GeaendertVon, bool AusOdoo);

public record TicketVorlage(int? Id, string Name, string Html);

public record TicketVorlageSpeichern(string Name, string Html);

public record TicketGesendet(string An, string? Hinweis);

public record TicketAbruf(int NeueTickets, int Zugeordnet, int Aussortiert, int SchonDa, List<string> Meldungen);

public record TicketKundenTreffer(int Id, string Name, string? Kundennummer);

// --- Administration → Ticket-Postfach -------------------------------------------------

public record TicketPostfach(
    string ImapHost, int ImapPort, string SmtpHost, int SmtpPort, string Benutzer, string Adresse, string AbsenderName,
    string SignaturHtml, string OrdnerVerarbeitet, bool AbrufAktiv, bool AntwortenFreigegeben,
    DateTime? PasswortGesetztAm, DateTime? LetzterAbruf, string? LetzterFehler, bool Testsystem,
    int AufraeumTage = 30, string? LetztesAufraeumen = null);

/// <param name="Passwort">Leer = das gespeicherte Passwort bleibt.</param>
public record TicketPostfachSpeichern(
    string ImapHost, int ImapPort, string SmtpHost, int SmtpPort, string Benutzer, string Adresse, string AbsenderName,
    string SignaturHtml, string OrdnerVerarbeitet, bool AbrufAktiv, bool AntwortenFreigegeben, string? Passwort, int AufraeumTage = 30);

/// <summary>Ergebnis eines Aufräumlaufs im Postfach.</summary>
/// <param name="Belegung">Wie voll das Postfach danach ist, wenn der Mailserver es verrät.</param>
public record TicketAufraeumen(int Geloescht, int Automatische, string? Belegung, List<string> Meldungen);

public record TicketPostfachPruefung(bool ImapGut, string ImapMeldung, bool SmtpGut, string SmtpMeldung);
