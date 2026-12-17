using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// E-Mail aus Outlook in den Verlauf der Kundenakte übernehmen (MP 04.12.2026): Das Add-in
/// schickt Text und Anhänge der geöffneten Mail, dieser Dienst legt den Eintrag an und die
/// Anhänge in der Dokumentablage ab. Regeln in <see cref="MailUebernahme"/>.
///
/// Zugangsdaten im Mailtext werden wie beim Odoo-Import maskiert. Datenbank und Dateien
/// gehören zusammen: Die Dateien werden erst geschrieben, wenn die Datenbank alles annimmt,
/// und bei einem Fehler vor dem Commit wieder entfernt. Mailinhalt steht nie im Log.
/// </summary>
public class MailUebernahmeDienst(ErpDbContext db, ILogger<MailUebernahmeDienst> log)
{
    public const string SchonDa = "Diese Mail steht schon in der Akte dieses Kunden.";

    public sealed record Anhang(string? Dateiname, byte[] Inhalt);

    public sealed record Eingang(
        int KundeId, string? Absender, string? AbsenderName, IReadOnlyList<string> An, IReadOnlyList<string> Cc,
        string? Betreff, string? MessageId, DateTimeOffset? Empfangen, string? Text,
        IReadOnlyList<Anhang> Anhaenge, IReadOnlyList<string> Ausgelassen, string? Html = null);

    public sealed record Uebernommen(int AktivitaetId, int Anhaenge, AktivitaetsRichtung Richtung);

    /// <summary>Bei welchen dieser Kunden die Mail schon in der Akte steht — für die Anzeige im Add-in.</summary>
    public async Task<HashSet<int>> SchonUebernommenAsync(IReadOnlyCollection<int> kundeIds, string? messageId, CancellationToken ct)
    {
        if (kundeIds.Count == 0 || MailUebernahme.Kennung(messageId) is not { } kennung)
            return [];
        return (await db.Aktivitaeten.AsNoTracking()
            .Where(a => kundeIds.Contains(a.KundeId) && a.MailKennung == kennung)
            .Select(a => a.KundeId).ToListAsync(ct)).ToHashSet();
    }

