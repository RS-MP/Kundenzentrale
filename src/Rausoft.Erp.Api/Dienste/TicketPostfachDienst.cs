using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Tickets;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>Zugang zum Support-Postfach, wie er unter Administration → Ticket-Postfach eingetragen ist (ohne Passwort).</summary>
public sealed record TicketPostfachKonfig(
    string ImapHost, int ImapPort, string SmtpHost, int SmtpPort, string Benutzer, string Adresse, string AbsenderName,
    string SignaturHtml, string OrdnerVerarbeitet, bool AbrufAktiv, bool AntwortenFreigegeben, DateTime? LetzterAbruf, string? LetzterFehler,
    int AufraeumTage = TicketPostfachKonfig.StandardAufraeumTage, string? LetztesAufraeumen = null)
{
    public const string StandardOrdner = "Kundenzentrale";

    /// <summary>Mails erledigter Tickets bleiben so viele Tage nach „Erledigt“ im Postfach (MP 09.12.2026).</summary>
    public const int StandardAufraeumTage = 30;

    public bool Eingerichtet => ImapHost.Length > 0 && SmtpHost.Length > 0 && Benutzer.Length > 0 && Adresse.Length > 0;

    /// <summary>Ordner für aussortierte automatische Mails (Abwesenheitsnotizen ohne Ticket, Schleifen).</summary>
    public string OrdnerAutomatisch => OrdnerVerarbeitet + "-Automatisch";
}

/// <summary>
/// Support-Postfach des Ticketsystems (ANFORDERUNGEN.md, „Ticketsystem“): liest den Posteingang
/// per IMAP, macht aus jeder Mail ein Ticket oder hängt sie an das Ticket ihres Gesprächsfadens,
/// und verschiebt sie danach in einen Unterordner — gelöscht wird im Postfach nichts. Server,
/// Ports und Konto stehen in den Einstellungen (wechselbar), das Passwort liegt verschlüsselt
/// als Geheimnis. Verbindungen sind immer verschlüsselt (TLS sofort oder STARTTLS als Pflicht).
/// Mailinhalte und Zugangsdaten stehen nie im Log.
/// </summary>
public class TicketPostfachDienst(ErpDbContext db, GeheimnisDienst geheimnisse, ILogger<TicketPostfachDienst> log)
{
    private const int MaxJeLauf = 40;
    private const int ZeitlimitMs = 45_000;

    /// <summary>Ein Abruf zur Zeit — Knopf und Hintergrundtakt laufen nie nebeneinander.</summary>
    private static readonly SemaphoreSlim Sperre = new(1, 1);

    // --- Einstellungen -----------------------------------------------------------------

    public async Task<TicketPostfachKonfig> KonfigAsync(CancellationToken ct)
    {
        var w = await db.Einstellungen.AsNoTracking()
            .Where(e => e.Schluessel.StartsWith(EinstellungsSchluessel.TicketsPraefix))
            .ToDictionaryAsync(e => e.Schluessel, e => e.Wert, ct);
        string Text(string schluessel) => w.GetValueOrDefault(schluessel, "").Trim();
        int Port(string schluessel, int standard) => int.TryParse(Text(schluessel), out var p) && p is > 0 and <= 65535 ? p : standard;
        var ordner = Text(EinstellungsSchluessel.TicketsOrdnerVerarbeitet);
        return new TicketPostfachKonfig(
            Text(EinstellungsSchluessel.TicketsImapHost), Port(EinstellungsSchluessel.TicketsImapPort, 993),
            Text(EinstellungsSchluessel.TicketsSmtpHost), Port(EinstellungsSchluessel.TicketsSmtpPort, 587),
            Text(EinstellungsSchluessel.TicketsBenutzer), Text(EinstellungsSchluessel.TicketsAdresse),
            Text(EinstellungsSchluessel.TicketsAbsenderName), Text(EinstellungsSchluessel.TicketsSignaturHtml),
            ordner.Length == 0 ? TicketPostfachKonfig.StandardOrdner : ordner,
            TicketRegeln.Ja(Text(EinstellungsSchluessel.TicketsAbrufAktiv)), TicketRegeln.Ja(Text(EinstellungsSchluessel.TicketsAntwortenFreigegeben)),
            DateTime.TryParse(Text(EinstellungsSchluessel.TicketsLetzterAbruf), null, System.Globalization.DateTimeStyles.RoundtripKind, out var am) ? am : null,
            Text(EinstellungsSchluessel.TicketsLetzterFehler) is { Length: > 0 } fehler ? fehler : null,
            int.TryParse(Text(EinstellungsSchluessel.TicketsAufraeumTage), out var tage) && tage is >= 0 and <= 3650 ? tage : TicketPostfachKonfig.StandardAufraeumTage,
            Text(EinstellungsSchluessel.TicketsLetztesAufraeumen) is { Length: > 0 } aufgeraeumt ? aufgeraeumt : null);
    }

    private static readonly Dictionary<string, string> Beschreibungen = new()
    {
        [EinstellungsSchluessel.TicketsImapHost] = "Ticketsystem: Posteingangsserver (IMAP)",
        [EinstellungsSchluessel.TicketsImapPort] = "Ticketsystem: IMAP-Port (993 = TLS sofort, sonst STARTTLS)",
        [EinstellungsSchluessel.TicketsSmtpHost] = "Ticketsystem: Postausgangsserver (SMTP)",
        [EinstellungsSchluessel.TicketsSmtpPort] = "Ticketsystem: SMTP-Port (587 = STARTTLS, 465 = TLS sofort)",
        [EinstellungsSchluessel.TicketsBenutzer] = "Ticketsystem: Benutzername des Support-Postfachs",
        [EinstellungsSchluessel.TicketsAdresse] = "Ticketsystem: Adresse, unter der Antworten hinausgehen",
        [EinstellungsSchluessel.TicketsAbsenderName] = "Ticketsystem: Anzeigename des Absenders",
        [EinstellungsSchluessel.TicketsSignaturHtml] = "Ticketsystem: allgemeine Support-Angaben unter dem Namen des Mitarbeiters",
        [EinstellungsSchluessel.TicketsOrdnerVerarbeitet] = "Ticketsystem: IMAP-Ordner für eingelesene Mails",
        [EinstellungsSchluessel.TicketsAbrufAktiv] = "Ticketsystem: Postfach im Hintergrund abrufen (Ja/Nein)",
        [EinstellungsSchluessel.TicketsAntwortenFreigegeben] = "Ticketsystem: Antworten gehen an den Kunden (Ja/Nein)",
        [EinstellungsSchluessel.TicketsLetzterAbruf] = "Ticketsystem: letzter Abruf (automatisch)",
        [EinstellungsSchluessel.TicketsLetzterFehler] = "Ticketsystem: Fehler beim letzten Abruf (automatisch)",
        [EinstellungsSchluessel.TicketsAufraeumTage] = "Ticketsystem: Mails erledigter Tickets nach so vielen Tagen aus dem Postfach löschen (0 = nie)",
        [EinstellungsSchluessel.TicketsLetztesAufraeumen] = "Ticketsystem: letztes Aufräumen des Postfachs (automatisch)",
    };

