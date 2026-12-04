using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Contracts;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Solange ein erzeugter Vertrag Entwurf ist (Entscheidungen MP 03.12.2026): „Neu erzeugen“ —
/// dasselbe Dokument noch einmal, als nächste Fassung in derselben Akte und mit derselben
/// Vertragsnummer — und „Verwerfen“, wenn der Vertrag ganz weg soll. Regeln: <see cref="VertragsEntwurf"/>.
/// </summary>
public partial class VertraegeController
{
    private static VertragsEntwurf.Lage LageVon(Vertrag vertrag, int? ich, bool admin)
    {
        var dokumente = vertrag.Bestandteile.SelectMany(b => b.Dokumente).ToList();
        return new VertragsEntwurf.Lage(vertrag.Status,
            vertrag.Bestandteile.Any(b => b.UnterzeichnetAm is not null),
            dokumente.Count(d => d.VorlagenVersionId is not null), dokumente.Count,
            ich is not null && dokumente.Any(d => d.ErstelltVonId == ich), admin);
    }

    private async Task<bool> IstAdminAsync(CancellationToken ct) => (await AktuelleRollen(ct)).HasFlag(MitarbeiterRolle.Admin);

    /// <summary>
    /// Für die Knöpfe an den Entwürfen eines Kunden (oder an einem Vertrag): was der Angemeldete
    /// darf, und wenn nicht, warum. Verträge, die kein Entwurf mehr sind, kommen nicht vor.
    /// </summary>
    [HttpGet("entwurf-rechte")]
    public async Task<ActionResult<List<VertragEntwurfRechte>>> EntwurfRechte(
        [FromQuery] int? kundeId, [FromQuery] int? vertragId, CancellationToken ct)
    {
        if (kundeId is null && vertragId is null)
            return BadRequest("Kunde oder Vertrag angeben.");
        var vertraege = await db.Vertraege.AsNoTracking()
            .Where(v => v.Status == VertragsStatus.Entwurf
                        && (kundeId == null || v.KundeId == kundeId) && (vertragId == null || v.Id == vertragId))
            .Include(v => v.Bestandteile).ThenInclude(b => b.Dokumente)
            .ToListAsync(ct);
        var ich = await AktuellerMitarbeiterId(ct);
        var admin = await IstAdminAsync(ct);
        return Ok(vertraege.Select(v =>
        {
            var lage = LageVon(v, ich, admin);
            var neu = VertragsEntwurf.NeuErzeugenSperre(lage);
            var weg = VertragsEntwurf.VerwerfenSperre(lage);
            var fassung = v.Bestandteile.SelectMany(b => b.Dokumente).Where(d => d.VorlagenVersionId is not null)
                .Select(d => d.Version).DefaultIfEmpty(0).Max();
            return new VertragEntwurfRechte(v.Id, neu is null, neu, weg is null, weg, fassung);
        }).ToList());
    }

    // --- Verwerfen ---------------------------------------------------------------------

