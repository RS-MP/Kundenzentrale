using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Zahlungen;
using Rausoft.Erp.Dtos;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>Autorisierung „Buchhaltung": Zahlungseingänge und offene Posten — Rolle Buchhaltung oder Admin.</summary>
public class BuchhaltungAnforderung : IAuthorizationRequirement
{
    public const string Policy = "Buchhaltung";
}

public class BuchhaltungAnforderungHandler(AngemeldeterMitarbeiter angemeldet) : AuthorizationHandler<BuchhaltungAnforderung>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, BuchhaltungAnforderung anforderung)
    {
        if (await angemeldet.HatRolleAsync(MitarbeiterRolle.Buchhaltung | MitarbeiterRolle.Admin))
            context.Succeed(anforderung);
    }
}

/// <summary>
/// Kontoauszüge (ANFORDERUNGEN.md, Entscheidung MP 26.11.2026): Die Datei wird in den
/// Eingangsordner kopiert; die Kundenzentrale liest die Zahlungseingänge, ordnet sie den
/// offenen Odoo-Rechnungen zu und registriert eindeutige Fälle als Zahlung in Odoo. Alles
/// andere liegt in der Klärungsliste. Regeln:
/// - Gespeichert werden nur gebuchte Eingänge; Abgänge werden gezählt und verworfen.
/// - Dieselbe Buchung entsteht nie doppelt (Fingerabdruck), auch wenn Dateien sich überlappen.
/// - Geschrieben wird ausschließlich über <see cref="OdooSchreibZugang"/> (Ziel Aus/Test/Produktiv).
/// - Vor dem Aufruf in Odoo wird der Eingang als „Buchung unklar" gespeichert: Bricht der
///   Aufruf ab, wird nie von selbst ein zweites Mal gebucht.
/// </summary>
public class ZahlungsDienst(
    ErpDbContext db, IServiceScopeFactory scopeFactory, IConfiguration konfiguration, OdooSchreibZugang schreibZugang,
    MailDienst mail, ILogger<ZahlungsDienst> log)
{
    private const int MaxDateienJeLauf = 50;
    private static readonly TimeSpan LeseWartezeit = TimeSpan.FromSeconds(30);
    private static readonly CultureInfo Deutsch = CultureInfo.GetCultureInfo("de-DE");

    // Takt und Knopf dürfen nicht gleichzeitig einlesen oder buchen
    private static readonly SemaphoreSlim Sperre = new(1, 1);

    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Eingänge, die in diesem Lauf wegen einer Zahler-Regel gleich ausgeblendet wurden (der Dienst lebt je Anfrage, Läufe sind gesperrt).</summary>
    private int _ausgeblendetImLauf;

    public record Einstellungen(
        string Verzeichnis, bool AutomatischBuchen, string Journal, string Empfaenger, string BerichtTag,
        string ErlaubteDomaenen, string? LetzterLauf);

    public async Task<Einstellungen> EinstellungenAsync(CancellationToken ct)
    {
        var w = await db.Einstellungen.AsNoTracking()
            .Where(e => e.Schluessel.StartsWith("Zahlungen.") || e.Schluessel == EinstellungsSchluessel.ZertifikateEmpfaengerDomaenen
                        || e.Schluessel == EinstellungsSchluessel.MailAbsender)
            .ToDictionaryAsync(e => e.Schluessel, e => e.Wert, ct);
        return new Einstellungen(
            w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenEingangVerzeichnis, "").Trim(),
            !(w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenAutomatischBuchen, "Ja").Trim().ToLowerInvariant() is "nein" or "false" or "0" or "aus"),
            w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenOdooJournal, "").Trim(),
            w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenEmpfaenger, ""),
            w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenBerichtTag, ""),
            BerichtsRegeln.DomaenenText(w.GetValueOrDefault(EinstellungsSchluessel.ZertifikateEmpfaengerDomaenen), w.GetValueOrDefault(EinstellungsSchluessel.MailAbsender)),
            w.GetValueOrDefault(EinstellungsSchluessel.ZahlungenLetzterLauf) is { Length: > 0 } lauf ? lauf : null);
    }

    /// <summary>Kontoauszüge, die im Eingangsordner auf das Einlesen warten.</summary>
    public static List<FileInfo> Wartend(string verzeichnis)
    {
        try
        {
            return verzeichnis.Length == 0 || !Directory.Exists(verzeichnis)
                ? []
                : new DirectoryInfo(verzeichnis).EnumerateFiles("*.csv", SearchOption.TopDirectoryOnly)
                    .OrderBy(f => f.LastWriteTimeUtc).Take(MaxDateienJeLauf).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    // --- Übersicht -------------------------------------------------------------------

    public async Task<ZahlungenUebersicht> UebersichtAsync(CancellationToken ct)
    {
        var e = await EinstellungenAsync(ct);
        var stand = await schreibZugang.StandAsync(ct);
        var grenze = Heute.AddDays(-60);
        var alle = await db.Bankumsaetze.AsNoTracking()
            .Where(u => u.Status == UmsatzStatus.Klaerung || u.Status == UmsatzStatus.Zugeordnet
                        || u.Status == UmsatzStatus.BuchungUnklar || u.Buchungstag >= grenze)
            .OrderByDescending(u => u.Buchungstag).ThenByDescending(u => u.Id)
            .Take(1000)
            .ToListAsync(ct);
        List<UmsatzEintrag> Liste(params UmsatzStatus[] status) => alle.Where(u => status.Contains(u.Status)).Select(Eintrag).ToList();
        return new ZahlungenUebersicht(
            Liste(UmsatzStatus.Klaerung, UmsatzStatus.BuchungUnklar), Liste(UmsatzStatus.Zugeordnet),
            Liste(UmsatzStatus.Gebucht), Liste(UmsatzStatus.Ignoriert),
            new ZahlungenStand(e.Verzeichnis.Length > 0, Wartend(e.Verzeichnis).Count, e.LetzterLauf,
                stand.Ziel.ToString(), schreibZugang.SchreibSperre(stand), e.AutomatischBuchen,
                await db.AusgeblendeteZahler.AsNoTracking().OrderBy(z => z.Name)
                    .Select(z => new ZahlerRegelEintrag(z.Id, z.Name, z.ErstelltAm)).ToListAsync(ct)));
    }

    private static UmsatzEintrag Eintrag(Bankumsatz u) => new(
        u.Id, u.Buchungstag, u.Zahler, u.Verwendungszweck, u.Betrag, u.Waehrung,
        u.Status switch
        {
            UmsatzStatus.Zugeordnet => "zugeordnet", UmsatzStatus.Gebucht => "gebucht", UmsatzStatus.Ignoriert => "ignoriert",
            UmsatzStatus.BuchungUnklar => "unklar", _ => "klaerung",
        },
        u.Hinweis, u.Rechnung, u.RechnungKunde, u.KundeId, u.Automatisch, u.GebuchtAm, u.GebuchtZiel?.ToString(), u.Datei,
        NichtSelbstGebucht(u));

    /// <summary>
    /// Steht als gebucht, die Zahlung hat aber nicht die Kundenzentrale in Odoo geschrieben: von Hand
    /// „in Odoo erledigt“ oder beim Einlesen als schon bezahlt erkannt. Das lässt sich ohne Folgen in
    /// Odoo zurück in die Klärung legen.
    /// </summary>
    private static bool NichtSelbstGebucht(Bankumsatz u) => u.Status == UmsatzStatus.Gebucht && u.GebuchtIn is null;

    public async Task<OffenePostenListe> OffenePostenAsync(CancellationToken ct)
    {
        var (rechnungen, hinweis) = await RechnungenAsync(ct);
        if (rechnungen is null)
            return new OffenePostenListe([], 0, 0, hinweis);
        var kunden = await KundenAsync(rechnungen, ct);
        var heute = Heute;
        var posten = rechnungen
            .Select(r => new OffenerPosten(r.Nummer, r.Kunde, r.FirmaId is { } f && kunden.TryGetValue(f, out var k) ? k : null,
                r.Datum, r.Faellig, r.Faellig is { } d && d < heute ? heute.DayNumber - d.DayNumber : null,
                r.Betrag, r.Offen, r.Waehrung))
            .OrderByDescending(p => p.TageUeberfaellig ?? -1).ThenBy(p => p.Faellig ?? DateOnly.MaxValue)
            .ToList();
        return new OffenePostenListe(posten, posten.Sum(p => p.Offen),
            posten.Where(p => p.TageUeberfaellig is not null).Sum(p => p.Offen),
            rechnungen.Count >= OffenePosten.MaxRechnungen ? "Die Liste ist abgeschnitten — Odoo hat mehr offene Rechnungen." : null);
    }

    // --- Einlesen ----------------------------------------------------------------------

    /// <summary>Liest alle wartenden Dateien, ordnet zu und bucht. Auch ohne neue Datei: holt liegengebliebene Buchungen nach.</summary>
    public async Task<ZahlungsLauf> EinlesenAsync(CancellationToken ct)
    {
        if (!await Sperre.WaitAsync(TimeSpan.Zero, ct))
            return new ZahlungsLauf(0, 0, 0, 0, 0, 0, 0, ["Ein Lauf ist gerade aktiv — bitte gleich noch einmal aktualisieren."]);
        try
        {
            _ausgeblendetImLauf = 0;
            var e = await EinstellungenAsync(ct);
            var meldungen = new List<string>();
            int dateien = 0, neu = 0, doppelt = 0, abgaenge = 0, vorgemerkt = 0;

            if (e.Verzeichnis.Length == 0)
                meldungen.Add("Der Eingangsordner ist nicht eingerichtet (Administration → Kontoauszüge).");
            else if (!Directory.Exists(e.Verzeichnis))
                meldungen.Add("Der Eingangsordner ist nicht erreichbar — Pfad und Rechte des Dienstkontos prüfen.");
            else
                foreach (var datei in Wartend(e.Verzeichnis))
                {
                    ct.ThrowIfCancellationRequested();
                    // Wird die Datei gerade noch kopiert, kommt sie beim nächsten Lauf dran
                    if (datei.LastWriteTimeUtc > DateTime.UtcNow.AddSeconds(-10))
                        continue;
                    var ergebnis = await DateiEinlesenAsync(datei, ct);
                    if (ergebnis is null)
                        continue;
                    dateien++;
                    if (ergebnis.Value.Inhalt.Fehler is { } fehler)
                    {
                        meldungen.Add($"{datei.Name}: {fehler} Die Datei liegt jetzt im Unterordner „fehler“.");
                        Verschieben(datei, "fehler", meldungen);
                        continue;
                    }
                    neu += ergebnis.Value.Neu;
                    doppelt += ergebnis.Value.Inhalt.Eingaenge.Count - ergebnis.Value.Neu;
                    abgaenge += ergebnis.Value.Inhalt.Abgaenge;
                    vorgemerkt += ergebnis.Value.Inhalt.Vorgemerkt;
                    meldungen.AddRange(ergebnis.Value.Inhalt.Warnungen.Take(5).Select(w => $"{datei.Name}: {w}"));
                    Verschieben(datei, "verarbeitet", meldungen);
                }

            return await AbschliessenAsync(e, dateien, neu, doppelt, abgaenge, vorgemerkt, meldungen, ct);
        }
        finally
        {
            Sperre.Release();
        }
    }

    /// <summary>
    /// Kontoauszug, den jemand auf der Seite „Zahlungen“ ausgewählt hat (MP 27.11.2026: „Ich lade
    /// die aktuelle Datei vom Onlinebanking und kann dann einfach per Klick die Datei auswählen“).
    /// Derselbe Weg wie aus dem Eingangsordner — einlesen, zuordnen, buchen —, nur ohne Ordner.
    /// Die Datei selbst wird nicht aufbewahrt: Sie enthält auch alle Abgänge, und die gehören
    /// nicht auf den Server. Gespeichert werden wie immer nur die gebuchten Eingänge.
    /// </summary>
    /// <returns>Fehlertext (es wurde nichts übernommen) oder das Ergebnis des Laufs.</returns>
    public async Task<(string? Fehler, ZahlungsLauf? Lauf)> DateiVerarbeitenAsync(
        string? dateiname, byte[] bytes, int? mitarbeiterId, CancellationToken ct)
    {
        if (KontoauszugLeser.DateiFehler(bytes) is { } dateiFehler)
            return (dateiFehler, null);
        // Der Name kommt vom Rechner des Mitarbeiters: nur der letzte Teil, ohne Pfad und Sonderzeichen
        var name = Dateinamen.Sicher(Path.GetFileName((dateiname ?? "").Replace('\\', '/')), maxLaenge: 200, ersatz: "kontoauszug.csv");
        if (!await Sperre.WaitAsync(TimeSpan.FromSeconds(5), ct))
            return ("Ein Lauf ist gerade aktiv — bitte gleich noch einmal versuchen.", null);
        _ausgeblendetImLauf = 0;
        try
        {
            var (inhalt, neu) = await UebernehmenAsync(bytes, name, ct);
            if (inhalt.Fehler is { } fehler)
                return ($"{name}: {fehler} Es wurde nichts übernommen.", null);
            log.LogInformation("Kontoauszug {Datei} von Hand ausgewählt (Mitarbeiter {Mitarbeiter})", name, mitarbeiterId);
            var meldungen = inhalt.Warnungen.Take(5).Select(w => $"{name}: {w}").ToList();
            if (inhalt.Eingaenge.Count == 0)
                meldungen.Add($"{name}: Die Datei enthält keine gebuchten Zahlungseingänge.");
            return (null, await AbschliessenAsync(await EinstellungenAsync(ct), 1, neu, inhalt.Eingaenge.Count - neu,
                inhalt.Abgaenge, inhalt.Vorgemerkt, meldungen, ct));
        }
        finally
        {
            Sperre.Release();
        }
    }

    /// <summary>Nach dem Einlesen, gleich aus welcher Quelle: zuordnen, buchen, Lauf festhalten und melden.</summary>
    private async Task<ZahlungsLauf> AbschliessenAsync(
        Einstellungen e, int dateien, int neu, int doppelt, int abgaenge, int vorgemerkt, List<string> meldungen, CancellationToken ct)
    {
        var (gebucht, klaerung, schonBezahlt) = await ZuordnenUndBuchenAsync(e, meldungen, ct);
        var lauf = new ZahlungsLauf(dateien, neu, doppelt, abgaenge, vorgemerkt, gebucht, klaerung, meldungen, schonBezahlt, _ausgeblendetImLauf);
        if (dateien > 0 || gebucht > 0 || schonBezahlt > 0)
        {
            await LetztenLaufSetzenAsync(
                $"{DateTime.Now:dd.MM.yyyy HH:mm} — {dateien} Datei(en), {neu} neue Eingänge, {gebucht} in Odoo gebucht, " +
                $"{(schonBezahlt > 0 ? $"{schonBezahlt} waren in Odoo schon bezahlt, " : "")}{klaerung} zur Klärung", ct);
            log.LogInformation("Kontoauszüge: {Dateien} Datei(en), {Neu} neue Eingänge, {Gebucht} gebucht, {Klaerung} zur Klärung",
                dateien, neu, gebucht, klaerung);
        }
        // Nur melden, wenn etwas dabei ist, das jemanden angeht — nicht für lauter ausgeblendete Zahler
        if (neu > _ausgeblendetImLauf)
            await LaufMeldenAsync(e, lauf, ct);
        return lauf;
    }

    private async Task<(KontoauszugInhalt Inhalt, int Neu)?> DateiEinlesenAsync(FileInfo datei, CancellationToken ct)
    {
        byte[] bytes;
        try
        {
            if (datei.Length > KontoauszugLeser.MaxBytes)
                return (new KontoauszugInhalt([], 0, 0, [], $"Die Datei ist größer als {KontoauszugLeser.MaxBytes / 1024 / 1024} MB."), 0);
            // Exklusiv öffnen: Schreibt noch jemand, scheitert das — dann beim nächsten Lauf
            await using var strom = new FileStream(datei.FullName, FileMode.Open, FileAccess.Read, FileShare.None);
            bytes = new byte[strom.Length];
            await strom.ReadExactlyAsync(bytes, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogWarning("Kontoauszug {Datei} ist noch nicht lesbar ({Art}) — nächster Lauf", datei.Name, ex.GetType().Name);
            return null;
        }
        return await UebernehmenAsync(bytes, datei.Name, ct);
    }

    /// <summary>Liest den Inhalt und speichert die Eingänge, die noch nicht bekannt sind (Fingerabdruck).</summary>
    private async Task<(KontoauszugInhalt Inhalt, int Neu)> UebernehmenAsync(byte[] bytes, string dateiname, CancellationToken ct)
    {
        var inhalt = KontoauszugLeser.Lesen(KontoauszugLeser.Text(bytes));
        if (inhalt.Fehler is not null || inhalt.Eingaenge.Count == 0)
            return (inhalt, 0);

        var abdruecke = inhalt.Eingaenge.Select(z => z.Fingerabdruck).ToList();
        var bekannt = (await db.Bankumsaetze.AsNoTracking().Where(u => abdruecke.Contains(u.Fingerabdruck))
            .Select(u => u.Fingerabdruck).ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
        var neue = inhalt.Eingaenge.Where(z => bekannt.Add(z.Fingerabdruck)).ToList();
        // Zahler, die nie eine Rechnung bezahlen (Krankenkasse, Finanzamt …): gleich ausgeblendet, ohne Verwendungszweck
        var immerAusblenden = (await db.AusgeblendeteZahler.AsNoTracking().Select(z => z.Schluessel).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var z in neue)
        {
            var ausblenden = immerAusblenden.Contains(ZahlerRegeln.Schluessel(z.Zahler));
            if (ausblenden)
                _ausgeblendetImLauf++;
            db.Bankumsaetze.Add(new Bankumsatz
            {
                Fingerabdruck = z.Fingerabdruck, Auftragskonto = z.Auftragskonto, Buchungstag = z.Buchungstag, Valuta = z.Valuta,
                Buchungstext = z.Buchungstext, Zahler = z.Zahler, Betrag = z.Betrag,
                Verwendungszweck = ausblenden ? ZahlerRegeln.OhneVerwendungszweck : z.Verwendungszweck,
                Waehrung = z.Waehrung, Datei = VorgangsHilfen.Kuerzen(dateiname, 260), ImportiertAm = DateTime.UtcNow,
                Status = ausblenden ? UmsatzStatus.Ignoriert : UmsatzStatus.Klaerung,
                Hinweis = ausblenden ? ZahlerRegeln.HinweisRegel : null,
            });
        }
        await db.SaveChangesAsync(ct);
        return (inhalt, neue.Count);
    }

    private void Verschieben(FileInfo datei, string unterordner, List<string> meldungen)
    {
        try
        {
            var ziel = Directory.CreateDirectory(Path.Combine(datei.DirectoryName!, unterordner)).FullName;
            var name = $"{DateTime.Now:yyyyMMdd-HHmmss}_{datei.Name}";
            for (var i = 2; File.Exists(Path.Combine(ziel, name)); i++)
                name = $"{DateTime.Now:yyyyMMdd-HHmmss}-{i}_{datei.Name}";
            datei.MoveTo(Path.Combine(ziel, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Die Eingänge sind gespeichert; bleibt die Datei liegen, erkennt der nächste Lauf sie als doppelt
            log.LogWarning(ex, "Kontoauszug {Datei} konnte nicht nach {Ordner} verschoben werden", datei.Name, unterordner);
            meldungen.Add($"{datei.Name}: eingelesen, ließ sich aber nicht in den Unterordner „{unterordner}“ verschieben (Rechte des Dienstkontos prüfen).");
        }
    }

    // --- Zuordnen und Buchen -------------------------------------------------------------

    private async Task<(int Gebucht, int Klaerung, int SchonBezahlt)> ZuordnenUndBuchenAsync(Einstellungen e, List<string> meldungen, CancellationToken ct)
    {
        var offen = await db.Bankumsaetze
            .Where(u => u.Status == UmsatzStatus.Klaerung || u.Status == UmsatzStatus.Zugeordnet || u.Status == UmsatzStatus.BuchungUnklar)
            .OrderBy(u => u.Buchungstag).ThenBy(u => u.Id)
            .ToListAsync(ct);
        var klaerung = offen.Where(u => u.Status == UmsatzStatus.Klaerung).ToList();
        var schonBezahlt = 0;
        if (klaerung.Count > 0)
        {
            var (rechnungen, hinweis) = await RechnungenAsync(ct);
            if (rechnungen is null)
                meldungen.Add($"{hinweis} Die Eingänge bleiben in der Klärung und werden beim nächsten Lauf zugeordnet.");
            else
            {
                var kunden = await KundenAsync(rechnungen, ct);
                // Eine Rechnung wird in einem Lauf nur einmal vergeben — zahlt der Kunde doppelt, geht der zweite Eingang in die Klärung
                var vergeben = offen.Where(u => u.Status != UmsatzStatus.Klaerung && u.Rechnung is not null)
                    .Select(u => u.Rechnung!).ToHashSet(StringComparer.OrdinalIgnoreCase);
                // Nennt der Verwendungszweck keine offene Rechnung, ist sie vielleicht schon bezahlt (von Hand in Odoo gebucht)
                var ohneOffene = new List<Bankumsatz>();
                foreach (var u in klaerung)
                {
                    var frei = rechnungen.Where(r => !vergeben.Contains(r.Nummer)).ToList();
                    var z = ZahlungsZuordnung.Pruefen(u.Verwendungszweck, u.Zahler, u.Betrag, u.Waehrung, frei);
                    var vorschlag = z.Rechnungen.Count == 1 ? z.Rechnungen[0] : null;
                    u.Hinweis = VorgangsHilfen.Kuerzen(z.Grund, 500);
                    u.Rechnung = vorschlag?.Nummer;
                    u.RechnungKunde = vorschlag?.Kunde is { } name ? VorgangsHilfen.Kuerzen(name, 200) : null;
                    u.KundeId = vorschlag?.FirmaId is { } f && kunden.TryGetValue(f, out var k) ? k : null;
                    if (z.Art is ZuordnungsArt.Keine or ZuordnungsArt.NurBetrag)
                        ohneOffene.Add(u);
                    if (z.Art != ZuordnungsArt.Eindeutig)
                        continue;
                    u.Status = UmsatzStatus.Zugeordnet;
                    u.Automatisch = true;
                    u.ZugeordnetAm = DateTime.UtcNow;
                    vergeben.Add(vorschlag!.Nummer);
                }
                await db.SaveChangesAsync(ct);
                schonBezahlt = await SchonBezahltAsync(ohneOffene, meldungen, ct);
            }
        }

        // Buchen: von Hand Zugeordnetes immer, automatisch Zugeordnetes nur, wenn eingeschaltet
        var zuBuchen = offen.Where(u => u.Status == UmsatzStatus.Zugeordnet && (!u.Automatisch || e.AutomatischBuchen)).ToList();
        var gebucht = 0;
        if (zuBuchen.Count > 0)
        {
            var verbindung = await SchreibVerbindungAsync(meldungen, zuBuchen.Count, ct);
            if (verbindung is not null)
                foreach (var u in zuBuchen)
                    if (await BuchenAsync(u, verbindung, e.Journal, ct))
                        gebucht++;
        }
        return (gebucht, offen.Count(u => u.Status is UmsatzStatus.Klaerung or UmsatzStatus.BuchungUnklar), schonBezahlt);
    }

    /// <summary>So weit zurück werden bezahlte Rechnungen gelesen — wer heute zahlt, zahlt keine ältere Rechnung.</summary>
    private const int BezahlteRueckblickTage = 400;

    /// <summary>
    /// Eingänge, zu denen keine offene Rechnung passt: Ist die genannte Rechnung in Odoo schon
    /// bezahlt und steht dort genau diese Zahlung (Betrag, Tag — Regeln in
    /// <see cref="ZahlungsZuordnung.BezahltPruefen"/>), ist der Eingang erledigt. Sonst bleibt er
    /// in der Klärung, mit dem, was Odoo dazu weiß. Geschrieben wird in Odoo nichts.
    /// </summary>
    /// <returns>Anzahl der als erledigt übernommenen Eingänge.</returns>
    private async Task<int> SchonBezahltAsync(List<Bankumsatz> eingaenge, List<string> meldungen, CancellationToken ct)
    {
        if (eingaenge.Count == 0)
            return 0;
        List<(Bankumsatz Eingang, BezahlteRechnung Rechnung)> faelle;
        Dictionary<int, List<OdooZahlung>> zahlungen;
        try
        {
            var (odoo, _) = await OdooImportDienst.VerbindenAsync(scopeFactory, konfiguration);
            var bezahlte = await BezahlteRechnungen.LadenAsync(odoo, Heute.AddDays(-BezahlteRueckblickTage)).WaitAsync(LeseWartezeit, ct);
            faelle = [];
            foreach (var u in eingaenge)
            {
                var genannt = ZahlungsZuordnung.BezahlteGenannt(u.Verwendungszweck, bezahlte);
                if (genannt.Count == 1)
                    faelle.Add((u, genannt[0]));
                else if (genannt.Count > 1)
                    u.Hinweis = VorgangsHilfen.Kuerzen(
                        $"Im Verwendungszweck stehen mehrere Rechnungen, die in Odoo schon bezahlt sind ({string.Join(", ", genannt.Take(5).Select(r => r.Nummer))}) — bitte in Odoo prüfen.", 500);
            }
            if (faelle.Count == 0)
            {
                await db.SaveChangesAsync(ct);
                return 0;
            }
            try
            {
                zahlungen = await BezahlteRechnungen.ZahlungenAsync(odoo, faelle.Select(f => f.Rechnung.Id).Distinct().ToList()).WaitAsync(LeseWartezeit, ct);
            }
            catch (OdooFehlerException ex)
            {
                // Der Odoo-Benutzer der Anbindung darf den Ausgleich nicht lesen: Dann wird nichts von selbst erledigt
                log.LogWarning("Zahlungen an bezahlten Rechnungen nicht lesbar ({Art})", ex.Art);
                meldungen.Add("Odoo gibt die Zahlungen an bezahlten Rechnungen nicht heraus (Leserecht des Odoo-Benutzers der Anbindung) — solche Eingänge bleiben in der Klärung.");
                zahlungen = [];
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TimeoutException or TaskCanceledException
                                   && !ct.IsCancellationRequested)
        {
            log.LogWarning("Bezahlte Rechnungen: Odoo nicht erreichbar ({Art})", ex is OdooFehlerException o ? o.Art : ex.GetType().Name);
            return 0;
        }

        // Jede Zahlung in Odoo deckt nur einen Eingang: mitzählen, was der Rechnung schon als gebucht zugeordnet ist
        var nummern = faelle.Select(f => f.Rechnung.Nummer).Distinct().ToList();
        var uebernommen = (await db.Bankumsaetze.AsNoTracking()
                .Where(u => u.Status == UmsatzStatus.Gebucht && u.Rechnung != null && nummern.Contains(u.Rechnung))
                .Select(u => new { u.Rechnung, u.Betrag }).ToListAsync(ct))
            .GroupBy(u => (Nummer: u.Rechnung!.ToUpperInvariant(), u.Betrag)).ToDictionary(g => g.Key, g => g.Count());
        var kunden = await KundenAsync(faelle.Select(f => f.Rechnung.FirmaId).OfType<int>().Distinct().ToList(), ct);
        var erledigt = 0;
        foreach (var (u, r) in faelle.OrderBy(f => f.Eingang.Buchungstag).ThenBy(f => f.Eingang.Id))
        {
            var schluessel = (r.Nummer.ToUpperInvariant(), u.Betrag);
            var ergebnis = ZahlungsZuordnung.BezahltPruefen(u.Betrag, u.Buchungstag, u.Waehrung, r,
                zahlungen.GetValueOrDefault(r.Id, []), uebernommen.GetValueOrDefault(schluessel));
            u.Hinweis = VorgangsHilfen.Kuerzen(ergebnis.Grund, 500);
            u.Rechnung = r.Nummer;
            u.RechnungKunde = r.Kunde is { } name ? VorgangsHilfen.Kuerzen(name, 200) : null;
            u.KundeId = r.FirmaId is { } f && kunden.TryGetValue(f, out var k) ? k : null;
            if (!ergebnis.Erledigt)
                continue;
            // „Gebucht“ ohne GebuchtIn: Die Zahlung steht in Odoo, geschrieben hat sie nicht die Kundenzentrale
            u.Status = UmsatzStatus.Gebucht;
            u.Automatisch = true;
            u.GebuchtAm = DateTime.UtcNow;
            u.GebuchtZiel = OdooSchreibZiel.Produktiv;
            uebernommen[schluessel] = uebernommen.GetValueOrDefault(schluessel) + 1;
            erledigt++;
        }
        await db.SaveChangesAsync(ct);
        if (erledigt > 0)
            log.LogInformation("Kontoauszüge: {Anzahl} Eingänge waren in Odoo schon bezahlt und sind als erledigt übernommen", erledigt);
        return erledigt;
    }

    private async Task<OdooSchreibZugang.SchreibVerbindung?> SchreibVerbindungAsync(List<string> meldungen, int anzahl, CancellationToken ct)
    {
        try
        {
            return await schreibZugang.SchreibClientAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            // Klartext aus OdooSchreibRegeln (ausgeschaltet, Testdatenbank abgelaufen …)
            meldungen.Add($"{anzahl} zugeordnete(r) Eingang/Eingänge noch nicht in Odoo gebucht: {ex.Message}");
            return null;
        }
    }

    /// <returns>true, wenn die Zahlung in Odoo steht.</returns>
    private async Task<bool> BuchenAsync(Bankumsatz u, OdooSchreibZugang.SchreibVerbindung verbindung, string journal, CancellationToken ct)
    {
        // Erst festhalten, dann schreiben: Stürzt der Prozess mitten im Aufruf ab, bucht kein späterer Lauf noch einmal
        u.Status = UmsatzStatus.BuchungUnklar;
        u.Hinweis = $"Buchung an Rechnung {u.Rechnung} in Odoo begonnen — Ergebnis steht noch aus.";
        await db.SaveChangesAsync(ct);

        BuchungsErgebnis ergebnis;
        try
        {
            ergebnis = await ZahlungsBucher.BuchenAsync(verbindung.Odoo, u.Rechnung!, u.Betrag, u.Valuta ?? u.Buchungstag, journal,
                $"{u.Zahler}: {u.Verwendungszweck}".Trim(' ', ':'));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TimeoutException or InvalidOperationException)
        {
            // Fehler vor dem eigentlichen Buchen (Anmeldung, Suchen der Rechnung): In Odoo ist nichts entstanden
            log.LogWarning("Zahlung zu Rechnung {Rechnung}: Odoo nicht erreichbar ({Art})", u.Rechnung,
                ex is OdooFehlerException o ? o.Art : ex.GetType().Name);
            u.Status = UmsatzStatus.Zugeordnet;
            u.Hinweis = "Odoo war nicht erreichbar oder hat die Anfrage abgelehnt — es wurde nichts gebucht, der nächste Lauf versucht es erneut.";
            await db.SaveChangesAsync(CancellationToken.None);
            return false;
        }

        // Offene Rechnungen kommen aus der echten Datenbank, gebucht wird im Probebetrieb in die Kopie: Eine
        // Rechnung, die jünger ist als die Kopie, gibt es dort nicht. Das ist kein Fehler der Zuordnung —
        // der Hinweis sagt es so (MP 27.11.2026: „Mich wundert, warum du … nicht zuordnen kannst“).
        u.Hinweis = VorgangsHilfen.Kuerzen(ergebnis.RechnungFehlt && verbindung.Ziel == OdooSchreibZiel.Test
            ? $"Richtig zugeordnet (Rechnung {u.Rechnung}, Betrag stimmt), aber nicht gebucht: Die Odoo-Testdatenbank kennt diese " +
              "Rechnung nicht — ihre Kopie ist älter als die Rechnung. Zum Ausprobieren eine ältere Rechnung nehmen oder die " +
              "Testdatenbank neu aus der echten kopieren."
            : ergebnis.Meldung, 500);
        if (ergebnis.Gebucht)
        {
            u.Status = UmsatzStatus.Gebucht;
            u.GebuchtAm = DateTime.UtcNow;
            u.GebuchtZiel = verbindung.Ziel;
            u.GebuchtIn = VorgangsHilfen.Kuerzen(verbindung.Kennung, 300);
            u.OdooZahlungId = ergebnis.ZahlungId;
        }
        else if (!ergebnis.Unklar)
        {
            // Odoo hat vor dem Schreiben abgelehnt (schon bezahlt, anderer Betrag …) — ein Mensch entscheidet
            u.Status = UmsatzStatus.Klaerung;
            u.Automatisch = false;
        }
        // Das Ergebnis muss gespeichert werden, auch wenn der Aufrufer inzwischen abgebrochen hat
        await db.SaveChangesAsync(CancellationToken.None);
        if (ergebnis.Gebucht)
            log.LogInformation("Zahlung zu Rechnung {Rechnung} in Odoo registriert (Ziel {Ziel})", u.Rechnung, verbindung.Ziel);
        return ergebnis.Gebucht;
    }

    // --- Handgriffe aus der Klärungsliste --------------------------------------------------

    /// <summary>Eingang von Hand einer offenen Rechnung zuordnen und, wenn das Schreiben eingeschaltet ist, sofort buchen.</summary>
    /// <returns>Fehlertext oder null; <paramref name="meldung"/> beschreibt das Ergebnis.</returns>
    public async Task<(bool Ok, string Meldung)> ZuordnenAsync(int id, string rechnung, int? mitarbeiterId, CancellationToken ct)
    {
        if (!await Sperre.WaitAsync(TimeSpan.FromSeconds(5), ct))
            return (false, "Ein Lauf ist gerade aktiv — bitte gleich noch einmal versuchen.");
        try
        {
            var u = await db.Bankumsaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (u is null)
                return (false, "Den Eingang gibt es nicht mehr.");
            if (u.Status is not (UmsatzStatus.Klaerung or UmsatzStatus.Zugeordnet))
                return (false, "Der Eingang ist schon gebucht, ignoriert oder in einer unklaren Buchung — bitte zuerst zurücksetzen.");
            var (rechnungen, hinweis) = await RechnungenAsync(ct);
            if (rechnungen is null)
                return (false, hinweis ?? "Odoo ist nicht erreichbar.");
            var r = rechnungen.FirstOrDefault(x => x.Nummer.Equals(rechnung.Trim(), StringComparison.OrdinalIgnoreCase));
            if (r is null)
                return (false, $"Die Rechnung {rechnung.Trim()} ist in Odoo nicht (mehr) offen.");
            if (r.Offen < u.Betrag)
                return (false, $"An der Rechnung {r.Nummer} sind nur {r.Offen.ToString("N2", Deutsch)} € offen — der Eingang ist höher. Bitte in Odoo von Hand buchen und den Eingang hier ignorieren.");

            var kunden = await KundenAsync([r], ct);
            u.Status = UmsatzStatus.Zugeordnet;
            u.Automatisch = false;
            u.Rechnung = r.Nummer;
            u.RechnungKunde = r.Kunde is { } name ? VorgangsHilfen.Kuerzen(name, 200) : null;
            u.KundeId = r.FirmaId is { } f && kunden.TryGetValue(f, out var k) ? k : null;
            u.ZugeordnetAm = DateTime.UtcNow;
            u.ZugeordnetVonId = mitarbeiterId;
            u.Hinweis = r.Offen == u.Betrag ? "Von Hand zugeordnet." : $"Von Hand zugeordnet — Teilzahlung, an der Rechnung bleiben {(r.Offen - u.Betrag).ToString("N2", Deutsch)} € offen.";
            await db.SaveChangesAsync(ct);

            var meldungen = new List<string>();
            var verbindung = await SchreibVerbindungAsync(meldungen, 1, ct);
            if (verbindung is null)
                return (true, $"Zugeordnet. {meldungen[0]}");
            var e = await EinstellungenAsync(ct);
            await BuchenAsync(u, verbindung, e.Journal, ct);
            return (u.Status == UmsatzStatus.Gebucht, u.Hinweis ?? "");
        }
        finally
        {
            Sperre.Release();
        }
    }

    public async Task<string?> IgnorierenAsync(int id, string? grund, int? mitarbeiterId, CancellationToken ct)
    {
        var u = await db.Bankumsaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null)
            return "Den Eingang gibt es nicht mehr.";
        if (u.Status is not (UmsatzStatus.Klaerung or UmsatzStatus.Zugeordnet))
            return "Nur Eingänge in der Klärung oder noch nicht gebuchte Zuordnungen lassen sich ignorieren.";
        u.Status = UmsatzStatus.Ignoriert;
        u.Automatisch = false;
        u.ZugeordnetVonId = mitarbeiterId;
        u.ZugeordnetAm = DateTime.UtcNow;
        u.Hinweis = VorgangsHilfen.Kuerzen(string.IsNullOrWhiteSpace(grund) ? "Von Hand ignoriert." : $"Ignoriert: {grund.Trim()}", 500);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// „Diesen Zahler immer ausblenden“ (MP 27.11.2026, Beispiel Krankenkasse): legt die Regel an
    /// und wendet sie gleich auf alles an, was von diesem Zahler in der Klärung liegt oder schon
    /// ausgeblendet ist — dort wird auch der Verwendungszweck entfernt. Regeln in <see cref="ZahlerRegeln"/>.
    /// </summary>
    public async Task<(bool Ok, string Meldung)> ZahlerAusblendenAsync(int id, int? mitarbeiterId, CancellationToken ct)
    {
        if (!await Sperre.WaitAsync(TimeSpan.FromSeconds(5), ct))
            return (false, "Ein Lauf ist gerade aktiv — bitte gleich noch einmal versuchen.");
        try
        {
            var u = await db.Bankumsaetze.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (u is null)
                return (false, "Den Eingang gibt es nicht mehr.");
            if (u.Status is not (UmsatzStatus.Klaerung or UmsatzStatus.Ignoriert))
                return (false, "Eine Regel lässt sich nur aus der Klärung oder aus einem ausgeblendeten Eingang anlegen.");
            var schluessel = ZahlerRegeln.Schluessel(u.Zahler);
            // Derselbe Zahler in anderer Schreibweise der Bank: am Schlüssel vergleichen, nicht am Text
            var gleiche = (await db.Bankumsaetze.Where(x => x.Zahler != null).ToListAsync(ct))
                .Where(x => ZahlerRegeln.Schluessel(x.Zahler) == schluessel).ToList();
            var mitRechnung = gleiche.Count(x => x.Status is UmsatzStatus.Zugeordnet or UmsatzStatus.Gebucht or UmsatzStatus.BuchungUnklar);
            if (ZahlerRegeln.AnlegenFehler(u.Zahler, mitRechnung) is { } fehler)
                return (false, fehler);

            var name = VorgangsHilfen.Kuerzen(u.Zahler!.Trim(), 200);
            if (!await db.AusgeblendeteZahler.AnyAsync(z => z.Schluessel == schluessel, ct))
                db.AusgeblendeteZahler.Add(new AusgeblendeterZahler
                {
                    Schluessel = schluessel, Name = name, ErstelltAm = DateTime.UtcNow, ErstelltVonId = mitarbeiterId,
                });
            var betroffen = gleiche.Where(x => x.Status is UmsatzStatus.Klaerung or UmsatzStatus.Ignoriert).ToList();
            foreach (var x in betroffen)
            {
                x.Status = UmsatzStatus.Ignoriert;
                x.Automatisch = false;
                x.Verwendungszweck = ZahlerRegeln.OhneVerwendungszweck;
                x.Hinweis = ZahlerRegeln.HinweisRegel;
                x.Rechnung = null;
                x.RechnungKunde = null;
                x.KundeId = null;
                x.ZugeordnetVonId = mitarbeiterId;
                x.ZugeordnetAm = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
            log.LogInformation("Zahler-Regel angelegt (Mitarbeiter {Mitarbeiter}), {Anzahl} vorhandene Eingänge ausgeblendet", mitarbeiterId, betroffen.Count);
            return (true, $"„{name}“ wird ab jetzt immer ausgeblendet. {betroffen.Count} vorhandene(r) Eingang/Eingänge ausgeblendet, " +
                          "der Verwendungszweck ist dort entfernt.");
        }
        finally
        {
            Sperre.Release();
        }
    }

    /// <summary>Regel wieder entfernen: Neue Eingänge dieses Zahlers kommen wieder in die Klärung. Schon Ausgeblendetes bleibt, wie es ist.</summary>
    public async Task<string?> ZahlerRegelEntfernenAsync(int regelId, CancellationToken ct)
    {
        var regel = await db.AusgeblendeteZahler.FirstOrDefaultAsync(z => z.Id == regelId, ct);
        if (regel is null)
            return "Die Regel gibt es nicht mehr.";
        db.AusgeblendeteZahler.Remove(regel);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Zurück in die Klärung: ignorierte Eingänge, unklare Buchungen (nach dem Blick in Odoo) und
    /// Buchungen, die nur in der Odoo-Testdatenbank stehen. Produktiv Gebuchtes bleibt gebucht.
    /// </summary>
    public async Task<string?> ZuruecksetzenAsync(int id, CancellationToken ct)
    {
        var u = await db.Bankumsaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null)
            return "Den Eingang gibt es nicht mehr.";
        var erlaubt = u.Status is UmsatzStatus.Ignoriert or UmsatzStatus.BuchungUnklar or UmsatzStatus.Zugeordnet
                      || (u.Status == UmsatzStatus.Gebucht && u.GebuchtZiel == OdooSchreibZiel.Test)
                      || NichtSelbstGebucht(u);
        if (!erlaubt)
            return "In der Produktiv-Datenbank gebuchte Zahlungen lassen sich hier nicht zurücksetzen — bitte in Odoo stornieren.";
        u.Status = UmsatzStatus.Klaerung;
        u.Automatisch = false;
        u.GebuchtAm = null;
        u.GebuchtZiel = null;
        u.GebuchtIn = null;
        u.OdooZahlungId = null;
        u.Hinweis = "Von Hand zurück in die Klärung gelegt.";
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Unklare Buchung nach dem Blick in Odoo: Die Zahlung steht dort — als gebucht festhalten.</summary>
    public async Task<string?> AlsGebuchtAsync(int id, int? mitarbeiterId, CancellationToken ct)
    {
        var u = await db.Bankumsaetze.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null)
            return "Den Eingang gibt es nicht mehr.";
        if (u.Status is not (UmsatzStatus.BuchungUnklar or UmsatzStatus.Klaerung or UmsatzStatus.Zugeordnet))
            return "Der Eingang ist schon gebucht oder ignoriert.";
        var stand = await schreibZugang.StandAsync(ct);
        u.Status = UmsatzStatus.Gebucht;
        u.GebuchtAm = DateTime.UtcNow;
        u.GebuchtZiel = stand.Ziel == OdooSchreibZiel.Test ? OdooSchreibZiel.Test : OdooSchreibZiel.Produktiv;
        u.ZugeordnetVonId = mitarbeiterId;
        u.Hinweis = "Von Hand als in Odoo gebucht festgehalten.";
        await db.SaveChangesAsync(ct);
        return null;
    }

    // --- Meldungen -----------------------------------------------------------------------

    private async Task LaufMeldenAsync(Einstellungen e, ZahlungsLauf lauf, CancellationToken ct)
    {
        var empfaenger = BerichtsRegeln.Empfaenger(e.Empfaenger, e.ErlaubteDomaenen);
        if (empfaenger.Count == 0)
            return;
        var klaerung = await db.Bankumsaetze.AsNoTracking()
            .Where(u => u.Status == UmsatzStatus.Klaerung || u.Status == UmsatzStatus.BuchungUnklar)
            .OrderBy(u => u.Buchungstag).Take(50).ToListAsync(ct);
        var text = $"""
            Kontoauszug eingelesen ({DateTime.Now:dd.MM.yyyy HH:mm})

            {lauf.NeueEingaenge} neue Zahlungseingänge aus {lauf.Dateien} Datei(en), {lauf.Gebucht} in Odoo gebucht{(lauf.SchonBezahlt > 0 ? $", {lauf.SchonBezahlt} waren in Odoo schon bezahlt" : "")}.
            {lauf.Doppelt} schon bekannte Buchungen übersprungen, {lauf.Abgaenge} Abgänge nicht übernommen.

            Zur Klärung: {klaerung.Count}
            {(klaerung.Count == 0 ? "- nichts" : string.Join("\n", klaerung.Select(u =>
                $"- {u.Buchungstag:dd.MM.yyyy} · {u.Betrag.ToString("N2", Deutsch)} {u.Waehrung} · {u.Zahler ?? "(ohne Namen)"} · {u.Hinweis}")))}
            {(lauf.Meldungen.Count == 0 ? "" : "\nHinweise:\n" + string.Join("\n", lauf.Meldungen.Select(m => $"- {m}")))}

            Einzelheiten in der Kundenzentrale unter „Zahlungen“.
            """;
        try
        {
            await mail.SendenAsync(empfaenger,
                $"Kontoauszug: {lauf.NeueEingaenge} Eingänge, {lauf.Gebucht} gebucht, {klaerung.Count} zur Klärung", text, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Meldung zum Kontoauszug konnte nicht gesendet werden");
        }
    }

    /// <summary>Wochenübersicht der ausstehenden Zahlungen; <paramref name="erzwingen"/> sendet sofort.</summary>
    /// <returns>Leer = gesendet; sonst der Grund, warum nichts gesendet wurde.</returns>
    public async Task<string?> WochenberichtAsync(bool erzwingen, CancellationToken ct)
    {
        var e = await EinstellungenAsync(ct);
        var heute = Heute;
        var letzter = await db.Einstellungen.FirstOrDefaultAsync(x => x.Schluessel == EinstellungsSchluessel.ZahlungenLetzterBericht, ct);
        if (!erzwingen && !BerichtsRegeln.Faellig(e.BerichtTag, letzter?.Wert, heute))
            return "Heute nicht fällig.";
        var empfaenger = BerichtsRegeln.Empfaenger(e.Empfaenger, e.ErlaubteDomaenen);
        if (empfaenger.Count == 0)
            return "Kein zulässiger Empfänger eingetragen (Administration → Kontoauszüge).";
        var liste = await OffenePostenAsync(ct);
        if (liste.Hinweis is not null && liste.Posten.Count == 0)
            return liste.Hinweis;

        var ueberfaellig = liste.Posten.Where(p => p.TageUeberfaellig is not null).ToList();
        var klaerung = await db.Bankumsaetze.AsNoTracking()
            .CountAsync(u => u.Status == UmsatzStatus.Klaerung || u.Status == UmsatzStatus.BuchungUnklar, ct);
        var text = $"""
            Ausstehende Zahlungen ({heute:dd.MM.yyyy})

            Überfällig: {ueberfaellig.Count} Rechnungen, zusammen {liste.SummeUeberfaellig.ToString("N2", Deutsch)} €
            {(ueberfaellig.Count == 0 ? "- keine" : string.Join("\n", ueberfaellig.Select(p =>
                $"- {p.Nummer} · {p.Kunde} · fällig {p.Faellig:dd.MM.yyyy} (seit {p.TageUeberfaellig} Tagen) · offen {p.Offen.ToString("N2", Deutsch)} {p.Waehrung}")))}

            Insgesamt offen: {liste.Posten.Count} Rechnungen, {liste.SummeOffen.ToString("N2", Deutsch)} €.
            Zahlungseingänge in der Klärung: {klaerung}.
            Einzelheiten in der Kundenzentrale unter „Zahlungen“.
            """;
        try
        {
            await mail.SendenAsync(empfaenger, $"Ausstehende Zahlungen: {ueberfaellig.Count} überfällig, {klaerung} Eingänge zur Klärung", text, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Wochenübersicht ausstehender Zahlungen konnte nicht gesendet werden");
            return "Versand fehlgeschlagen — Einzelheiten stehen im Server-Log.";
        }
        if (letzter is null)
            db.Einstellungen.Add(letzter = new Einstellung
            {
                Schluessel = EinstellungsSchluessel.ZahlungenLetzterBericht,
                Beschreibung = "Datum der letzten Übersicht ausstehender Zahlungen (automatisch).",
            });
        letzter.Wert = heute.ToString("yyyy-MM-dd");
        await db.SaveChangesAsync(ct);
        return null;
    }

    private async Task LetztenLaufSetzenAsync(string wert, CancellationToken ct)
    {
        var eintrag = await db.Einstellungen.FirstOrDefaultAsync(x => x.Schluessel == EinstellungsSchluessel.ZahlungenLetzterLauf, ct);
        if (eintrag is null)
            db.Einstellungen.Add(eintrag = new Einstellung
            {
                Schluessel = EinstellungsSchluessel.ZahlungenLetzterLauf,
                Beschreibung = "Letzter eingelesener Kontoauszug (automatisch).",
            });
        eintrag.Wert = VorgangsHilfen.Kuerzen(wert, 1000);
        await db.SaveChangesAsync(ct);
    }

    // --- Odoo (lesend, Produktiv-Anbindung) -------------------------------------------------

    internal async Task<(List<OffeneRechnung>? Rechnungen, string? Hinweis)> RechnungenAsync(CancellationToken ct)
    {
        try
        {
            var (odoo, _) = await OdooImportDienst.VerbindenAsync(scopeFactory, konfiguration);
            return (await OffenePosten.LadenAsync(odoo).WaitAsync(LeseWartezeit, ct), null);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("Odoo-Zugangsdaten unvollständig"))
        {
            return (null, "Odoo ist nicht eingerichtet (Administration → Odoo-Anbindung).");
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TimeoutException or TaskCanceledException
                                   && !ct.IsCancellationRequested)
        {
            log.LogWarning("Offene Posten: Odoo nicht erreichbar ({Art})", ex is OdooFehlerException o ? o.Art : ex.GetType().Name);
            return (null, ex is TimeoutException or TaskCanceledException
                ? "Odoo antwortet nicht (Zeitüberschreitung)."
                : "Odoo ist gerade nicht erreichbar.");
        }
    }

    /// <summary>
    /// Tag der letzten Mahnung je offener Rechnung; <c>null</c>, wenn sich der Mahnstatus gerade
    /// nicht lesen lässt — dann zählt für die Warnung in der Akte nur der Verzug.
    /// </summary>
    internal async Task<Dictionary<string, DateOnly>?> MahnungenAsync(CancellationToken ct)
    {
        try
        {
            var (odoo, _) = await OdooImportDienst.VerbindenAsync(scopeFactory, konfiguration);
            return await OffenePosten.MahnungenLadenAsync(odoo).WaitAsync(LeseWartezeit, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TimeoutException or TaskCanceledException
                                   && !ct.IsCancellationRequested)
        {
            log.LogWarning("Mahnstatus: aus Odoo nicht lesbar ({Art})", ex is OdooFehlerException o ? o.Art : ex.GetType().Name);
            return null;
        }
    }

    internal Task<Dictionary<int, int>> KundenAsync(IReadOnlyCollection<OffeneRechnung> rechnungen, CancellationToken ct) =>
        KundenAsync(rechnungen.Select(r => r.FirmaId).OfType<int>().Distinct().ToList(), ct);

    /// <summary>Odoo-Nummer der Firma → Kunde in der Kundenzentrale.</summary>
    private async Task<Dictionary<int, int>> KundenAsync(List<int> firmen, CancellationToken ct)
    {
        return (await db.Kunden.AsNoTracking()
                .Where(k => k.OdooId != null && firmen.Contains(k.OdooId.Value))
                .Select(k => new { OdooId = k.OdooId!.Value, k.Id })
                .ToListAsync(ct))
            .GroupBy(k => k.OdooId).ToDictionary(g => g.Key, g => g.First().Id);
    }
}

/// <summary>
/// Takt der Kontoauszüge: alle zwei Minuten nach neuen Dateien sehen (ein Blick ins Verzeichnis,
/// kein Odoo-Aufruf); stündlich liegengebliebene Buchungen nachholen und die Wochenübersicht senden.
/// </summary>
public class ZahlungsHintergrund(IServiceScopeFactory scopeFactory, ILogger<ZahlungsHintergrund> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        for (var runde = 0; !stoppingToken.IsCancellationRequested; runde++)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var dienst = scope.ServiceProvider.GetRequiredService<ZahlungsDienst>();
                var stuendlich = runde % 30 == 0;
                var verzeichnis = (await dienst.EinstellungenAsync(stoppingToken)).Verzeichnis;
                if (stuendlich || ZahlungsDienst.Wartend(verzeichnis).Count > 0)
                    await dienst.EinlesenAsync(stoppingToken);
                if (stuendlich && await dienst.WochenberichtAsync(erzwingen: false, stoppingToken) is null)
                    log.LogInformation("Wochenübersicht ausstehender Zahlungen gesendet");
                // Zahlungslage für die Warnung in der Kundenakte: stündlich, nach dem Buchen der Eingänge
                if (stuendlich)
                {
                    var (ok, meldung) = await scope.ServiceProvider.GetRequiredService<ZahlungslageDienst>().AbgleichenAsync(stoppingToken);
                    if (!ok)
                        log.LogWarning("Zahlungslage nicht abgeglichen: {Meldung}", meldung);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Takt Kontoauszüge fehlgeschlagen");
            }
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }
}