    /// <summary>Schreibt Einstellungen des Ticket-Postfachs; fehlende Zeilen entstehen dabei.</summary>
    public async Task SetzenAsync(IReadOnlyDictionary<string, string> werte, CancellationToken ct)
    {
        var schluessel = werte.Keys.ToList();
        var vorhanden = await db.Einstellungen.Where(e => schluessel.Contains(e.Schluessel)).ToDictionaryAsync(e => e.Schluessel, ct);
        foreach (var (s, wert) in werte)
        {
            if (vorhanden.TryGetValue(s, out var zeile))
                zeile.Wert = wert;
            else
                db.Einstellungen.Add(new Einstellung { Schluessel = s, Wert = wert, Beschreibung = Beschreibungen.GetValueOrDefault(s) });
        }
        await db.SaveChangesAsync(ct);
    }

    private Task<string?> PasswortAsync(CancellationToken ct) => geheimnisse.HolenAsync(GeheimnisSchluessel.TicketsPasswort, ct);

    public const string NichtEingerichtet = "Das Ticket-Postfach ist nicht eingerichtet (Administration → Ticket-Postfach).";
    public const string PasswortFehlt =
        "Das Passwort des Ticket-Postfachs ist nicht gesetzt oder auf diesem System nicht lesbar (Administration → Ticket-Postfach).";

    // --- Verbindungen ------------------------------------------------------------------

    private static SecureSocketOptions Tls(int port) =>
        TicketRegeln.TlsSofort(port) ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

    private static async Task<ImapClient> ImapAsync(TicketPostfachKonfig k, string passwort, CancellationToken ct)
    {
        var imap = new ImapClient { Timeout = ZeitlimitMs };
        try
        {
            await imap.ConnectAsync(k.ImapHost, k.ImapPort, Tls(k.ImapPort), ct);
            await imap.AuthenticateAsync(k.Benutzer, passwort, ct);
            return imap;
        }
        catch
        {
            imap.Dispose();
            throw;
        }
    }

    private static async Task<MailKit.Net.Smtp.SmtpClient> SmtpAsync(TicketPostfachKonfig k, string passwort, CancellationToken ct)
    {
        var smtp = new MailKit.Net.Smtp.SmtpClient { Timeout = ZeitlimitMs };
        try
        {
            await smtp.ConnectAsync(k.SmtpHost, k.SmtpPort, Tls(k.SmtpPort), ct);
            await smtp.AuthenticateAsync(k.Benutzer, passwort, ct);
            return smtp;
        }
        catch
        {
            smtp.Dispose();
            throw;
        }
    }

    private static bool IstPostfachFehler(Exception ex) =>
        ex is AuthenticationException or ServiceNotConnectedException or ServiceNotAuthenticatedException or ProtocolException
            or CommandException or SslHandshakeException or IOException or System.Net.Sockets.SocketException or TimeoutException
            or NotSupportedException;

    /// <summary>Lesbarer Grund ohne Zugangsdaten — die Texte der Mailserver nennen Server und Antwort, nie das Passwort.</summary>
    private static string FehlerText(Exception ex, string server) => ex switch
    {
        AuthenticationException => $"Anmeldung an {server} abgelehnt — Benutzername und Passwort prüfen.",
        SslHandshakeException => $"Keine verschlüsselte Verbindung zu {server} — Port und Zertifikat des Servers prüfen.",
        NotSupportedException => $"{server} bietet keine Verschlüsselung (STARTTLS) an — unverschlüsselt verbindet sich die Kundenzentrale nicht.",
        System.Net.Sockets.SocketException or IOException or TimeoutException => $"{server} ist nicht erreichbar (Servername, Port oder Firewall prüfen).",
        _ => $"{server} meldet: {VorgangsHilfen.Kuerzen(ex.Message, 300)}",
    };

    /// <summary>Prüft Anmeldung an Posteingang und Postausgang, ohne etwas zu lesen oder zu senden.</summary>
    public async Task<TicketPostfachPruefung> PruefenAsync(CancellationToken ct)
    {
        var k = await KonfigAsync(ct);
        if (!k.Eingerichtet)
            return new TicketPostfachPruefung(false, "Erst Server, Benutzer und Adresse eintragen und speichern.", false, "");
        if (await PasswortAsync(ct) is not { } passwort)
            return new TicketPostfachPruefung(false, PasswortFehlt, false, "");

        bool imapGut = false, smtpGut = false;
        string imapText, smtpText;
        try
        {
            using var imap = await ImapAsync(k, passwort, ct);
            await imap.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            imapText = $"Anmeldung in Ordnung — {imap.Inbox.Count} Mail(s) im Posteingang.";
            imapGut = true;
            await imap.DisconnectAsync(true, ct);
        }
        catch (Exception ex) when (IstPostfachFehler(ex))
        {
            imapText = FehlerText(ex, k.ImapHost);
        }
        try
        {
            using var smtp = await SmtpAsync(k, passwort, ct);
            smtpText = "Anmeldung in Ordnung.";
            smtpGut = true;
            await smtp.DisconnectAsync(true, ct);
        }
        catch (Exception ex) when (IstPostfachFehler(ex))
        {
            smtpText = FehlerText(ex, k.SmtpHost);
        }
        return new TicketPostfachPruefung(imapGut, imapText, smtpGut, smtpText);
    }

    // --- Abruf -------------------------------------------------------------------------

    private enum Ablage { NeuesTicket, Zugeordnet, Aussortiert, SchonDa }

    private sealed record EingangAnhang(string Dateiname, string? ContentId, byte[] Inhalt);

    /// <summary>Eine Mail aus dem Postfach, so weit die Kundenzentrale sie braucht.</summary>
    private sealed record Eingang(
        string? Von, string? VonName, List<string> An, List<string> Cc, string? Betreff, string? MessageId,
        string? InReplyTo, List<string> References, DateTimeOffset? Datum, string? Html, string? Text,
        List<EingangAnhang> Anhaenge, List<string> Hinweise, TicketAutomatik Automatik);

