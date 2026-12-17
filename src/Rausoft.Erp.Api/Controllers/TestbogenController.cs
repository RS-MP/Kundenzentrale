using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Das Testdrehbuch als Formular: Jeder Mitarbeiter füllt seinen eigenen Bogen aus — je Schritt
/// „passt“, „Problem“, „Wunsch“ oder „übersprungen“, dazu eine Bemerkung und Bildschirmfotos. Die
/// Schritte selbst kommen aus dem mitgelieferten TESTDREHBUCH.md (api/hilfe/testdrehbuch); hier
/// liegt nur, was ausgefüllt wurde. Den eigenen Bogen sieht und ändert nur der Mitarbeiter selbst;
/// die Rückmeldungen aller wertet ein Admin aus. Bildschirmfotos können Kundendaten zeigen — sie
/// gehen nur an ihren Ersteller und an Admins.
/// </summary>
[ApiController]
[Route("api/testbogen")]
public class TestbogenController(ErpDbContext db, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    /// <summary>Die Schrittnummern des mitgelieferten Drehbuchs — nur zu denen lässt sich etwas eintragen.</summary>
    private static readonly Lazy<HashSet<string>> Schritte = new(() =>
    {
        using var strom = Assembly.GetExecutingAssembly().GetManifestResourceStream("Hilfe.testdrehbuch.md");
        if (strom is null)
            return [];
        using var leser = new StreamReader(strom, System.Text.Encoding.UTF8);
        return Drehbuch.Lesen(leser.ReadToEnd()).AlleSchritte.Select(s => s.Nr).ToHashSet();
    });

    [HttpGet]
    public async Task<ActionResult<TestbogenDto>> Lesen(CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        var bogen = await db.Testboegen.AsNoTracking().Where(b => b.MitarbeiterId == ich)
            .Select(b => new { b.Id, b.TestkundeId, b.Testkunde, b.EinleitungGelesenAm }).FirstOrDefaultAsync(ct);
        var eintraege = bogen is null ? [] : await db.TestbogenEintraege.AsNoTracking()
            .Where(e => e.TestbogenId == bogen.Id)
            .Select(e => new TestbogenEintragDto(e.Schritt, StatusText(e.Status), e.Bemerkung, e.GeaendertAm,
                e.Bilder.OrderBy(b => b.Id).Select(b => new TestbogenBildInfo(b.Id, b.Dateiname, b.Groesse)).ToList(),
                e.ErledigtAm, e.ErledigtVon != null ? e.ErledigtVon.Anzeigename : null, e.Antwort))
            .ToListAsync(ct);
        var admin = await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct);
        var offen = !admin ? 0 : await db.TestbogenEintraege.AsNoTracking().CountAsync(e => e.ErledigtAm == null
            && (e.Status == TestbogenStatus.Problem || e.Status == TestbogenStatus.Wunsch
                || (e.Bemerkung != null && e.Bemerkung != "") || e.Bilder.Any()), ct);
        return Ok(new TestbogenDto(bogen?.TestkundeId, bogen?.Testkunde, await AuchBeiAsync(bogen?.TestkundeId, ich, ct),
            bogen?.EinleitungGelesenAm, eintraege, admin, offen));
    }

    /// <summary>Wer denselben Testkunden gewählt hat — damit sich zwei nicht in die Quere kommen.</summary>
    private async Task<List<string>> AuchBeiAsync(int? kundeId, int ich, CancellationToken ct) =>
        kundeId is null ? [] : await db.Testboegen.AsNoTracking()
            .Where(b => b.TestkundeId == kundeId && b.MitarbeiterId != ich)
            .OrderBy(b => b.Mitarbeiter!.Anzeigename).Select(b => b.Mitarbeiter!.Anzeigename).ToListAsync(ct);

    /// <summary>„Gelesen und verstanden“ an der Einleitung — sie steht danach zugeklappt.</summary>
    [HttpPost("einleitung-gelesen")]
    public async Task<ActionResult<DateTime>> EinleitungGelesen(CancellationToken ct)
    {
        if (await BogenAsync(ct) is not { } bogen)
            return Forbid();
        bogen.EinleitungGelesenAm ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(bogen.EinleitungGelesenAm.Value);
    }

    [HttpPut("kunde")]
    public async Task<ActionResult<TestbogenKundeGesetzt>> KundeSetzen(TestbogenKundeSetzen daten, CancellationToken ct)
    {
        if (await BogenAsync(ct) is not { } bogen)
            return Forbid();
        string? name = null;
        if (daten.KundeId is { } kundeId)
        {
            var kunde = await db.Kunden.AsNoTracking().Where(k => k.Id == kundeId)
                .Select(k => new { k.Firmenname, k.Kundennummer }).FirstOrDefaultAsync(ct);
            if (kunde is null)
                return BadRequest("Diesen Kunden gibt es nicht.");
            name = $"{kunde.Firmenname} ({kunde.Kundennummer})";
            name = name.Length > 200 ? name[..200] : name;
        }
        bogen.TestkundeId = daten.KundeId;
        bogen.Testkunde = name;
        await db.SaveChangesAsync(ct);
        return Ok(new TestbogenKundeGesetzt(bogen.TestkundeId, name, await AuchBeiAsync(bogen.TestkundeId, bogen.MitarbeiterId, ct)));
    }

    /// <summary>Stand und Bemerkung eines Schritts. Eine Änderung öffnet eine schon abgehakte Rückmeldung wieder.</summary>
    [HttpPut("schritte/{schritt}")]
    public async Task<ActionResult<TestbogenEintragDto>> SchrittSetzen(string schritt, TestbogenSchrittSetzen daten, CancellationToken ct)
    {
        if (!Schritte.Value.Contains(schritt))
            return NotFound();
        if (StatusAusText(daten.Status) is not { } status)
            return BadRequest("Unbekannter Stand.");
        var bemerkung = daten.Bemerkung?.Trim();
        if (bemerkung is { Length: > TestbogenRegeln.MaxBemerkung })
            return BadRequest($"Die Bemerkung ist zu lang (höchstens {TestbogenRegeln.MaxBemerkung} Zeichen).");
        if (await BogenAsync(ct) is not { } bogen)
            return Forbid();
        var eintrag = await EintragAsync(bogen, schritt, ct);
        var geaendert = eintrag.Status != status || (eintrag.Bemerkung ?? "") != (bemerkung ?? "");
        eintrag.Status = status;
        eintrag.Bemerkung = string.IsNullOrEmpty(bemerkung) ? null : bemerkung;
        if (geaendert)
        {
            eintrag.GeaendertAm = DateTime.UtcNow;
            WiederOeffnen(eintrag);
        }
        await db.SaveChangesAsync(ct);
        return Ok(await DtoAsync(eintrag.Id, ct));
    }

    /// <summary>Bildschirmfoto zu einem Schritt. Angenommen werden nur PNG, JPEG, GIF und WebP — erkannt am Inhalt.</summary>
    [HttpPost("schritte/{schritt}/bilder")]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<TestbogenEintragDto>> BildAnhaengen(string schritt, TestbogenBildNeu daten, CancellationToken ct)
    {
        if (!Schritte.Value.Contains(schritt))
            return NotFound();
        // Vor dem Dekodieren abweisen, was sicher zu groß ist (Base64: 4 Zeichen je 3 Bytes)
        if (string.IsNullOrEmpty(daten.InhaltBase64) || daten.InhaltBase64.Length > TestbogenRegeln.MaxBildBytes / 3 * 4 + 8)
            return BadRequest("Das Bild ist leer oder größer als 5 MB.");
        byte[] inhalt;
        try { inhalt = Convert.FromBase64String(daten.InhaltBase64); }
        catch (FormatException) { return BadRequest("Das Bild konnte nicht gelesen werden."); }
        if (inhalt.Length == 0 || inhalt.Length > TestbogenRegeln.MaxBildBytes)
            return BadRequest("Das Bild ist leer oder größer als 5 MB.");
        if (TestbogenRegeln.Bildart(inhalt) is not { } art)
            return BadRequest("Nur Bilder (PNG, JPEG, GIF, WebP) lassen sich anhängen.");
        if (await BogenAsync(ct) is not { } bogen)
            return Forbid();
        var eintrag = await EintragAsync(bogen, schritt, ct);
        if (eintrag.Id != 0 && await db.TestbogenBilder.CountAsync(b => b.TestbogenEintragId == eintrag.Id, ct) >= TestbogenRegeln.MaxBilderJeSchritt)
            return BadRequest($"Je Schritt höchstens {TestbogenRegeln.MaxBilderJeSchritt} Bilder.");
        var endung = art switch { "image/png" => ".png", "image/jpeg" => ".jpg", "image/gif" => ".gif", _ => ".webp" };
        // Nur der Name ohne Ordner und ohne Endung — die Endung folgt der erkannten Bildart
        var name = Dateinamen.Sicher(Path.GetFileNameWithoutExtension(daten.Dateiname?.Replace('\\', '/')), 120, "bildschirmfoto") + endung;
        eintrag.Bilder.Add(new TestbogenBild
        {
            Dateiname = name, Inhaltstyp = art, Groesse = inhalt.LongLength, Inhalt = inhalt, ErstelltAm = DateTime.UtcNow,
        });
        eintrag.GeaendertAm = DateTime.UtcNow;
        WiederOeffnen(eintrag);
        await db.SaveChangesAsync(ct);
        return Ok(await DtoAsync(eintrag.Id, ct));
    }

    /// <summary>Ein Bild samt Inhalt — für den Ersteller und für Admins.</summary>
    [HttpGet("bilder/{id:int}")]
    public async Task<ActionResult<TestbogenBildInhalt>> Bild(int id, CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        var admin = await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct);
        var bild = await db.TestbogenBilder.AsNoTracking()
            .Where(b => b.Id == id && (admin || b.Eintrag!.Testbogen!.MitarbeiterId == ich))
            .Select(b => new { b.Dateiname, b.Inhaltstyp, b.Inhalt })
            .FirstOrDefaultAsync(ct);
        return bild is null ? NotFound() : Ok(new TestbogenBildInhalt(bild.Dateiname, bild.Inhaltstyp, Convert.ToBase64String(bild.Inhalt)));
    }

    /// <summary>Eigenes Bild wieder entfernen.</summary>
    [HttpDelete("bilder/{id:int}")]
    public async Task<IActionResult> BildEntfernen(int id, CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return Forbid();
        var bild = await db.TestbogenBilder.FirstOrDefaultAsync(b => b.Id == id && b.Eintrag!.Testbogen!.MitarbeiterId == ich, ct);
        if (bild is null)
            return NotFound();
        db.TestbogenBilder.Remove(bild);
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- Auswertung (Admin) ----------

    /// <summary>Alle Rückmeldungen (Problem, Wunsch, Bemerkung oder Bild) und wie weit jeder ist.</summary>
    [HttpGet("rueckmeldungen")]
    [Authorize(Policy = "Admin")]
    public async Task<ActionResult<TestbogenAuswertung>> Rueckmeldungen(CancellationToken ct)
    {
        var roh = await db.TestbogenEintraege.AsNoTracking()
            .Where(e => e.Status == TestbogenStatus.Problem || e.Status == TestbogenStatus.Wunsch
                        || (e.Bemerkung != null && e.Bemerkung != "") || e.Bilder.Any())
            .OrderBy(e => e.ErledigtAm != null).ThenByDescending(e => e.GeaendertAm)
            .Select(e => new
            {
                e.Id, Mitarbeiter = e.Testbogen!.Mitarbeiter!.Anzeigename, e.Testbogen.Testkunde, e.Schritt, e.Status, e.Bemerkung, e.GeaendertAm,
                Bilder = e.Bilder.OrderBy(b => b.Id).Select(b => new TestbogenBildInfo(b.Id, b.Dateiname, b.Groesse)).ToList(),
                e.ErledigtAm, ErledigtVon = e.ErledigtVon != null ? e.ErledigtVon.Anzeigename : null, e.Antwort,
            })
            .ToListAsync(ct);
        var rueckmeldungen = roh.Select(e => new TestbogenRueckmeldung(e.Id, e.Mitarbeiter, e.Testkunde, e.Schritt, StatusText(e.Status),
            e.Bemerkung, e.GeaendertAm, e.Bilder, e.ErledigtAm, e.ErledigtVon, e.Antwort)).ToList();

        var fortschritt = await db.Testboegen.AsNoTracking()
            .OrderBy(b => b.Mitarbeiter!.Anzeigename)
            .Select(b => new TestbogenFortschritt(b.Mitarbeiter!.Anzeigename, b.Testkunde,
                b.Eintraege.Count(e => e.Status == TestbogenStatus.Passt),
                b.Eintraege.Count(e => e.Status == TestbogenStatus.Problem),
                b.Eintraege.Count(e => e.Status == TestbogenStatus.Wunsch),
                b.Eintraege.Count(e => e.Status == TestbogenStatus.Uebersprungen),
                b.Eintraege.Max(e => (DateTime?)e.GeaendertAm)))
            .ToListAsync(ct);
        return Ok(new TestbogenAuswertung(rueckmeldungen, fortschritt));
    }

    /// <summary>Rückmeldung als bearbeitet abhaken (mit Antwort an den Mitarbeiter) oder wieder öffnen.</summary>
    [HttpPut("rueckmeldungen/{id:int}")]
    [Authorize(Policy = "Admin")]
    public async Task<IActionResult> Erledigen(int id, TestbogenErledigen daten, CancellationToken ct)
    {
        var antwort = daten.Antwort?.Trim();
        if (antwort is { Length: > 1000 })
            return BadRequest("Die Antwort ist zu lang (höchstens 1000 Zeichen).");
        var eintrag = await db.TestbogenEintraege.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (eintrag is null)
            return NotFound();
        eintrag.ErledigtAm = daten.Erledigt ? DateTime.UtcNow : null;
        eintrag.ErledigtVonId = daten.Erledigt ? await angemeldet.IdAsync(ct) : null;
        eintrag.Antwort = string.IsNullOrEmpty(antwort) ? null : antwort;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ---------- Hilfen ----------

    /// <summary>Der Bogen des angemeldeten Mitarbeiters — beim ersten Eintrag angelegt.</summary>
    private async Task<Testbogen?> BogenAsync(CancellationToken ct)
    {
        if (await angemeldet.IdAsync(ct) is not { } ich)
            return null;
        var bogen = await db.Testboegen.FirstOrDefaultAsync(b => b.MitarbeiterId == ich, ct);
        if (bogen is null)
        {
            bogen = new Testbogen { MitarbeiterId = ich, BegonnenAm = DateTime.UtcNow };
            db.Testboegen.Add(bogen);
        }
        return bogen;
    }

    private async Task<TestbogenEintrag> EintragAsync(Testbogen bogen, string schritt, CancellationToken ct)
    {
        var eintrag = bogen.Id == 0 ? null
            : await db.TestbogenEintraege.FirstOrDefaultAsync(e => e.TestbogenId == bogen.Id && e.Schritt == schritt, ct);
        if (eintrag is null)
        {
            eintrag = new TestbogenEintrag { Schritt = schritt, GeaendertAm = DateTime.UtcNow };
            bogen.Eintraege.Add(eintrag);
        }
        return eintrag;
    }

    /// <summary>Meldet sich der Mitarbeiter zu einem abgehakten Schritt erneut, soll der Admin es wieder sehen. Die Antwort bleibt stehen.</summary>
    private static void WiederOeffnen(TestbogenEintrag eintrag)
    {
        eintrag.ErledigtAm = null;
        eintrag.ErledigtVonId = null;
    }

    private Task<TestbogenEintragDto> DtoAsync(int eintragId, CancellationToken ct) =>
        db.TestbogenEintraege.AsNoTracking().Where(e => e.Id == eintragId)
            .Select(e => new TestbogenEintragDto(e.Schritt, StatusText(e.Status), e.Bemerkung, e.GeaendertAm,
                e.Bilder.OrderBy(b => b.Id).Select(b => new TestbogenBildInfo(b.Id, b.Dateiname, b.Groesse)).ToList(),
                e.ErledigtAm, e.ErledigtVon != null ? e.ErledigtVon.Anzeigename : null, e.Antwort))
            .FirstAsync(ct);

    private static string StatusText(TestbogenStatus status) => status switch
    {
        TestbogenStatus.Passt => TestbogenStand.Passt,
        TestbogenStatus.Problem => TestbogenStand.Problem,
        TestbogenStatus.Wunsch => TestbogenStand.Wunsch,
        TestbogenStatus.Uebersprungen => TestbogenStand.Uebersprungen,
        _ => TestbogenStand.Offen,
    };

    private static TestbogenStatus? StatusAusText(string? text) => text switch
    {
        TestbogenStand.Offen => TestbogenStatus.Offen,
        TestbogenStand.Passt => TestbogenStatus.Passt,
        TestbogenStand.Problem => TestbogenStatus.Problem,
        TestbogenStand.Wunsch => TestbogenStatus.Wunsch,
        TestbogenStand.Uebersprungen => TestbogenStatus.Uebersprungen,
        _ => null,
    };
}