    /// <summary>
    /// Verwirft einen nicht unterschriebenen Entwurf samt Anlagen. Die Akte verschwindet; im Verlauf
    /// bleibt eine Zeile mit Grund (und ob der Kunde den Entwurf schon bekommen hat). Die Dateien
    /// werden nicht gelöscht, sondern in den Unterordner „Verworfen“ verschoben. Die Vertragsnummer
    /// wird nicht neu vergeben.
    /// </summary>
    [HttpPost("{id:int}/verwerfen")]
    public async Task<ActionResult<VertragVerworfen>> Verwerfen(int id, VertragVerwerfen daten, CancellationToken ct)
    {
        var grund = (daten.Grund ?? "").Trim();
        if (grund.Length == 0)
            return BadRequest("Bitte einen Grund angeben — er steht im Verlauf des Kunden.");
        if (grund.Length > VertragsEntwurf.MaxGrund)
            return BadRequest($"Der Grund ist zu lang (höchstens {VertragsEntwurf.MaxGrund} Zeichen).");

        var vertrag = await db.Vertraege
            .Include(v => v.Bestandteile).ThenInclude(b => b.Dokumente)
            .FirstOrDefaultAsync(v => v.Id == id, ct);
        if (vertrag is null)
            return NotFound();
        if (vertrag.Bestandteile.Any(b => b.Vertraulich) && !await DarfVertraulicheAsync(ct))
            return KeinZugriffVertraulich();
        var lage = LageVon(vertrag, await AktuellerMitarbeiterId(ct), await IstAdminAsync(ct));
        if (VertragsEntwurf.VerwerfenSperre(lage) is { } sperre)
            return !lage.IstErsteller && !lage.IstAdmin && VertragsEntwurf.VerwerfenSperre(lage with { IstAdmin = true }) is null
                ? StatusCode(StatusCodes.Status403Forbidden, sperre)
                : BadRequest(sperre);

        var dokumente = vertrag.Bestandteile.SelectMany(b => b.Dokumente).ToList();
        var hinweise = new List<string>();

        // Hat der Kunde den Entwurf schon bekommen? Das muss nachvollziehbar bleiben (MP: verwerfen erlaubt, mit Vermerk)
        var marken = dokumente.Select(d => $";{d.Id};").ToList();
        var mails = (await db.Ausgangsmails.AsNoTracking()
                .Where(m => m.KundeId == vertrag.KundeId && m.VertragsdokumentIds != null && m.Status != AusgangsmailStatus.Verworfen)
                .Select(m => new { m.VertragsdokumentIds, m.Status, m.GesendetAm, m.AngelegtAm, m.An })
                .ToListAsync(ct))
            .Where(m => marken.Any(marke => m.VertragsdokumentIds!.Contains(marke, StringComparison.Ordinal)))
            .ToList();
        foreach (var mail in mails.Where(m => m.Status == AusgangsmailStatus.Gesendet).OrderBy(m => m.GesendetAm))
            hinweise.Add($"Der Entwurf wurde am {Ortszeit.VonUtc(mail.GesendetAm ?? mail.AngelegtAm):dd.MM.yyyy} an {mail.An} gesendet.");
        if (mails.Any(m => m.Status == AusgangsmailStatus.Entwurf))
            hinweise.Add("In Outlook liegt noch eine vorbereitete Mail mit diesem Dokument — sie enthält weiter das alte PDF und sollte dort gelöscht werden.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Einträge im Verlauf bleiben stehen (was war, soll man weiter lesen können) — nur der Verweis auf die Akte entfällt
        var verweise = await db.Aktivitaeten
            .Where(a => a.VerweisTyp == AktivitaetsVerweisTyp.Vertrag && a.VerweisId == id)
            .ToListAsync(ct);
        foreach (var eintrag in verweise)
            (eintrag.VerweisTyp, eintrag.VerweisId) = (null, null);

        // Anhänge dieses Vertrags lösen — sie bleiben erhalten und stehen wieder für sich
        foreach (var anhang in await db.Vertraege.Where(v => v.HauptvertragId == id).ToListAsync(ct))
        {
            anhang.HauptvertragId = null;
            await VerlaufAsync(anhang.KundeId,
                $"Vertrag {anhang.Vertragsnummer} vom Hauptvertrag {vertrag.Vertragsnummer} gelöst — Entwurf verworfen", null, anhang.Id, ct);
        }

        var teile = string.Join(", ", vertrag.Bestandteile.OrderBy(b => b.GehoertZuId is not null).Select(b => b.Titel));
        await VerlaufAsync(vertrag.KundeId,
            $"Vertragsentwurf {vertrag.Vertragsnummer} verworfen",
            $"Grund: {grund}\nDokumente: {teile}\n"
            + (hinweise.Count > 0 ? string.Join("\n", hinweise) + "\n" : "Der Entwurf war nach den Aufzeichnungen der Kundenzentrale nicht verschickt.\n")
            + "Die Dateien liegen im Unterordner „Verworfen“ der Ablage; die Vertragsnummer wird nicht neu vergeben.",
            null, ct);

        // Schritte, die auf die Unterschrift dieses Vertrags warten, verlieren nur die Zuordnung und bleiben offen
        await db.Aufgaben.Where(a => a.VertragId == vertrag.Id).ExecuteUpdateAsync(s => s.SetProperty(a => a.VertragId, (int?)null), ct);
        // Anlagen erst lösen, dann löschen — die Bestandteile verweisen aufeinander
        foreach (var bestandteil in vertrag.Bestandteile)
            bestandteil.GehoertZuId = null;
        await db.SaveChangesAsync(ct);

        try
        {
            db.ErlaubeVertragsdokumentLoeschung = true;
            db.Vertragsdokumente.RemoveRange(dokumente);
            db.Vertragsbestandteile.RemoveRange(vertrag.Bestandteile);
            db.Vertraege.Remove(vertrag);
            await db.SaveChangesAsync(ct);
        }
        finally
        {
            db.ErlaubeVertragsdokumentLoeschung = false;
        }
        await tx.CommitAsync(ct);

        // Erst jetzt die Dateien: Schlägt ein Verschieben fehl, liegt die Datei nur noch ungenutzt in der Ablage —
        // umgekehrt zeigte eine Akte auf Dateien, die es nicht mehr gibt. Verschoben wird nur innerhalb der Vertragsablage.
        var basis = await Einstellung(EinstellungsSchluessel.VertragsablageVerzeichnis, ct);
        var basisVoll = string.IsNullOrWhiteSpace(basis) ? null : Path.GetFullPath(basis);
        foreach (var pfad in dokumente.Select(d => d.Dateipfad)
                     .SelectMany(p => new[] { p, Path.ChangeExtension(p, ".docx") })
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var voll = Path.GetFullPath(pfad);
                if (basisVoll is null || !LiegtUnter(voll, basisVoll) || !System.IO.File.Exists(voll))
                    continue;
                var nummer = Dateinamen.Sicher(vertrag.Vertragsnummer, ersatz: $"vertrag-{id}");
                var ziel = VertragsEntwurf.VerworfenPfad(voll, nummer);
                var ordner = Path.GetDirectoryName(ziel)!;
                Directory.CreateDirectory(ordner);
                for (var n = 2; System.IO.File.Exists(ziel); n++)
                    ziel = Path.Combine(ordner, $"{nummer}_{Path.GetFileNameWithoutExtension(voll)}_{n}{Path.GetExtension(voll)}");
                System.IO.File.Move(voll, ziel);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                hinweise.Add($"Die Datei {Path.GetFileName(pfad)} ließ sich nicht nach „Verworfen“ verschieben und liegt noch in der Ablage.");
            }
        }
        return Ok(new VertragVerworfen(vertrag.Vertragsnummer, hinweise));
    }