    /// <summary>Liest den Posteingang ein. Fehler am Postfach brechen den Lauf ab und stehen danach in den Einstellungen.</summary>
    public async Task<TicketAbruf> AbrufenAsync(CancellationToken ct)
    {
        if (!await Sperre.WaitAsync(0, ct))
            return new TicketAbruf(0, 0, 0, 0, ["Ein Abruf läuft gerade — bitte gleich noch einmal nachsehen."]);
        try
        {
            var k = await KonfigAsync(ct);
            if (!k.Eingerichtet)
                return new TicketAbruf(0, 0, 0, 0, [NichtEingerichtet]);
            if (await PasswortAsync(ct) is not { } passwort)
                return new TicketAbruf(0, 0, 0, 0, [PasswortFehlt]);

            await NachziehenAsync(ct);
            int neu = 0, zugeordnet = 0, aussortiert = 0, schonDa = 0, fehler = 0;
            var meldungen = new List<string>();
            string? postfachFehler = null;
            try
            {
                using var imap = await ImapAsync(k, passwort, ct);
                var eingang = imap.Inbox;
                await eingang.OpenAsync(FolderAccess.ReadWrite, ct);
                var uids = await eingang.SearchAsync(SearchQuery.All, ct);
                if (uids.Count > 0)
                {
                    var wurzel = imap.GetFolder(imap.PersonalNamespaces[0]);
                    var verarbeitet = await OrdnerAsync(wurzel, k.OrdnerVerarbeitet, ct);
                    IMailFolder? automatisch = null;
                    var jetzt = uids.OrderBy(u => u.Id).Take(MaxJeLauf).ToList();
                    var infos = await eingang.FetchAsync(jetzt, new FetchRequest(
                        MessageSummaryItems.UniqueId | MessageSummaryItems.Size | MessageSummaryItems.Envelope | MessageSummaryItems.References), ct);
                    foreach (var info in infos.OrderBy(i => i.UniqueId.Id))
                    {
                        ct.ThrowIfCancellationRequested();
                        Ablage ablage;
                        try
                        {
                            Eingang mail;
                            if ((info.Size ?? 0) > TicketRegeln.MaxMailBytes)
                            {
                                mail = AusUmschlag(info, k.Adresse);
                            }
                            else
                            {
                                using var nachricht = await eingang.GetMessageAsync(info.UniqueId, ct);
                                mail = AusMail(nachricht, k.Adresse);
                            }
                            ablage = await AblegenAsync(mail, k.Adresse, ct);
                        }
                        catch (Exception ex) when (ex is FormatException or DbUpdateException or InvalidOperationException or ArgumentException)
                        {
                            // Die Mail bleibt im Posteingang und kommt beim nächsten Lauf wieder dran — der Rest läuft weiter
                            db.ChangeTracker.Clear();
                            fehler++;
                            log.LogWarning("Ticket-Postfach: Mail {Uid} ließ sich nicht einlesen ({Art})", info.UniqueId.Id, ex.GetType().Name);
                            continue;
                        }

                        if (ablage == Ablage.Aussortiert)
                            automatisch ??= await OrdnerAsync(wurzel, k.OrdnerAutomatisch, ct);
                        await eingang.MoveToAsync(info.UniqueId, ablage == Ablage.Aussortiert ? automatisch! : verarbeitet, ct);
                        switch (ablage)
                        {
                            case Ablage.NeuesTicket: neu++; break;
                            case Ablage.Zugeordnet: zugeordnet++; break;
                            case Ablage.Aussortiert: aussortiert++; break;
                            default: schonDa++; break;
                        }
                    }
                    if (uids.Count > MaxJeLauf)
                        meldungen.Add($"Im Posteingang liegen noch {uids.Count - MaxJeLauf} weitere Mails — sie kommen beim nächsten Abruf.");
                }
                await imap.DisconnectAsync(true, ct);
            }
            catch (Exception ex) when (IstPostfachFehler(ex) && !ct.IsCancellationRequested)
            {
                postfachFehler = FehlerText(ex, k.ImapHost);
                log.LogWarning("Ticket-Postfach: Abruf abgebrochen ({Art})", ex.GetType().Name);
            }

            if (fehler > 0)
                meldungen.Add(fehler == 1
                    ? "Eine Mail ließ sich nicht einlesen und liegt weiter im Posteingang."
                    : $"{fehler} Mails ließen sich nicht einlesen und liegen weiter im Posteingang.");
            if (postfachFehler is not null)
                meldungen.Insert(0, postfachFehler);

            db.ChangeTracker.Clear();
            await SetzenAsync(new Dictionary<string, string>
            {
                [EinstellungsSchluessel.TicketsLetzterAbruf] = DateTime.UtcNow.ToString("O"),
                [EinstellungsSchluessel.TicketsLetzterFehler] = VorgangsHilfen.Kuerzen(string.Join(" ", meldungen.Take(2)), 900),
            }, ct);
            if (neu + zugeordnet + aussortiert > 0)
                log.LogInformation("Ticket-Postfach: {Neu} neue Tickets, {Zugeordnet} Mails zugeordnet, {Aussortiert} aussortiert", neu, zugeordnet, aussortiert);
            return new TicketAbruf(neu, zugeordnet, aussortiert, schonDa, meldungen);
        }
        finally
        {
            Sperre.Release();
        }
    }

    private static async Task<IMailFolder> OrdnerAsync(IMailFolder wurzel, string name, CancellationToken ct)
    {
        try
        {
            return await wurzel.GetSubfolderAsync(name, ct);
        }
        catch (FolderNotFoundException)
        {
            return await wurzel.CreateAsync(name, true, ct)
                ?? throw new IOException($"Der Ordner „{name}“ ließ sich im Postfach nicht anlegen.");
        }
    }

    /// <summary>Zu große Mail: nur Absender, Betreff und Faden — der Inhalt bleibt im Postfach.</summary>
    private static Eingang AusUmschlag(IMessageSummary info, string supportAdresse)
    {
        var umschlag = info.Envelope;
        var von = umschlag?.From.Mailboxes.FirstOrDefault() ?? umschlag?.Sender.Mailboxes.FirstOrDefault();
        var eigene = MailZuordnung.Normalisieren(von?.Address) is { } a && a == MailZuordnung.Normalisieren(supportAdresse);
        return new Eingang(
            von?.Address, von?.Name,
            umschlag?.To.Mailboxes.Select(m => m.Address).ToList() ?? [], umschlag?.Cc.Mailboxes.Select(m => m.Address).ToList() ?? [],
            umschlag?.Subject, umschlag?.MessageId, umschlag?.InReplyTo, info.References?.ToList() ?? [], umschlag?.Date,
            null, null, [],
            [$"Diese Mail ist zu groß zum Einlesen ({(info.Size ?? 0) / (1024 * 1024)} MB) — Text und Anhänge stehen nur im Postfach."],
            eigene ? TicketAutomatik.Eigene : TicketAutomatik.Nein);
    }