    /// <returns>Fehlertext für den Mitarbeiter oder das Ergebnis.</returns>
    public async Task<(string? Fehler, Uebernommen? Ergebnis)> UebernehmenAsync(
        Eingang e, int mitarbeiterId, IReadOnlyCollection<string> eigeneDomaenen, CancellationToken ct)
    {
        if (e.An.Count + e.Cc.Count > MailUebernahme.MaxEmpfaenger)
            return ("Zu viele Empfänger.", null);
        var anhaenge = e.Anhaenge.Where(a => a.Inhalt.Length > 0).ToList();
        if (MailUebernahme.AnhaengeFehler(anhaenge.Select(a => a.Inhalt.LongLength).ToList()) is { } anhangFehler)
            return (anhangFehler, null);

        var kunde = await db.Kunden.AsNoTracking().Where(k => k.Id == e.KundeId)
            .Select(k => new { k.Id, k.Kundennummer }).FirstOrDefaultAsync(ct);
        if (kunde is null)
            return ("Der Kunde zu dieser Mail existiert nicht mehr — bitte die Mail neu öffnen.", null);

        var kennung = MailUebernahme.Kennung(e.MessageId);
        if (kennung is not null && await db.Aktivitaeten.AsNoTracking()
                .AnyAsync(a => a.KundeId == kunde.Id && a.MailKennung == kennung, ct))
            return (SchonDa, null);

        var text = Mailtext(e.Html, e.Text);
        if (text.Length == 0 && anhaenge.Count == 0)
            return ("Die Mail hat weder Text noch Anhänge — es gibt nichts zu übernehmen.", null);

        string? ablage = null;
        if (anhaenge.Count > 0)
        {
            (ablage, var ablageFehler) = await AblageAsync(ct);
            if (ablage is null)
                return (ablageFehler, null);
        }

        var jetzt = DateTime.UtcNow;
        var richtung = MailUebernahme.Richtung(e.Absender, eigeneDomaenen);
        var absender = MailZuordnung.Normalisieren(e.Absender);
        List<string> vomAbsender = absender is null ? [] : [absender];
        var empfaenger = e.An.Concat(e.Cc).Select(MailZuordnung.Normalisieren).OfType<string>().Distinct().ToList();

        // Gesprächspaar: auf Kundenseite der Ansprechpartner mit der Adresse, bei uns der Kollege, der schrieb oder angeschrieben war
        var kundenAdressen = richtung == AktivitaetsRichtung.Eingehend ? vomAbsender : empfaenger;
        var ansprechpartner = await db.Ansprechpartner.AsNoTracking()
            .Where(a => a.KundeId == kunde.Id && a.Email != null && kundenAdressen.Contains(a.Email))
            .OrderByDescending(a => a.Aktiv).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.Email }).ToListAsync(ct);
        var ansprechpartnerId = kundenAdressen
            .Select(adresse => ansprechpartner.FirstOrDefault(a => string.Equals(a.Email, adresse, StringComparison.OrdinalIgnoreCase))?.Id)
            .FirstOrDefault(id => id is not null);

        var unsereAdressen = richtung == AktivitaetsRichtung.Ausgehend ? vomAbsender : empfaenger;
        var kollegen = await db.Mitarbeiter.AsNoTracking()
            .Where(m => m.Email != null && unsereAdressen.Contains(m.Email))
            .Select(m => new { m.Id, m.Email }).ToListAsync(ct);
        // Wer übernimmt, war meist selbst beteiligt — sonst der erste Kollege unter den Adressen, sonst der Übernehmende
        var kollege = kollegen.FirstOrDefault(m => m.Id == mitarbeiterId) ?? kollegen.FirstOrDefault();

        var zeitpunkt = MailUebernahme.Zeitpunkt(e.Empfangen, jetzt);
        var ausgelassen = MailUebernahme.AusgelassenText(e.Ausgelassen);
        var eintrag = new Aktivitaet
        {
            KundeId = kunde.Id,
            Typ = AktivitaetsTyp.EMail,
            Zeitpunkt = zeitpunkt,
            MitarbeiterId = kollege?.Id ?? mitarbeiterId,
            AnsprechpartnerId = ansprechpartnerId,
            Richtung = richtung,
            Betreff = MailUebernahme.Betreff(e.Betreff),
            Inhalt = (text + (ausgelassen is null ? "" : $"\n\n{ausgelassen}")).Trim(),
            // Absender ohne Ansprechpartner bleibt als Name stehen
            AutorName = richtung == AktivitaetsRichtung.Eingehend && ansprechpartnerId is null
                ? MailUebernahme.AbsenderText(e.AbsenderName, e.Absender) : null,
            // Eingehend nur an den einen Kollegen: Der steht schon als Gesprächspartner da
            Empfaenger = richtung == AktivitaetsRichtung.Eingehend && empfaenger.Count == 1 && kollege is not null
                ? null : MailUebernahme.EmpfaengerText(e.An, e.Cc),
            MailKennung = kennung,
        };

        var ortszeit = Ortszeit.VonUtc(zeitpunkt);
        var dateien = new List<(string Pfad, byte[] Inhalt)>();
        foreach (var a in anhaenge)
        {
            var name = MailUebernahme.SichererDateiname(a.Dateiname);
            var relativ = MailUebernahme.RelativerPfad(kunde.Kundennummer, ortszeit,
                Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant(), name);
            var voll = Path.GetFullPath(Path.Combine(ablage!, relativ));
            // Der Pfad entsteht aus entschärften Namen — trotzdem nie außerhalb der Dokumentablage schreiben
            if (!voll.StartsWith(ablage! + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return ("Ein Anhang ließ sich nicht sicher ablegen (Dateiname).", null);
            // Typ der Datei beim Ausliefern aus der Endung — nie aus einer Angabe der Mail
            eintrag.Anhaenge.Add(new AktivitaetAnhang { Dateiname = name, Groesse = a.Inhalt.LongLength, RelativerPfad = relativ });
            dateien.Add((voll, a.Inhalt));
        }

        // Verkaufschance: Antwort des Kunden vermerken; eine Terminbestätigung hebt die Stufe (wird mit der Mail gespeichert)
        await VerkaufschancenAutomatik.MailUebernommenAsync(db, kunde.Id, e.Betreff, richtung == AktivitaetsRichtung.Eingehend, zeitpunkt, mitarbeiterId, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.Aktivitaeten.Add(eintrag);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (kennung is not null)
        {
            // Zwei Kollegen gleichzeitig: Der eindeutige Index hat die zweite Übernahme abgewiesen
            return (SchonDa, null);
        }

        var geschrieben = new List<string>();
        void Aufraeumen()
        {
            foreach (var pfad in geschrieben)
                try { if (File.Exists(pfad)) File.Delete(pfad); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        try
        {
            foreach (var (pfad, inhalt) in dateien)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(pfad)!);
                // CreateNew: Eine vorhandene Datei gleichen Namens wird nie überschrieben
                await using var datei = new FileStream(pfad, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                geschrieben.Add(pfad);
                await datei.WriteAsync(inhalt, ct);
            }
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Aufraeumen();
            log.LogWarning(ex, "Mail aus Outlook für Kunde {Kunde}: Anhänge ließen sich nicht in der Dokumentablage ablegen", kunde.Id);
            return ("Die Anhänge ließen sich nicht in der Dokumentablage ablegen (Rechte des Dienstkontos oder Verzeichnis prüfen). Es wurde nichts gespeichert.", null);
        }
        catch
        {
            Aufraeumen();
            throw;
        }

        log.LogInformation("Mail aus Outlook in die Akte von Kunde {Kunde} übernommen (Eintrag {Eintrag}, {Anhaenge} Anhänge, von Mitarbeiter {Mitarbeiter})",
            kunde.Id, eintrag.Id, dateien.Count, mitarbeiterId);
        return (null, new Uebernommen(eintrag.Id, dateien.Count, richtung));
    }

    /// <summary>
    /// Text einer schon übernommenen Mail neu einlesen — für Einträge, deren Text ohne
    /// Zeilenumbrüche in der Akte gelandet ist. Betreff, Zeitpunkt, Beteiligte und Anhänge bleiben.
    /// </summary>
    public async Task<(string? Fehler, Uebernommen? Ergebnis)> NeuEinlesenAsync(Eingang e, CancellationToken ct)
    {
        if (MailUebernahme.Kennung(e.MessageId) is not { } kennung)
            return ("Outlook nennt für diese Mail keine Kennung — sie lässt sich nicht wiederfinden.", null);
        var eintrag = await db.Aktivitaeten.Include(a => a.Anhaenge)
            .FirstOrDefaultAsync(a => a.KundeId == e.KundeId && a.MailKennung == kennung, ct);
        if (eintrag is null)
            return ("Diese Mail steht bei diesem Kunden nicht in der Akte.", null);
        var text = Mailtext(e.Html, e.Text);
        if (text.Length == 0)
            return ("Outlook gibt für diese Mail keinen Text heraus — der Eintrag bleibt, wie er ist.", null);
        // Der Hinweis auf nicht übernommene Anhänge gehört zur ersten Übernahme und bleibt stehen
        var hinweis = (eintrag.Inhalt ?? "").LastIndexOf(MailUebernahme.AusgelassenAnfang, StringComparison.Ordinal) is var ab and >= 0
            ? eintrag.Inhalt![ab..] : null;
        eintrag.Inhalt = hinweis is null ? text : $"{text}\n\n{hinweis}";
        await db.SaveChangesAsync(ct);
        return (null, new Uebernommen(eintrag.Id, eintrag.Anhaenge.Count, eintrag.Richtung ?? AktivitaetsRichtung.Eingehend));
    }

    /// <summary>
    /// Lesbarer Text der Mail. Aus dem HTML entstehen Absätze und Zeilen, wie Outlook sie zeigt —
    /// Outlooks „reiner Text“ hängt je nach Fassung alles in eine Zeile. Zugangsdaten sind maskiert.
    /// </summary>
    private static string Mailtext(string? html, string? text)
    {
        var ausHtml = string.IsNullOrWhiteSpace(html) || html.Length > MailUebernahme.MaxHtmlZeichen
            ? "" : MailUebernahme.Text(ChatterFilter.Klartext(html));
        return ausHtml.Length > 0 ? ausHtml : ChatterFilter.ZugangsdatenMaskieren(MailUebernahme.Text(text));
    }

    private async Task<(string? Ordner, string? Fehler)> AblageAsync(CancellationToken ct)
    {
        var basis = (await db.Einstellungen.AsNoTracking()
            .Where(x => x.Schluessel == EinstellungsSchluessel.DokumentablageVerzeichnis)
            .Select(x => x.Wert).FirstOrDefaultAsync(ct))?.Trim();
        if (string.IsNullOrEmpty(basis))
            return (null, "Das Verzeichnis der Dokumentablage ist nicht konfiguriert (Administration → Verzeichnisse) — Anhänge lassen sich so nicht ablegen.");
        var voll = Path.GetFullPath(basis).TrimEnd(Path.DirectorySeparatorChar);
        return Directory.Exists(voll)
            ? (voll, null)
            : (null, "Die Dokumentablage ist nicht erreichbar (Administration → Verzeichnisse) — Anhänge lassen sich so nicht ablegen.");
    }
}