    // --- Neu erzeugen ------------------------------------------------------------------

    /// <summary>Ein Bestandteil der Akte, der aus seiner Vorlage neu erzeugt wird.</summary>
    /// <param name="Bleibt">Fertiges PDF mit unveränderter Vorlage: keine neue Fassung (<see cref="VertragsEntwurf.BleibtWieEsIst"/>).</param>
    private sealed record NeuTeil(Vertragsbestandteil Bestandteil, Vorbereitung Vorbereitung, int NeueFassung, int BisherVorlagenVersion, bool Bleibt);

    private async Task<(Vertrag? Vertrag, List<NeuTeil>? Teile, ActionResult? Fehler)> NeuErzeugenVorbereitenAsync(
        int id, VertragNeuErzeugen daten, CancellationToken ct)
    {
        var vertrag = await db.Vertraege
            .Include(v => v.Bestandteile).ThenInclude(b => b.Dokumente).ThenInclude(d => d.VorlagenVersion)
            .FirstOrDefaultAsync(v => v.Id == id, ct);
        if (vertrag is null)
            return (null, null, NotFound());
        if (vertrag.KundeId is not { } kundeId)
            return (null, null, BadRequest("Neu erzeugen lassen sich nur Verträge eines Kunden."));
        if (vertrag.Bestandteile.Any(b => b.Vertraulich) && !await DarfVertraulicheAsync(ct))
            return (null, null, KeinZugriffVertraulich());
        if (VertragsEntwurf.NeuErzeugenSperre(LageVon(vertrag, await AktuellerMitarbeiterId(ct), await IstAdminAsync(ct))) is { } sperre)
            return (null, null, BadRequest(sperre));

        var heute = DateOnly.FromDateTime(DateTime.Today);
        var teile = new List<NeuTeil>();
        // Vertrag zuerst, dann seine Anlagen
        foreach (var bestandteil in vertrag.Bestandteile.OrderBy(b => b.GehoertZuId is not null).ThenBy(b => b.Id))
        {
            var letzte = bestandteil.Dokumente.Where(d => d.VorlagenVersion is not null).OrderByDescending(d => d.Version).FirstOrDefault();
            if (letzte is null)
                continue; // von Hand hinzugefügtes Dokument: bleibt, wie es ist
            // Neu erzeugt wird aus dem heute gültigen Stand der Vorlage — wie bei einem neuen Vertrag
            var gueltig = await db.VorlagenVersionen
                .Where(v => v.VorlageId == letzte.VorlagenVersion!.VorlageId && v.GueltigAb <= heute)
                .OrderByDescending(v => v.Nummer).Select(v => (int?)v.Id).FirstOrDefaultAsync(ct);
            if (gueltig is null)
                return (null, null, BadRequest($"Zur Vorlage von „{bestandteil.Titel}“ gibt es keine gültige Version mehr."));
            var (vorbereitung, fehler) = await VorbereitenAsync(
                new VertragAusVorlage(kundeId, gueltig.Value, daten.AboId, daten.AnsprechpartnerId, daten.AngebotsDatum), ct);
            if (fehler is not null)
                return (null, null, fehler);
            var bleibt = VertragsEntwurf.BleibtWieEsIst(vorbereitung!.Version.IstPdf, letzte.VorlagenVersion!.Id, gueltig.Value);
            var hoechste = bestandteil.Dokumente.Max(d => d.Version);
            teile.Add(new NeuTeil(bestandteil, vorbereitung, bleibt ? hoechste : hoechste + 1, letzte.VorlagenVersion.Nummer, bleibt));
        }
        if (teile.Count == 0)
            return (null, null, BadRequest("In dieser Akte gibt es kein Dokument aus einer Vorlage."));
        if (teile.All(t => t.Bleibt))
            return (null, null, BadRequest("An diesem Vertrag gibt es nichts neu zu erzeugen: Er besteht nur aus fertigen PDFs, "
                                           + "und deren Vorlagen sind unverändert. Die neue Fassung wäre dieselbe Datei."));
        // Was sich ändert, zuerst — danach richten sich Notiz, Verlauf und der Name der Hauptdatei
        return (vertrag, teile.OrderBy(t => t.Bleibt).ToList(), null);
    }