    private static readonly Dictionary<string, string> BildEndungen = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = ".png", ["image/jpeg"] = ".jpg", ["image/gif"] = ".gif", ["image/bmp"] = ".bmp", ["image/webp"] = ".webp",
    };

    private static Eingang AusMail(MimeMessage m, string supportAdresse)
    {
        var von = m.From.Mailboxes.FirstOrDefault() ?? m.Sender;
        var berichtsArt = m.Body?.ContentType is { } typ && typ.IsMimeType("multipart", "report") ? typ.Parameters["report-type"] : null;
        var automatik = TicketRegeln.Automatik(name => m.Headers[name], von?.Address, supportAdresse, berichtsArt);

        var hinweise = new List<string>();
        var html = m.HtmlBody;
        var text = m.TextBody;
        if (html is { Length: > TicketRegeln.MaxHtmlZeichen })
        {
            html = null;
            hinweise.Add("Der formatierte Text dieser Mail ist zu groß — angezeigt wird der reine Text.");
        }
        if (text is { Length: > TicketRegeln.MaxTextZeichen })
        {
            text = text[..TicketRegeln.MaxTextZeichen];
            hinweise.Add("Der Text dieser Mail ist gekürzt — vollständig steht er im Postfach.");
        }

        var anhaenge = new List<EingangAnhang>();
        long summe = 0;
        var bildNr = 0;
        foreach (var teil in m.BodyParts.OfType<MimePart>())
        {
            var eingebettet = !teil.IsAttachment && teil.ContentId is not null && teil.ContentType.IsMimeType("image", "*");
            if (!teil.IsAttachment && !eingebettet || teil.Content is null)
                continue;
            var roh = teil.FileName;
            if (string.IsNullOrWhiteSpace(roh))
                roh = eingebettet
                    ? $"bild{++bildNr}{BildEndungen.GetValueOrDefault(teil.ContentType.MimeType, "")}"
                    : "anhang";
            var name = Dateinamen.Sicher(roh, 200, "anhang");
            // Die kodierte Länge reicht für die grobe Grenze — so wird ein übergroßer Anhang gar nicht erst entpackt
            if (teil.Content.Stream is { CanSeek: true } strom && strom.Length > TicketRegeln.MaxAnhangBytes * 3 / 2)
            {
                hinweise.Add($"„{name}“ wurde nicht übernommen (zu groß).");
                continue;
            }
            using var puffer = new MemoryStream();
            teil.Content.DecodeTo(puffer);
            if (TicketRegeln.AnhangAusschluss(name, puffer.Length, summe, anhaenge.Count) is { } grund)
            {
                // Leere eingebettete Teile (Zählpixel) sind keinen Hinweis wert
                if (puffer.Length > 0)
                    hinweise.Add(grund);
                continue;
            }
            summe += puffer.Length;
            anhaenge.Add(new EingangAnhang(name, eingebettet ? TicketRegeln.Kennung(teil.ContentId) : null, puffer.ToArray()));
        }
        var angehaengteMails = m.BodyParts.OfType<MessagePart>().Count();
        if (angehaengteMails > 0)
            hinweise.Add(angehaengteMails == 1
                ? "Eine angehängte E-Mail wurde nicht übernommen — sie steht im Postfach."
                : $"{angehaengteMails} angehängte E-Mails wurden nicht übernommen — sie stehen im Postfach.");

        return new Eingang(
            von?.Address, von?.Name,
            m.To.Mailboxes.Select(x => x.Address).ToList(), m.Cc.Mailboxes.Select(x => x.Address).ToList(),
            m.Subject, m.MessageId, m.InReplyTo, m.References.ToList(),
            m.Date == DateTimeOffset.MinValue ? null : m.Date,
            html is null ? null : OdooMailvorlage.Saeubern(html), text, anhaenge, hinweise, automatik);
    }

    /// <summary>Macht aus der Mail ein Ticket oder hängt sie an das Ticket ihres Gesprächsfadens.</summary>
    private async Task<Ablage> AblegenAsync(Eingang e, string supportAdresse, CancellationToken ct)
    {
        var kennung = TicketRegeln.Kennung(e.MessageId) ?? TicketRegeln.ErsatzKennung(e.Von, e.Datum, e.Betreff);
        if (await db.TicketNachrichten.AsNoTracking().AnyAsync(n => n.MessageId == kennung, ct))
            return Ablage.SchonDa;
        var von = MailZuordnung.Normalisieren(e.Von);
        if (e.Automatik == TicketAutomatik.Eigene || von is null)
            return Ablage.Aussortiert;

        // 1. Gesprächsfaden: Die Mail antwortet auf eine, die im Ticket steht
        Ticket? ticket = null;
        var bezuege = TicketRegeln.Bezuege(e.InReplyTo, e.References);
        if (bezuege.Count > 0)
        {
            var ticketId = await db.TicketNachrichten.AsNoTracking()
                .Where(n => n.MessageId != null && bezuege.Contains(n.MessageId))
                .OrderByDescending(n => n.Zeitpunkt).Select(n => (int?)n.TicketId).FirstOrDefaultAsync(ct);
            if (ticketId is not null)
                ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);
        }
        // 2. Ticketnummer im Betreff — nur von jemandem, der im Ticket schon vorkommt
        if (ticket is null && TicketRegeln.NummerAusBetreff(e.Betreff) is { } nummer
            && await db.Tickets.FirstOrDefaultAsync(t => t.Id == nummer, ct) is { } kandidat)
        {
            var beteiligte = await db.TicketNachrichten.AsNoTracking()
                .Where(n => n.TicketId == kandidat.Id && (n.Art == TicketNachrichtArt.Eingehend || n.Art == TicketNachrichtArt.Ausgehend))
                .Select(n => new { n.Art, n.Von, n.An, n.Cc }).ToListAsync(ct);
            var adressen = beteiligte.SelectMany(n => n.Art == TicketNachrichtArt.Eingehend
                    ? [n.Von]
                    : $"{n.An};{n.Cc}".Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Cast<string?>())
                .Append(kandidat.AbsenderAdresse);
            if (TicketRegeln.DarfUeberBetreff(von, adressen))
                ticket = kandidat;
        }
        // Abwesenheitsnotiz oder Unzustellbarkeit ohne Ticket: kein neues Ticket
        if (ticket is null && e.Automatik != TicketAutomatik.Nein)
            return Ablage.Aussortiert;

        var jetzt = DateTime.UtcNow;
        var zeitpunkt = e.Datum is { } datum && datum.UtcDateTime <= jetzt.AddMinutes(5) && datum.UtcDateTime >= jetzt.AddDays(-30)
            ? datum.UtcDateTime : jetzt;

        var hinweise = e.Hinweise.ToList();
        var (vonName, betreff, html, text) = (e.VonName, e.Betreff, e.Html, e.Text);
        var anText = Adressliste(e.An);
        var ccText = Adressliste(e.Cc);
        // Wer außer dem Absender dabei war, bekommt die Antworten in Cc
        var ticketCc = TicketWeiterleitung.CcText(e.An.Concat(e.Cc), [supportAdresse, von]);

        // Weiterleitung eines Mitarbeiters mit „Support Weiterleitung“: Das Ticket gehört dem
        // ursprünglichen Absender, nicht dem Mitarbeiter — nur bei einer Mail, die ein neues Ticket eröffnet
        if (ticket is null)
        {
            var klartext = e.Text ?? TicketRegeln.TextAusHtml(e.Html);
            if (TicketWeiterleitung.HatMarke(e.Betreff, klartext)
                && await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv && m.Email == von)
                    .Select(m => m.Anzeigename).FirstOrDefaultAsync(ct) is { } weiterleiter)
            {
                if (TicketWeiterleitung.Lesen(e.Betreff, klartext, e.Html, [supportAdresse, von]) is { } weiter)
                {
                    hinweise.Insert(0, $"Weitergeleitet von {weiterleiter}.");
                    (von, vonName, betreff, html, text) = (weiter.Absender, weiter.AbsenderName, weiter.Betreff ?? e.Betreff, weiter.Html, weiter.Text);
                    ticketCc = weiter.Cc.Count == 0 ? null : string.Join("; ", weiter.Cc);
                    (anText, ccText) = (MailZuordnung.Normalisieren(supportAdresse), ticketCc);
                }
                else
                {
                    hinweise.Add($"„{TicketWeiterleitung.Marke}“ erkannt, aber die Adresse des ursprünglichen Absenders steht nicht in der Mail (Outlook zeigt bei manchen Kontakten nur den Namen) — bitte den Empfänger im Ticket eintragen.");
                }
            }
        }

        var neuesTicket = ticket is null;
        if (ticket is null)
        {
            ticket = new Ticket
            {
                Betreff = TicketRegeln.BetreffKern(betreff),
                AbsenderAdresse = von,
                AbsenderName = VorgangsHilfen.Kuerzen(vonName?.Trim() ?? "", 200) is { Length: > 0 } name ? name : null,
                CcAdressen = ticketCc,
                ErstelltAm = jetzt,
                LetzteNachrichtAm = jetzt,
            };
            (ticket.KundeId, ticket.AnsprechpartnerId) = await KundeZuAsync(von, ct);
            db.Tickets.Add(ticket);
        }
        else if (e.Automatik == TicketAutomatik.Nein)
        {
            // Wer neu in Cc steht oder statt des Absenders schreibt, bekommt künftige Antworten mit
            ticket.CcAdressen = TicketWeiterleitung.CcText(
                TicketWeiterleitung.CcListe(ticket.CcAdressen).Concat(e.Cc).Append(von), [supportAdresse, ticket.AbsenderAdresse]);
        }

        var nachricht = new TicketNachricht
        {
            Art = TicketNachrichtArt.Eingehend,
            Zeitpunkt = zeitpunkt,
            Von = von,
            VonName = VorgangsHilfen.Kuerzen(vonName?.Trim() ?? "", 200) is { Length: > 0 } nameVon ? nameVon : null,
            An = anText,
            Cc = ccText,
            Betreff = VorgangsHilfen.Kuerzen((betreff ?? "").Trim(), TicketRegeln.MaxBetreff),
            InhaltHtml = html,
            // Der reine Text ist immer da — die Volltextsuche liest nur ihn
            InhaltText = text ?? (html is null ? null : TicketRegeln.TextAusHtml(html)),
            MessageId = kennung,
            Automatisch = e.Automatik != TicketAutomatik.Nein,
            Hinweis = hinweise.Count == 0 ? null : VorgangsHilfen.Kuerzen(string.Join(" ", hinweise), 2000),
            Anhaenge = e.Anhaenge.Select(a => new TicketAnhang
            {
                Dateiname = a.Dateiname, Groesse = a.Inhalt.LongLength, ContentId = a.ContentId, Inhalt = a.Inhalt,
            }).ToList(),
        };
        ticket.Nachrichten.Add(nachricht);

        if (e.Automatik == TicketAutomatik.Nein)
        {
            if (!neuesTicket)
            {
                var vorher = ticket.Status;
                ticket.Status = TicketRegeln.NachEingang(vorher, ticket.ZustaendigId is not null);
                if (vorher == TicketStatus.Erledigt)
                {
                    ticket.ErledigtAm = null;
                    ticket.ErledigtVonId = null;
                    ticket.Nachrichten.Add(new TicketNachricht
                    {
                        Art = TicketNachrichtArt.Ereignis, Zeitpunkt = jetzt, InhaltText = "Wieder geöffnet: Der Kunde hat geantwortet.",
                    });
                }
            }
            ticket.LetzteNachrichtAm = jetzt;
        }
        // Auch eine Unzustellbarkeitsmeldung soll jemand ansehen
        ticket.NeuesSeit ??= jetzt;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Gleichzeitiger Abruf: Der eindeutige Index auf die Message-ID hat die zweite Ablage abgewiesen
            db.ChangeTracker.Clear();
            if (await db.TicketNachrichten.AsNoTracking().AnyAsync(n => n.MessageId == kennung, ct))
                return Ablage.SchonDa;
            throw;
        }
        // Anhänge nicht bis zum Ende des Laufs im Speicher halten
        db.ChangeTracker.Clear();
        await AkteAbgleichenAsync(ticket.Id, ct);
        return neuesTicket ? Ablage.NeuesTicket : Ablage.Zugeordnet;
    }

    // --- Kundenakte --------------------------------------------------------------------

    /// <summary>
    /// Hält den Eintrag des Tickets im Verlauf der Kundenakte auf dem Stand (MP 09.12.2026: ein
    /// Eintrag je Ticket, nicht je Mail — auch für erledigte). Ohne Kunde gibt es keinen Eintrag;
    /// wechselt der Kunde, zieht der Eintrag mit. Nach jeder Änderung am Ticket aufrufen.
    /// </summary>
    public async Task AkteAbgleichenAsync(int ticketId, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking().Where(x => x.Id == ticketId)
            .Select(x => new
            {
                x.Id, x.Betreff, x.Status, x.KundeId, x.AnsprechpartnerId, x.ZustaendigId, x.AbsenderAdresse, x.AbsenderName,
                x.ErstelltAm, x.LetzteNachrichtAm, x.ErledigtAm,
                Zustaendig = x.Zustaendig != null ? x.Zustaendig.Anzeigename : null,
                Mails = x.Nachrichten.Count(n => n.Art == TicketNachrichtArt.Eingehend || n.Art == TicketNachrichtArt.Ausgehend),
            }).FirstOrDefaultAsync(ct);
        var eintrag = await db.Aktivitaeten
            .FirstOrDefaultAsync(a => a.Typ == AktivitaetsTyp.Ticket && a.VerweisTyp == AktivitaetsVerweisTyp.Ticket && a.VerweisId == ticketId, ct);
        if (t?.KundeId is not { } kundeId)
        {
            if (eintrag is not null)
            {
                db.Aktivitaeten.Remove(eintrag);
                await db.SaveChangesAsync(ct);
            }
            return;
        }
        if (eintrag is null)
        {
            eintrag = new Aktivitaet
            {
                KundeId = kundeId, Typ = AktivitaetsTyp.Ticket, Betreff = "", VerweisTyp = AktivitaetsVerweisTyp.Ticket, VerweisId = ticketId,
            };
            db.Aktivitaeten.Add(eintrag);
        }
        var teile = new List<string>
        {
            $"Status: {TicketRegeln.StatusText(t.Status)}",
            t.Zustaendig is null ? "im Pool" : $"zuständig: {t.Zustaendig}",
            $"eröffnet am {Ortszeit.VonUtc(t.ErstelltAm):dd.MM.yyyy} von {(string.IsNullOrWhiteSpace(t.AbsenderName) ? t.AbsenderAdresse : t.AbsenderName)}",
            t.Mails == 1 ? "1 Mail" : $"{t.Mails} Mails",
        };
        if (t.ErledigtAm is { } erledigt)
            teile.Add($"erledigt am {Ortszeit.VonUtc(erledigt):dd.MM.yyyy}");
        eintrag.KundeId = kundeId;
        eintrag.Zeitpunkt = t.ErledigtAm ?? t.LetzteNachrichtAm;
        eintrag.MitarbeiterId = t.ZustaendigId;
        eintrag.AnsprechpartnerId = t.AnsprechpartnerId;
        eintrag.Richtung = AktivitaetsRichtung.Eingehend;
        eintrag.Betreff = VorgangsHilfen.Kuerzen($"Ticket {TicketRegeln.Nummer(t.Id)}: {t.Betreff}", 300);
        eintrag.Inhalt = string.Join(" · ", teile);
        eintrag.AutorName = t.ZustaendigId is null ? VorgangsHilfen.Kuerzen(t.AbsenderName ?? t.AbsenderAdresse, 200) : null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Zieht nach, was vor dem 09.12.2026 entstanden ist: Tickets mit Kunde ohne Eintrag in der Akte und
    /// Mails ohne reinen Text (die Volltextsuche liest nur den). Läuft vor jedem Abruf, ist danach leer.
    /// </summary>
    private async Task NachziehenAsync(CancellationToken ct)
    {
        var ohneEintrag = await db.Tickets.AsNoTracking()
            .Where(t => t.KundeId != null && !db.Aktivitaeten.Any(a => a.Typ == AktivitaetsTyp.Ticket
                && a.VerweisTyp == AktivitaetsVerweisTyp.Ticket && a.VerweisId == t.Id))
            .Select(t => t.Id).Take(200).ToListAsync(ct);
        foreach (var id in ohneEintrag)
            await AkteAbgleichenAsync(id, ct);
        var ohneText = await db.TicketNachrichten
            .Where(n => n.InhaltText == null && n.InhaltHtml != null && n.InhaltHtml != "").Take(200).ToListAsync(ct);
        foreach (var n in ohneText)
            n.InhaltText = TicketRegeln.TextAusHtml(n.InhaltHtml);
        if (ohneText.Count > 0)
            await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
    }

    /// <summary>Kunde zur Absenderadresse — nur wenn eindeutig: Adresse eines Ansprechpartners, sonst die Domäne (nie Freemail).</summary>
    public async Task<(int? KundeId, int? AnsprechpartnerId)> KundeZuAsync(string adresse, CancellationToken ct)
    {
        var perAdresse = await db.Ansprechpartner.AsNoTracking()
            .Where(a => a.Email == adresse)
            .OrderByDescending(a => a.Aktiv).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.KundeId }).Take(20).ToListAsync(ct);
        if (perAdresse.Count > 0)
            return perAdresse.Select(a => a.KundeId).Distinct().Count() == 1 ? (perAdresse[0].KundeId, perAdresse[0].Id) : (null, null);
        foreach (var domaene in MailZuordnung.SuchDomaenen([adresse]))
        {
            var ende = "@" + domaene;
            var kunden = await db.Ansprechpartner.AsNoTracking()
                .Where(a => a.Aktiv && a.Email != null && a.Email.EndsWith(ende))
                .Select(a => a.KundeId).Distinct().Take(2).ToListAsync(ct);
            if (kunden.Count == 1)
                return (kunden[0], null);
        }
        return (null, null);
    }

    private static string? Adressliste(IEnumerable<string> adressen) =>
        adressen.Select(MailZuordnung.Normalisieren).OfType<string>().Distinct().Take(50).ToList() is { Count: > 0 } liste
            ? VorgangsHilfen.Kuerzen(string.Join("; ", liste), 2000) : null;

    // --- Versand -----------------------------------------------------------------------

    /// <param name="An">Wohin die Mail wirklich geht (im Testsystem und Probebetrieb die Umleitung).</param>
    /// <param name="Referenzen">Message-IDs des bisherigen Fadens, die älteste zuerst.</param>
    public sealed record Ausgang(
        string An, IReadOnlyList<string> Cc, string Betreff, string Html, string Text, string MessageId,
        string? AntwortAuf, IReadOnlyList<string> Referenzen, IReadOnlyList<(string Dateiname, byte[] Inhalt)>? Anhaenge = null);

    /// <summary>
    /// Sendet über das Support-Postfach und legt eine Kopie in dessen Ordner „Gesendet“.
    /// </summary>
    /// <returns>Fehlertext (nichts gesendet) — oder null und ggf. ein Hinweis, wenn nur die Kopie nicht gelang.</returns>
    public async Task<(string? Fehler, string? Hinweis)> SendenAsync(Ausgang a, CancellationToken ct)
    {
        var k = await KonfigAsync(ct);
        if (!k.Eingerichtet)
            return (NichtEingerichtet, null);
        if (await PasswortAsync(ct) is not { } passwort)
            return (PasswortFehlt, null);

        using var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(k.AbsenderName.Length > 0 ? k.AbsenderName : null, k.Adresse));
        mail.To.Add(MailboxAddress.Parse(a.An));
        foreach (var cc in a.Cc)
            mail.Cc.Add(MailboxAddress.Parse(cc));
        mail.Subject = a.Betreff;
        mail.MessageId = a.MessageId;
        mail.Date = DateTimeOffset.Now;
        if (a.AntwortAuf is not null)
            mail.InReplyTo = a.AntwortAuf;
        foreach (var r in a.Referenzen)
            mail.References.Add(r);
        var koerper = new BodyBuilder { HtmlBody = a.Html, TextBody = a.Text };
        foreach (var (dateiname, inhalt) in a.Anhaenge ?? [])
            koerper.Attachments.Add(dateiname, inhalt);
        mail.Body = koerper.ToMessageBody();

        try
        {
            using var smtp = await SmtpAsync(k, passwort, ct);
            await smtp.SendAsync(mail, ct);
            await smtp.DisconnectAsync(true, ct);
        }
        catch (Exception ex) when (IstPostfachFehler(ex) && !ct.IsCancellationRequested)
        {
            log.LogWarning("Ticket-Postfach: Senden fehlgeschlagen ({Art})", ex.GetType().Name);
            return ("Die Antwort wurde nicht gesendet: " + FehlerText(ex, k.SmtpHost), null);
        }

        // Die Mail ist draußen — ab hier darf nichts mehr als Fehler zurückgehen
        try
        {
            using var imap = await ImapAsync(k, passwort, CancellationToken.None);
            var gesendet = await GesendetOrdnerAsync(imap);
            if (gesendet is null)
                return (null, "Im Postfach gibt es keinen Ordner „Gesendet“ — die Antwort steht nur hier im Ticket.");
            await gesendet.AppendAsync(new AppendRequest(mail, MessageFlags.Seen));
            await imap.DisconnectAsync(true);
            return (null, null);
        }
        catch (Exception ex) when (IstPostfachFehler(ex))
        {
            log.LogWarning("Ticket-Postfach: Kopie in „Gesendet“ fehlgeschlagen ({Art})", ex.GetType().Name);
            return (null, "Die Antwort ist gesendet, die Kopie im Ordner „Gesendet“ des Postfachs gelang aber nicht.");
        }
    }

    private static readonly string[] GesendetNamen = ["Gesendete Objekte", "Gesendete Elemente", "Gesendet", "Sent", "Sent Items", "Sent Messages"];

    // --- Aufräumen ---------------------------------------------------------------------

    private const int MaxJeAufraeumen = 400;

    /// <summary>
    /// Löscht aus dem Postfach, was die Kundenzentrale nicht mehr dort braucht (MP 09.12.2026 — das
    /// Postfach hat nur 2 GB): die Mails erledigter Tickets, wenn das Ticket seit der eingestellten Zahl
    /// von Tagen erledigt ist (eingegangene im Ordner für Eingelesenes, unsere Antworten in „Gesendet“),
    /// und aussortierte automatische Mails nach derselben Frist. Endgültig, ohne Papierkorb — der
    /// zählt bei IONOS zum Speicher. Danach liegen die Mails nur noch in der Datenbank; das gilt
    /// ausdrücklich auch für Mails, von denen nicht alles übernommen wurde (zu große oder gesperrte
    /// Anhänge). Der Posteingang und offene Tickets werden nie angefasst.
    /// </summary>
    public async Task<TicketAufraeumen> AufraeumenAsync(CancellationToken ct)
    {
        var k = await KonfigAsync(ct);
        if (!k.Eingerichtet)
            return new TicketAufraeumen(0, 0, null, [NichtEingerichtet]);
        if (k.AufraeumTage <= 0)
            return new TicketAufraeumen(0, 0, null, ["Das Aufräumen ist ausgeschaltet (0 Tage)."]);
        if (!await Sperre.WaitAsync(TimeSpan.FromSeconds(20), ct))
            return new TicketAufraeumen(0, 0, null, ["Gerade läuft ein Abruf — bitte gleich noch einmal versuchen."]);
        try
        {
            var grenze = DateTime.UtcNow.AddDays(-k.AufraeumTage);
            var faellig = await db.TicketNachrichten.AsNoTracking()
                .Where(n => n.PostfachGeloeschtAm == null && n.MessageId != null
                            && (n.Art == TicketNachrichtArt.Eingehend || n.Art == TicketNachrichtArt.Ausgehend)
                            && n.Ticket!.Status == TicketStatus.Erledigt && n.Ticket.ErledigtAm != null && n.Ticket.ErledigtAm <= grenze)
                .OrderBy(n => n.Id).Take(MaxJeAufraeumen)
                .Select(n => new { n.Id, n.Art, n.MessageId }).ToListAsync(ct);
            if (await PasswortAsync(ct) is not { } passwort)
                return new TicketAufraeumen(0, 0, null, [PasswortFehlt]);

            int geloescht = 0, automatische = 0;
            string? belegung = null;
            var meldungen = new List<string>();
            try
            {
                using var imap = await ImapAsync(k, passwort, ct);
                var eingehend = faellig.Where(n => n.Art == TicketNachrichtArt.Eingehend).Select(n => (n.Id, n.MessageId!)).ToList();
                var ausgehend = faellig.Where(n => n.Art == TicketNachrichtArt.Ausgehend).Select(n => (n.Id, n.MessageId!)).ToList();
                var wurzel = imap.GetFolder(imap.PersonalNamespaces[0]);

                if (eingehend.Count > 0 && await VorhandenAsync(wurzel, k.OrdnerVerarbeitet, ct) is { } verarbeitet)
                    geloescht += await NachKennungLoeschenAsync(verarbeitet, eingehend, ct);
                else if (eingehend.Count > 0)
                    await ErledigtMerkenAsync(eingehend.Select(e => e.Id).ToList(), ct);
                if (ausgehend.Count > 0 && await GesendetOrdnerAsync(imap) is { } gesendet)
                    geloescht += await NachKennungLoeschenAsync(gesendet, ausgehend, ct);
                else if (ausgehend.Count > 0)
                    await ErledigtMerkenAsync(ausgehend.Select(e => e.Id).ToList(), ct);

                // Aussortierte automatische Mails (Abwesenheitsnotizen ohne Ticket, Schleifen): nach derselben Frist weg
                if (await VorhandenAsync(wurzel, k.OrdnerAutomatisch, ct) is { } automatisch)
                {
                    await automatisch.OpenAsync(FolderAccess.ReadWrite, ct);
                    var alte = await automatisch.SearchAsync(SearchQuery.DeliveredBefore(grenze.ToLocalTime().Date), ct);
                    automatische = await EndgueltigLoeschenAsync(automatisch, alte, ct);
                    await automatisch.CloseAsync(false, ct);
                }
                belegung = await BelegungAsync(imap, ct);
                await imap.DisconnectAsync(true, ct);
            }
            catch (Exception ex) when (IstPostfachFehler(ex) && !ct.IsCancellationRequested)
            {
                meldungen.Add(FehlerText(ex, k.ImapHost));
                log.LogWarning("Ticket-Postfach: Aufräumen abgebrochen ({Art})", ex.GetType().Name);
            }
            if (faellig.Count == MaxJeAufraeumen)
                meldungen.Add("Es ist noch mehr fällig — der nächste Lauf macht weiter.");

            var stand = $"{DateTime.UtcNow:O}|{geloescht}|{automatische}|{belegung}";
            await SetzenAsync(new Dictionary<string, string> { [EinstellungsSchluessel.TicketsLetztesAufraeumen] = VorgangsHilfen.Kuerzen(stand, 900) }, ct);
            return new TicketAufraeumen(geloescht, automatische, belegung, meldungen);
        }
        finally
        {
            Sperre.Release();
        }
    }

    /// <summary>
    /// Löscht die Mails eines Tickets sofort aus dem Postfach — für ein gelöschtes Ticket (Spam). Die
    /// Kennungen müssen vor dem Löschen des Tickets gelesen sein. Gelingt es nicht, bleibt die Mail im
    /// Postfach liegen; der Rückgabetext sagt das.
    /// </summary>
    public async Task<string?> MailsLoeschenAsync(IReadOnlyList<(TicketNachrichtArt Art, string Kennung)> mails, CancellationToken ct)
    {
        if (mails.Count == 0)
            return null;
        var k = await KonfigAsync(ct);
        if (!k.Eingerichtet || await PasswortAsync(ct) is not { } passwort)
            return "Die Mail liegt weiter im Postfach (das Ticket-Postfach ist hier nicht eingerichtet).";
        if (!await Sperre.WaitAsync(TimeSpan.FromSeconds(20), ct))
            return "Die Mail liegt weiter im Postfach (gerade lief ein Abruf).";
        try
        {
            using var imap = await ImapAsync(k, passwort, ct);
            var wurzel = imap.GetFolder(imap.PersonalNamespaces[0]);
            var eingehend = mails.Where(m => m.Art == TicketNachrichtArt.Eingehend).Select(m => (0, m.Kennung)).ToList();
            var ausgehend = mails.Where(m => m.Art == TicketNachrichtArt.Ausgehend).Select(m => (0, m.Kennung)).ToList();
            if (eingehend.Count > 0 && await VorhandenAsync(wurzel, k.OrdnerVerarbeitet, ct) is { } verarbeitet)
                await NachKennungLoeschenAsync(verarbeitet, eingehend, ct);
            if (ausgehend.Count > 0 && await GesendetOrdnerAsync(imap) is { } gesendet)
                await NachKennungLoeschenAsync(gesendet, ausgehend, ct);
            await imap.DisconnectAsync(true, ct);
            return null;
        }
        catch (Exception ex) when (IstPostfachFehler(ex) && !ct.IsCancellationRequested)
        {
            log.LogWarning("Ticket-Postfach: Mails eines gelöschten Tickets blieben im Postfach ({Art})", ex.GetType().Name);
            return "Die Mail liegt weiter im Postfach: " + FehlerText(ex, k.ImapHost);
        }
        finally
        {
            Sperre.Release();
        }
    }

    private static async Task<IMailFolder?> VorhandenAsync(IMailFolder wurzel, string name, CancellationToken ct)
    {
        try
        {
            return await wurzel.GetSubfolderAsync(name, ct);
        }
        catch (FolderNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sucht die Mails über ihre Message-ID im Ordner und löscht sie endgültig. Jede Kennung gilt danach
    /// als erledigt — auch eine, die nicht (mehr) zu finden war, sonst suchte jeder Lauf sie wieder.
    /// </summary>
    /// <returns>Anzahl der gelöschten Mails.</returns>
    private async Task<int> NachKennungLoeschenAsync(IMailFolder ordner, IReadOnlyList<(int Id, string Kennung)> mails, CancellationToken ct)
    {
        await ordner.OpenAsync(FolderAccess.ReadWrite, ct);
        var geloescht = 0;
        foreach (var gruppe in mails.Chunk(15))
        {
            // Ersatz-Kennungen (Mail ohne Message-ID) stehen in keiner Mail — sie sind nicht zu finden
            var echte = gruppe.Where(m => !m.Kennung.StartsWith("ohne-kennung-", StringComparison.Ordinal)).ToList();
            if (echte.Count > 0)
            {
                var suche = echte.Select(m => (SearchQuery)SearchQuery.HeaderContains("Message-ID", m.Kennung)).Aggregate((a, b) => a.Or(b));
                geloescht += await EndgueltigLoeschenAsync(ordner, await ordner.SearchAsync(suche, ct), ct);
            }
            await ErledigtMerkenAsync(gruppe.Select(m => m.Id).Where(id => id > 0).ToList(), ct);
        }
        await ordner.CloseAsync(false, ct);
        return geloescht;
    }

    private static async Task<int> EndgueltigLoeschenAsync(IMailFolder ordner, IList<UniqueId> uids, CancellationToken ct)
    {
        if (uids.Count == 0)
            return 0;
        await ordner.AddFlagsAsync(uids, MessageFlags.Deleted, true, ct);
        // Nur diese Mails entfernen, nicht alles, was sonst als gelöscht markiert im Ordner liegt
        await ordner.ExpungeAsync(uids, ct);
        return uids.Count;
    }

    private Task ErledigtMerkenAsync(List<int> ids, CancellationToken ct) =>
        ids.Count == 0 ? Task.CompletedTask
            : db.TicketNachrichten.Where(n => ids.Contains(n.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.PostfachGeloeschtAm, DateTime.UtcNow), ct);

    /// <summary>Wie voll das Postfach ist — „412 MB von 2048 MB (20 %)“; null, wenn der Mailserver es nicht verrät.</summary>
    private static async Task<string?> BelegungAsync(ImapClient imap, CancellationToken ct)
    {
        try
        {
            var quota = await imap.Inbox.GetQuotaAsync(ct);
            if (quota?.StorageLimit is not { } grenzeKb || grenzeKb == 0 || quota.CurrentStorageSize is not { } belegtKb)
                return null;
            return $"{belegtKb / 1024} MB von {grenzeKb / 1024} MB ({belegtKb * 100 / grenzeKb} %)";
        }
        catch (Exception ex) when (ex is NotSupportedException || IstPostfachFehler(ex))
        {
            return null;
        }
    }

    private static async Task<IMailFolder?> GesendetOrdnerAsync(ImapClient imap)
    {
        try
        {
            if (imap.GetFolder(SpecialFolder.Sent) is { } besonders)
                return besonders;
        }
        catch (NotSupportedException)
        {
            // Der Server kennzeichnet seine Ordner nicht — dann über den Namen
        }
        var wurzel = imap.GetFolder(imap.PersonalNamespaces[0]);
        var ordner = await wurzel.GetSubfoldersAsync(false);
        return GesendetNamen
            .Select(name => ordner.FirstOrDefault(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(o => o is not null);
    }
}

/// <summary>
/// Takt des Ticket-Postfachs: alle zwei Minuten abrufen, solange „Postfach im Hintergrund
/// abrufen“ eingeschaltet ist. Läuft nur im Produktivsystem — im Testsystem wird auf Knopfdruck
/// abgerufen. Fehler brechen den Takt nie ab.
/// </summary>
public class TicketHintergrund(IServiceScopeFactory scopeFactory, ILogger<TicketHintergrund> log) : BackgroundService
{
    private DateOnly? _aufgeraeumtAm;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(75), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var dienst = scope.ServiceProvider.GetRequiredService<TicketPostfachDienst>();
                var k = await dienst.KonfigAsync(stoppingToken);
                if (k is { Eingerichtet: true, AbrufAktiv: true })
                {
                    await dienst.AbrufenAsync(stoppingToken);
                    // Einmal am Tag, nachts: Mails erledigter Tickets aus dem Postfach löschen (das Postfach ist klein)
                    var jetzt = DateTime.Now;
                    if (jetzt.Hour >= 2 && _aufgeraeumtAm != DateOnly.FromDateTime(jetzt))
                    {
                        _aufgeraeumtAm = DateOnly.FromDateTime(jetzt);
                        var lauf = await dienst.AufraeumenAsync(stoppingToken);
                        if (lauf.Geloescht + lauf.Automatische > 0 || lauf.Meldungen.Count > 0)
                            log.LogInformation("Ticket-Postfach aufgeräumt: {Mails} Mails erledigter Tickets, {Automatische} automatische, {Meldungen} Meldungen",
                                lauf.Geloescht, lauf.Automatische, lauf.Meldungen.Count);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Ticket-Takt fehlgeschlagen");
            }
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }
}
