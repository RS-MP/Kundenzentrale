using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Contracts;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vorgaenge;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Unterschriebener Vertrag kommt per E-Mail zurück (MP 27.11.2026): Das Outlook-Add-in schickt
/// den PDF-Anhang, dieser Dienst legt ihn in der Vertragsablage ab, registriert ihn als neue
/// Version am gewählten Bestandteil, setzt „Unterzeichnet am“ und lässt danach die wartenden
/// Vorgangsschritte prüfen (<see cref="VertragsUnterschriftDienst"/>) — damit fällt auch die
/// Sperre am Kunden weg. Regeln in <see cref="UnterschriebeneFassung"/>.
///
/// Verträge von vor der Kundenzentrale (MP 27.11.2026, Einführung im laufenden Betrieb): Für sie
/// gibt es keinen Entwurf. Die unterschriebene Fassung wird dann als neues Dokument abgelegt —
/// in einer vorhandenen Vertragsakte des Kunden oder in einer neuen Akte.
///
/// Datenbank und Datei gehören zusammen: Die Datei wird erst geschrieben, wenn die Datenbank
/// alles annimmt, und bei einem Fehler vor dem Commit wieder entfernt.
/// </summary>
public class VertragsEingangDienst(
    ErpDbContext db, VertragsUnterschriftDienst unterschrift, NummernkreisDienst nummernkreis, ILogger<VertragsEingangDienst> log)
{
    private const int MaxJeKunde = 20;

    /// <summary>Notiz an einer Akte, die aus dem Add-in entstanden ist — Laufzeiten kennt die Mail nicht.</summary>
    public const string NotizNeueAkte =
        "Aus einer E-Mail angelegt (unterschriebener Vertrag von vor der Kundenzentrale) — Laufzeit und Kündigungsfrist bitte nachpflegen.";

    public sealed record Offen(int BestandteilId, int VertragId, string Vertragsnummer, string Titel, bool Wartet);

    public sealed record Akte(int VertragId, string Vertragsnummer, string? Bezeichnung, VertragsStatus Status, bool Wartet);

    /// <param name="BestandteilId">Neue Version an diesem Bestandteil — oder:</param>
    /// <param name="VertragId">neues Dokument in dieser Vertragsakte — oder:</param>
    /// <param name="NeueAkte">neue Vertragsakte. Für die beiden letzten gehören <paramref name="Typ"/> und <paramref name="Titel"/> dazu.</param>
    public sealed record Eingang(
        int KundeId, int? BestandteilId, DateOnly UnterzeichnetAm, string? Dateiname, byte[] Inhalt,
        string? Absender, string? Betreff, DateTimeOffset? Empfangen,
        int? VertragId = null, bool NeueAkte = false, BestandteilTyp? Typ = null, string? Titel = null);

    public sealed record Abgelegt(
        int VertragId, string Vertragsnummer, int Version, string Dateiname, int SchritteErledigt, string Titel, bool AkteNeu);

    /// <summary>
    /// Verträge, auf deren Unterschrift gewartet wird: Entwürfe und alles, woran ein offener
    /// Vorgangsschritt hängt — je Bestandteil, an dem sich die unterschriebene Fassung ablegen lässt.
    /// Zuerst die, auf die ein Vorgang wartet.
    /// </summary>
    public async Task<ILookup<int, Offen>> OffeneAsync(IReadOnlyCollection<int> kundeIds, CancellationToken ct)
    {
        if (kundeIds.Count == 0)
            return Array.Empty<Offen>().ToLookup(_ => 0);

        var wartend = await WartendAsync(kundeIds, ct);
        var vertraege = await db.Vertraege.AsNoTracking()
            .Include(v => v.Bestandteile).ThenInclude(b => b.Dokumente)
            .Where(v => v.KundeId != null && kundeIds.Contains(v.KundeId.Value)
                        && (v.Status == VertragsStatus.Entwurf || wartend.Contains(v.Id)))
            .OrderByDescending(v => v.Id)
            .AsSplitQuery()
            .ToListAsync(ct);

        return vertraege
            .Where(v => VertragsUnterschrift.LiegtVorSeit(v) is null)
            .SelectMany(v => v.Bestandteile
                .Where(b => UnterschriebeneFassung.BestandteilFehler(b) is null)
                .Select(b => (Kunde: v.KundeId!.Value, Eintrag: new Offen(b.Id, v.Id, v.Vertragsnummer, b.Titel, wartend.Contains(v.Id)))))
            .GroupBy(x => x.Kunde)
            .SelectMany(g => g.OrderByDescending(x => x.Eintrag.Wartet).Take(MaxJeKunde))
            .ToLookup(x => x.Kunde, x => x.Eintrag);
    }

    /// <summary>
    /// Alle Vertragsakten der Kunden — für Verträge von vor der Kundenzentrale, die als neues
    /// Dokument in eine vorhandene Akte gehören. Laufende zuerst, dann die jüngsten.
    /// </summary>
    public async Task<ILookup<int, Akte>> AktenAsync(IReadOnlyCollection<int> kundeIds, CancellationToken ct)
    {
        if (kundeIds.Count == 0)
            return Array.Empty<Akte>().ToLookup(_ => 0);

        var wartend = await WartendAsync(kundeIds, ct);
        var akten = await db.Vertraege.AsNoTracking()
            .Where(v => v.KundeId != null && kundeIds.Contains(v.KundeId.Value))
            .Select(v => new { Kunde = v.KundeId!.Value, v.Id, v.Vertragsnummer, v.Bezeichnung, v.Status })
            .ToListAsync(ct);
        return akten
            .GroupBy(a => a.Kunde)
            .SelectMany(g => g.OrderBy(a => Rang(a.Status)).ThenByDescending(a => a.Id).Take(MaxJeKunde))
            .ToLookup(a => a.Kunde, a => new Akte(a.Id, a.Vertragsnummer, a.Bezeichnung, a.Status, wartend.Contains(a.Id)));

        static int Rang(VertragsStatus status) => status switch
        {
            VertragsStatus.Aktiv => 0,
            VertragsStatus.Entwurf => 1,
            VertragsStatus.Gekuendigt => 2,
            _ => 3,
        };
    }

    /// <summary>Verträge, an denen ein offener Vorgangsschritt „Vertrag unterschrieben“ hängt.</summary>
    private async Task<HashSet<int>> WartendAsync(IReadOnlyCollection<int> kundeIds, CancellationToken ct) =>
        (await db.Aufgaben.AsNoTracking()
            .Where(a => a.VorgangId != null && a.AutoAbhaken == AutoAbhaken.VertragUnterschrieben && a.VertragId != null
                        && a.Status != AufgabenStatus.Erledigt && a.Status != AufgabenStatus.Entfallen
                        && kundeIds.Contains(a.Vorgang!.KundeId))
            .Select(a => a.VertragId!.Value).ToListAsync(ct))
        .ToHashSet();

    /// <returns>Fehlertext für den Mitarbeiter oder das Ergebnis.</returns>
    public async Task<(string? Fehler, Abgelegt? Ergebnis)> AblegenAsync(Eingang e, int mitarbeiterId, CancellationToken ct)
    {
        var (ziel, zielFehler) = UnterschriebeneFassung.ZielAus(e.BestandteilId, e.VertragId, e.NeueAkte);
        if (ziel is null)
            return (zielFehler, null);
        if (UnterschriebeneFassung.DateiFehler(e.Dateiname, e.Inhalt) is { } dateiFehler)
            return (dateiFehler, null);
        var pruefsumme = Convert.ToHexString(SHA256.HashData(e.Inhalt)).ToLowerInvariant();
        var heute = DateOnly.FromDateTime(Ortszeit.VonUtc(DateTime.UtcNow));

        // Was nach den Prüfungen feststeht: Kunde, Akte (fehlt nur bei „neue Akte“) und Bestandteil (fehlt bei neuem Dokument)
        Kunde kunde;
        Vertrag? vertrag = null;
        Vertragsbestandteil? bestandteil = null;
        Vertragsdokument? entwurf = null;
        DateOnly? erzeugtAm = null;
        var titel = "";

        if (ziel == UnterschriebeneFassung.Ziel.Bestandteil)
        {
            bestandteil = await db.Vertragsbestandteile
                .Include(b => b.Vertrag).ThenInclude(v => v!.Kunde)
                .Include(b => b.Dokumente)
                .FirstOrDefaultAsync(b => b.Id == e.BestandteilId, ct);
            // Der Vertrag muss zu dem Kunden gehören, dem die Mail zugeordnet wurde — sonst landete ein Anhang in einer fremden Akte
            if (bestandteil?.Vertrag is not { Kunde: { } eigner } eigene || eigene.KundeId != e.KundeId)
                return ("Der gewählte Vertrag gehört nicht zu diesem Kunden — bitte die Mail neu öffnen.", null);
            (kunde, vertrag, titel) = (eigner, eigene, bestandteil.Titel);
            if (UnterschriebeneFassung.BestandteilFehler(bestandteil) is { } bestandteilFehler)
                return (bestandteilFehler, null);
            if (UnterschriebeneFassung.DoppeltFehler(pruefsumme, bestandteil.Dokumente) is { } doppelt)
                return (doppelt, null);
            entwurf = bestandteil.Dokumente.OrderByDescending(d => d.Version).FirstOrDefault();
            erzeugtAm = bestandteil.Dokumente.Where(d => d.VorlagenVersionId is not null)
                .Select(d => (DateOnly?)DateOnly.FromDateTime(Ortszeit.VonUtc(d.ErstelltAm))).Min();
        }
        else
        {
            if (ziel == UnterschriebeneFassung.Ziel.NeuesDokument)
            {
                vertrag = await db.Vertraege.Include(v => v.Kunde).FirstOrDefaultAsync(v => v.Id == e.VertragId, ct);
                if (vertrag is not { Kunde: { } vertragsKunde } || vertrag.KundeId != e.KundeId)
                    return ("Die gewählte Vertragsakte gehört nicht zu diesem Kunden — bitte die Mail neu öffnen.", null);
                kunde = vertragsKunde;
            }
            else
            {
                var gefunden = await db.Kunden.FirstOrDefaultAsync(x => x.Id == e.KundeId, ct);
                if (gefunden is null)
                    return ("Der Kunde zu dieser Mail existiert nicht mehr — bitte die Mail neu öffnen.", null);
                kunde = gefunden;
            }

            if (UnterschriebeneFassung.NeuesDokumentFehler(e.Typ, e.Titel) is { } neuFehler)
                return (neuFehler, null);
            titel = UnterschriebeneFassung.TitelSauber(e.Titel);
            // Ohne Entwurf zum Vergleichen zählt der ganze Kunde: nichts doppelt, und nie unsere eigene Fassung als „unterschrieben“
            var gleiche = await db.Vertragsdokumente.AsNoTracking()
                .Where(d => d.Sha256 == pruefsumme && d.Vertragsbestandteil!.Vertrag!.KundeId == kunde.Id)
                .Select(d => new { d.Vertragsbestandteil!.Vertrag!.Vertragsnummer, AusVorlage = d.VorlagenVersionId != null })
                .ToListAsync(ct);
            if (UnterschriebeneFassung.BeimKundenBekanntFehler(gleiche.Select(g => (g.Vertragsnummer, g.AusVorlage))) is { } bekannt)
                return (bekannt, null);
        }

        if (UnterschriebeneFassung.DatumFehler(e.UnterzeichnetAm, heute, erzeugtAm) is { } datumFehler)
            return (datumFehler, null);

        var (ordner, ordnerFehler) = await ZielordnerAsync(entwurf, ct);
        if (ordner is null)
            return (ordnerFehler, null);

        string Name(int lauf) => bestandteil is not null
            ? UnterschriebeneFassung.Dateiname(entwurf?.DateinameOriginal, kunde.Kundennummer, lauf)
            : UnterschriebeneFassung.DateinameNeu(kunde.Kundennummer, titel, lauf);
        var name = Name(1);
        for (var lauf = 2; File.Exists(Path.Combine(ordner, name)); lauf++)
            name = Name(lauf);
        var pfad = Path.Combine(ordner, name);

        var version = bestandteil is null || bestandteil.Dokumente.Count == 0 ? 1 : bestandteil.Dokumente.Max(d => d.Version) + 1;
        var datumGesetzt = bestandteil?.UnterzeichnetAm is null;
        var akteNeu = vertrag is null;
        var dokumentNeu = bestandteil is null;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (vertrag is null)
        {
            // Nummer und Akte in derselben Transaktion: Bricht es danach ab, ist auch die Nummer nicht verbraucht
            vertrag = new Vertrag
            {
                Vertragsnummer = await nummernkreis.NaechsteNummerAsync("Vertrag", ct),
                KundeId = kunde.Id,
                // Der Vertrag ist unterschrieben, also läuft er. Laufzeiten kennt die Mail nicht — siehe Notiz
                Status = VertragsStatus.Aktiv,
                Beginn = e.UnterzeichnetAm,
                Notiz = NotizNeueAkte,
            };
            db.Vertraege.Add(vertrag);
            // Ein neuer Vertrag holt archivierte Kunden automatisch aus dem Archiv (wie beim Anlegen in der Kundenzentrale)
            if (kunde.ArchiviertAm is not null)
            {
                kunde.ArchiviertAm = null;
                db.Aktivitaeten.Add(Verlauf(kunde.Id, mitarbeiterId, null, "Aus dem Archiv geholt — neuer Vertrag angelegt", null));
            }
        }
        if (bestandteil is null)
        {
            bestandteil = new Vertragsbestandteil { Vertrag = vertrag, Typ = e.Typ!.Value, Titel = titel };
            db.Vertragsbestandteile.Add(bestandteil);
        }
        bestandteil.Dokumente.Add(new Vertragsdokument
        {
            Version = version, Dateipfad = pfad, DateinameOriginal = name,
            Sha256 = pruefsumme, ErstelltAm = DateTime.UtcNow, ErstelltVonId = mitarbeiterId,
        });
        // Ein schon eingetragener Tag bleibt stehen — den hat jemand bewusst gepflegt
        bestandteil.UnterzeichnetAm ??= e.UnterzeichnetAm;
        var tag = bestandteil.UnterzeichnetAm.Value;
        // Erst speichern: Der Verlaufseintrag verweist auf die Akte und braucht bei einer neuen deren Id
        await db.SaveChangesAsync(ct);

        db.Aktivitaeten.Add(Verlauf(kunde.Id, mitarbeiterId, vertrag.Id,
            akteNeu ? $"Vertragsakte {vertrag.Vertragsnummer} angelegt: unterschriebener Vertrag aus E-Mail abgelegt"
            : dokumentNeu ? $"Vertrag {vertrag.Vertragsnummer}: unterschriebener Vertrag aus E-Mail als neues Dokument abgelegt"
            : $"Vertrag {vertrag.Vertragsnummer}: unterschriebene Fassung aus E-Mail abgelegt (Version {version})",
            $"{(dokumentNeu ? $"{Dokumentarten.Name(bestandteil.Typ)} „{titel}“" : titel)}: „{name}“, unterzeichnet am {tag:dd.MM.yyyy}"
            + (datumGesetzt ? "" : " (der Tag stand schon in der Vertragsakte)") + ".\n"
            + $"Aus der E-Mail von {UnterschriebeneFassung.Kurz(e.Absender, 320)}"
            + (e.Empfangen is { } wann ? $" vom {Ortszeit.VonUtc(wann.UtcDateTime):dd.MM.yyyy HH:mm}" : "")
            + $", Betreff „{UnterschriebeneFassung.Kurz(e.Betreff, 300)}“, Anhang „{UnterschriebeneFassung.Kurz(e.Dateiname, 200)}“."));
        await db.SaveChangesAsync(ct);

        try
        {
            // CreateNew: Eine in der Zwischenzeit entstandene Datei gleichen Namens wird nie überschrieben
            await using (var datei = new FileStream(pfad, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await datei.WriteAsync(e.Inhalt, ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(pfad)) File.Delete(pfad); } catch (IOException) { }
            log.LogWarning(ex, "Unterschriebener Vertrag {Vertrag}: Datei ließ sich nicht in der Vertragsablage ablegen", vertrag.Vertragsnummer);
            return ("Die Datei ließ sich nicht in der Vertragsablage ablegen (Rechte des Dienstkontos oder Verzeichnis prüfen). Es wurde nichts gespeichert.", null);
        }
        catch
        {
            try { if (File.Exists(pfad)) File.Delete(pfad); } catch (IOException) { }
            throw;
        }

        log.LogInformation("Unterschriebener Vertrag {Vertrag} aus E-Mail abgelegt (Version {Version}, neue Akte: {AkteNeu}, neues Dokument: {DokumentNeu})",
            vertrag.Vertragsnummer, version, akteNeu, dokumentNeu);
        var erledigt = await unterschrift.AbhakenAsync(vertrag.Id, ct);
        return (null, new Abgelegt(vertrag.Id, vertrag.Vertragsnummer, version, name, erledigt, titel, akteNeu));
    }

    private static Aktivitaet Verlauf(int kundeId, int mitarbeiterId, int? vertragId, string betreff, string? inhalt) => new()
    {
        KundeId = kundeId, Typ = AktivitaetsTyp.Vertrag, Zeitpunkt = DateTime.UtcNow, MitarbeiterId = mitarbeiterId,
        Richtung = vertragId is null ? AktivitaetsRichtung.Intern : AktivitaetsRichtung.Eingehend,
        Betreff = betreff, Inhalt = inhalt,
        VerweisTyp = vertragId is null ? null : AktivitaetsVerweisTyp.Vertrag, VerweisId = vertragId,
    };

    /// <summary>
    /// Neben dem Entwurf, wenn er in der Vertragsablage liegt — sonst (und bei Verträgen von vor
    /// der Kundenzentrale immer) im Zielverzeichnis der Vertragserzeugung. Immer unterhalb der
    /// Vertragsablage; ein Pfad von außen kommt nie vor.
    /// </summary>
    private async Task<(string? Ordner, string? Fehler)> ZielordnerAsync(Vertragsdokument? entwurf, CancellationToken ct)
    {
        var werte = await db.Einstellungen.AsNoTracking()
            .Where(x => x.Schluessel == EinstellungsSchluessel.VertragsablageVerzeichnis
                        || x.Schluessel == EinstellungsSchluessel.VertragserzeugungZielverzeichnis)
            .ToDictionaryAsync(x => x.Schluessel, x => x.Wert, ct);
        var basis = werte.GetValueOrDefault(EinstellungsSchluessel.VertragsablageVerzeichnis, "").Trim();
        if (basis.Length == 0)
            return (null, "Das Verzeichnis der Vertragsablage ist nicht konfiguriert (Administration → Verzeichnisse).");
        var basisVoll = Path.GetFullPath(basis).TrimEnd(Path.DirectorySeparatorChar);
        bool Darunter(string pfad) =>
            pfad.Equals(basisVoll, StringComparison.OrdinalIgnoreCase)
            || pfad.StartsWith(basisVoll + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        if (entwurf is not null && Path.GetDirectoryName(Path.GetFullPath(entwurf.Dateipfad)) is { } neben
            && Darunter(neben) && Directory.Exists(neben))
            return (neben, null);

        var ziel = werte.GetValueOrDefault(EinstellungsSchluessel.VertragserzeugungZielverzeichnis, "").Trim();
        if (ziel.Length > 0 && Path.GetFullPath(ziel).TrimEnd(Path.DirectorySeparatorChar) is { } zielVoll
            && Darunter(zielVoll) && Directory.Exists(zielVoll))
            return (zielVoll, null);
        return (null, "Es gibt kein erreichbares Verzeichnis in der Vertragsablage für die Datei (Administration → Verzeichnisse).");
    }
}