    /// <summary>Was „Neu erzeugen“ ergäbe — ohne etwas abzulegen.</summary>
    [HttpPost("{id:int}/neu-erzeugen/vorschau")]
    public async Task<ActionResult<VertragspaketVorschau>> NeuErzeugenVorschau(int id, VertragNeuErzeugen daten, CancellationToken ct)
    {
        var (vertrag, teile, fehler) = await NeuErzeugenVorbereitenAsync(id, daten, ct);
        if (fehler is not null)
            return fehler;
        var warnungen = teile!.SelectMany(t => t.Vorbereitung.Warnungen).Distinct().ToList();
        var zeilen = new List<VertragspaketTeil>();
        foreach (var t in teile!)
        {
            // Neu erzeugen nimmt den heutigen Stand der Vorlage — hat sie sich geändert, ändert sich mehr als der Fehler
            if (t.Vorbereitung.Version.Nummer != t.BisherVorlagenVersion)
                warnungen.Add($"„{t.Bestandteil.Titel}“: Die Vorlage hat inzwischen den Stand v{t.Vorbereitung.Version.Nummer} "
                              + $"(bisher v{t.BisherVorlagenVersion}) — es ändert sich mehr als die eingesetzten Werte.");
            var anlage = t.Bestandteil.GehoertZuId is not null ? " (Anlage)" : "";
            zeilen.Add(new VertragspaketTeil(t.Vorbereitung.Version.Id, t.Vorbereitung.VorlagenStand,
                t.Bleibt
                    ? $"bleibt, wie es ist{anlage} — keine neue Fassung, die Vorlage ist dieselbe"
                    : $"Fassung {t.NeueFassung} in {vertrag!.Vertragsnummer}{anlage} — die bisherige bleibt in der Akte",
                t.Vorbereitung.Version.IstPdf, await OffenePlatzhalterAsync(t.Vorbereitung, ct),
                MailAnhangName.Fuer(t.Bestandteil.Titel, "Vertrag.pdf")));
        }
        return Ok(new VertragspaketVorschau(VorschauWerte(teile[0].Vorbereitung), warnungen, zeilen));
    }

    /// <summary>
    /// Erzeugt die Dokumente eines Entwurfs neu: nächste Fassung je Dokument, dieselbe Akte, dieselbe
    /// Vertragsnummer. Die bisherigen Fassungen bleiben in der Akte (Dokumente sind unveränderlich);
    /// die Mail-Auswahl nimmt von selbst die neueste.
    /// </summary>
    [HttpPost("{id:int}/neu-erzeugen")]
    public async Task<ActionResult<VertragspaketErgebnis>> NeuErzeugen(int id, VertragNeuErzeugen daten, CancellationToken ct)
    {
        var (vertrag, teile, fehler) = await NeuErzeugenVorbereitenAsync(id, daten, ct);
        if (fehler is not null)
            return fehler;
        var kunde = teile![0].Vorbereitung.Kunde;
        var dateiBasis = Dateinamen.Sicher(kunde.Kundennummer, ersatz: $"kunde-{kunde.Id}");
        var vergeben = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dateien = new List<(string Pfad, byte[] Inhalt)>();
        var offene = new List<string>();
        var anlagen = new List<string>();
        string? hauptDatei = null;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        foreach (var t in teile.Where(t => !t.Bleibt))
        {
            var (dokument, dokumentFehler) = await DokumentErzeugenAsync(t.Vorbereitung, vertrag!.Vertragsnummer, daten.AboId, ct);
            if (dokument is null)
                return BadRequest(dokumentFehler);
            var zielPfad = Path.Combine(t.Vorbereitung.ZielVoll, dateiBasis + ".pdf");
            for (var n = 1; vergeben.Contains(zielPfad) || System.IO.File.Exists(zielPfad)
                 || System.IO.File.Exists(Path.ChangeExtension(zielPfad, ".docx")); n++)
                zielPfad = Path.Combine(t.Vorbereitung.ZielVoll, $"{dateiBasis}-{n}.pdf");
            vergeben.Add(zielPfad);
            dateien.Add((zielPfad, dokument.Pdf));
            if (dokument.Docx is not null)
                dateien.Add((Path.ChangeExtension(zielPfad, ".docx"), dokument.Docx));

            db.Vertragsdokumente.Add(new Vertragsdokument
            {
                VertragsbestandteilId = t.Bestandteil.Id,
                Version = t.NeueFassung,
                Dateipfad = zielPfad,
                DateinameOriginal = Path.GetFileName(zielPfad),
                Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(dokument.Pdf)).ToLowerInvariant(),
                ErstelltAm = DateTime.UtcNow,
                ErstelltVonId = t.Vorbereitung.MitarbeiterId,
                VorlagenVersionId = t.Vorbereitung.Version.Id,
            });
            t.Bestandteil.Dokumentdatum = DateOnly.FromDateTime(DateTime.Today);
            t.Bestandteil.DokumentdatumQuelle = DokumentdatumQuelle.Erzeugt;
            t.Bestandteil.Folge = DokumentdatumErkennung.Folge(zielPfad);
            if (t.Bestandteil.GehoertZuId is null)
            {
                hauptDatei ??= Path.GetFileName(zielPfad);
                offene.AddRange(dokument.Offene);
            }
            else
            {
                offene.AddRange(dokument.Offene.Select(o => $"{t.Bestandteil.Titel}: {o}"));
                anlagen.Add($"{t.Vorbereitung.VorlagenStand} → Anlage in {vertrag.Vertragsnummer}, Fassung {t.NeueFassung}");
            }
        }

        var erste = teile[0];
        // Die Notiz der Kundenzentrale auf den neuen Stand bringen — eine eigene Notiz bleibt unangetastet
        if (vertrag!.Notiz is null || vertrag.Notiz.StartsWith("Aus Vorlage „") || vertrag.Notiz.StartsWith("Neu erzeugt "))
            vertrag.Notiz = $"Neu erzeugt am {DateTime.Today:dd.MM.yyyy} (Fassung {erste.NeueFassung}) aus Vorlage „{erste.Vorbereitung.VorlagenStand}“"
                + (erste.Vorbereitung.AngebotsNummer is null ? "" : $" zu Angebot {erste.Vorbereitung.AngebotsNummer}")
                + (erste.Vorbereitung.AngebotsDatum is { } tag ? $" vom {tag:dd.MM.yyyy}{(erste.Vorbereitung.DatumVonHand ? " (Datum von Hand eingetragen)" : "")}" : "")
                + " — nach Unterschrift Status und Laufzeit pflegen.";
        await VerlaufAsync(kunde.Id,
            $"Vertrag {vertrag.Vertragsnummer} neu erzeugt (Fassung {erste.NeueFassung})",
            $"Aus {string.Join(", ", teile.Where(t => !t.Bleibt).Select(t => $"„{t.Vorbereitung.VorlagenStand}“"))}. Die bisherige Fassung bleibt in der Akte."
            + (teile.Any(t => t.Bleibt) ? $" Unverändert geblieben: {string.Join(", ", teile.Where(t => t.Bleibt).Select(t => $"„{t.Bestandteil.Titel}“"))}." : ""),
            vertrag.Id, ct);
        await db.SaveChangesAsync(ct);

        try
        {
            foreach (var (pfad, inhalt) in dateien)
                await System.IO.File.WriteAllBytesAsync(pfad, inhalt, ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            // Datenbank rollt beim Dispose der Transaktion zurück — die Dateien müssen wir selbst entfernen
            foreach (var (pfad, _) in dateien)
                try { if (System.IO.File.Exists(pfad)) System.IO.File.Delete(pfad); } catch (IOException) { }
            throw;
        }
        return Ok(new VertragspaketErgebnis(
            [new VorlagenErgebnis(vertrag.Id, vertrag.Vertragsnummer, hauptDatei ?? Path.GetFileName(dateien[0].Pfad), offene)], anlagen));
    }
}
