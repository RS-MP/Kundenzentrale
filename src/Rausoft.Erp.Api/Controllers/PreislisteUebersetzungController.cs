using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Wiki;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Controllers;

/// <summary>
/// Englische Übersetzung der Preisliste (ANFORDERUNGEN.md, „Übersetzung der Preisliste“,
/// MP 15.12.2026): Liste der Kundentexte mit ihrer englischen Fassung, Export als Datei für ein
/// LLM, Rückspielen der übersetzten Datei und Korrektur von Hand. Es geht nur um Texte, die Kunden
/// ohnehin sehen — lesen darf jeder Mitarbeiter, ändern die Pflegenden des Wiki-Themas „Preisliste“.
/// Nichts wird nach außen gesendet: Die Datei trägt der Mensch selbst zum LLM und zurück.
/// </summary>
[ApiController]
[Route("api/wiki/preisliste/uebersetzung")]
[Authorize]
public class PreislisteUebersetzungController(
    ErpDbContext db, WikiBerechtigung berechtigung, AngemeldeterMitarbeiter angemeldet) : ControllerBase
{
    private const int MaxDatei = 2 * 1024 * 1024;
    private const int MaxText = 4000;

    private static readonly JsonSerializerOptions Schreiben = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Umlaute und Anführungszeichen lesbar lassen — die Datei geht durch Menschenhand
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonSerializerOptions Lesen = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    [HttpGet]
    public async Task<ActionResult<UebersetzungAnsicht>> Liste(CancellationToken ct)
    {
        var (texte, version) = await TexteAsync(ct);
        return Ok(new UebersetzungAnsicht(texte, texte.Count(t => t.Englisch is null),
            await berechtigung.DarfBearbeitenAsync(WikiThema.Preisliste, ct), version));
    }

    /// <summary>Austauschdatei zum Übersetzen — alle Texte oder nur die noch fehlenden.</summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] bool nurFehlende, CancellationToken ct)
    {
        var (texte, version) = await TexteAsync(ct);
        var auswahl = texte.Where(t => !nurFehlende || t.Englisch is null)
            .Select(t => new UebersetzungDateiText(t.Deutsch, t.Englisch ?? "")).ToList();
        var datei = new UebersetzungDatei(UebersetzungDatei.FormatName, UebersetzungDatei.AnleitungText, auswahl);
        return File(JsonSerializer.SerializeToUtf8Bytes(datei, Schreiben), "application/json",
            $"Preisliste-Uebersetzung-v{version?.ToString() ?? "0"}{(nurFehlende ? "-fehlende" : "")}.json");
    }

    /// <summary>
    /// Spielt eine übersetzte Datei zurück. Übernommen wird nur, was zu einem Kundentext der
    /// aktuellen Preisliste gehört und eine englische Fassung hat — alles andere wird gezählt und
    /// übergangen, nichts wird gelöscht.
    /// </summary>
    [HttpPost("import")]
    [RequestSizeLimit(MaxDatei)]
    public async Task<ActionResult<UebersetzungImportErgebnis>> Import(IFormFile? datei, CancellationToken ct)
    {
        if (!await berechtigung.DarfBearbeitenAsync(WikiThema.Preisliste, ct))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Übersetzungen pflegen Admin, Compliance und Wiki-Redakteure mit Freigabe für die Preisliste.");
        if (datei is null || datei.Length == 0 || datei.Length > MaxDatei)
            return BadRequest("Bitte die übersetzte Datei wählen (höchstens 2 MB).");

        UebersetzungDatei? inhalt;
        try
        {
            await using var strom = datei.OpenReadStream();
            inhalt = await JsonSerializer.DeserializeAsync<UebersetzungDatei>(strom, Lesen, ct);
        }
        catch (JsonException)
        {
            return BadRequest("Die Datei ist kein gültiges JSON — bitte die Datei zurückspielen, wie sie exportiert wurde, nur mit gefülltem „en“.");
        }
        if (inhalt?.Texte is null || inhalt.Format != UebersetzungDatei.FormatName)
            return BadRequest("Das ist keine Übersetzungsdatei der Preisliste (Feld „format“ fehlt oder passt nicht).");

        var (texte, _) = await TexteAsync(ct);
        var bekannt = texte.ToDictionary(t => PreislisteTexte.Schluessel(t.Deutsch), t => t.Deutsch);
        var vorhanden = await db.PreislistenUebersetzungen.ToDictionaryAsync(u => u.Schluessel, ct);
        var ich = await angemeldet.IdAsync(ct);
        int uebernommen = 0, unveraendert = 0, unbekannt = 0, leer = 0;
        foreach (var text in inhalt.Texte)
        {
            var englisch = text.En is null ? "" : PreislisteTexte.Normal(text.En);
            if (string.IsNullOrWhiteSpace(text.De) || !bekannt.TryGetValue(PreislisteTexte.Schluessel(text.De), out var deutsch))
            {
                unbekannt++;
                continue;
            }
            if (englisch.Length == 0)
            {
                leer++;
                continue;
            }
            if (englisch.Length > MaxText)
                return BadRequest($"Eine Übersetzung ist länger als {MaxText} Zeichen — bitte prüfen: „{Kurz(deutsch)}“.");
            if (Setzen(vorhanden, deutsch, englisch, ich))
                uebernommen++;
            else
                unveraendert++;
        }
        await db.SaveChangesAsync(ct);
        return Ok(new UebersetzungImportErgebnis(uebernommen, unveraendert, unbekannt, leer));
    }

    /// <summary>Eine Übersetzung von Hand setzen oder (leer) wieder entfernen.</summary>
    [HttpPut]
    public async Task<IActionResult> Speichern(UebersetzungSpeichern daten, CancellationToken ct)
    {
        if (!await berechtigung.DarfBearbeitenAsync(WikiThema.Preisliste, ct))
            return StatusCode(StatusCodes.Status403Forbidden,
                "Übersetzungen pflegen Admin, Compliance und Wiki-Redakteure mit Freigabe für die Preisliste.");
        var (texte, _) = await TexteAsync(ct);
        var deutsch = texte.Select(t => t.Deutsch).FirstOrDefault(t => t == PreislisteTexte.Normal(daten.Deutsch ?? ""));
        if (deutsch is null)
            return BadRequest("Diesen Text gibt es in der aktuellen Preisliste nicht (mehr).");
        var englisch = PreislisteTexte.Normal(daten.Englisch ?? "");
        if (englisch.Length > MaxText)
            return BadRequest($"Die Übersetzung ist zu lang (höchstens {MaxText} Zeichen).");

        var schluessel = PreislisteTexte.Schluessel(deutsch);
        var vorhanden = await db.PreislistenUebersetzungen.Where(u => u.Schluessel == schluessel).ToDictionaryAsync(u => u.Schluessel, ct);
        if (englisch.Length == 0)
            db.PreislistenUebersetzungen.RemoveRange(vorhanden.Values);
        else
            Setzen(vorhanden, deutsch, englisch, await angemeldet.IdAsync(ct));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <returns>true, wenn sich etwas geändert hat.</returns>
    private bool Setzen(Dictionary<string, PreislistenUebersetzung> vorhanden, string deutsch, string englisch, int? ich)
    {
        var schluessel = PreislisteTexte.Schluessel(deutsch);
        if (vorhanden.TryGetValue(schluessel, out var eintrag))
        {
            if (eintrag.Englisch == englisch)
                return false;
            eintrag.Englisch = englisch;
            eintrag.GeaendertAm = DateTime.UtcNow;
            eintrag.GeaendertVonId = ich;
            return true;
        }
        eintrag = new PreislistenUebersetzung
        {
            Schluessel = schluessel, Deutsch = deutsch, Englisch = englisch, GeaendertAm = DateTime.UtcNow, GeaendertVonId = ich,
        };
        db.PreislistenUebersetzungen.Add(eintrag);
        vorhanden[schluessel] = eintrag;
        return true;
    }

    private async Task<(List<UebersetzungEintrag> Texte, int? Version)> TexteAsync(CancellationToken ct)
    {
        var preisliste = await KatalogController.AktuellePreislisteAsync(db, ct);
        if (preisliste is null)
            return ([], null);
        var gesammelt = PreislisteTexte.Sammeln(preisliste);
        var schluessel = gesammelt.Select(t => PreislisteTexte.Schluessel(t.Text)).ToList();
        var englisch = await db.PreislistenUebersetzungen.AsNoTracking()
            .Where(u => schluessel.Contains(u.Schluessel)).ToDictionaryAsync(u => u.Schluessel, u => u.Englisch, ct);
        return (gesammelt.Select(t => new UebersetzungEintrag(t.Abschnitt, t.Text,
            englisch.GetValueOrDefault(PreislisteTexte.Schluessel(t.Text)))).ToList(), preisliste.Version);
    }

    /// <summary>Wörterbuch für Katalog und PDF: Schlüssel des deutschen Texts → englische Fassung.</summary>
    internal static Task<Dictionary<string, string>> WoerterbuchAsync(ErpDbContext db, CancellationToken ct) =>
        db.PreislistenUebersetzungen.AsNoTracking().ToDictionaryAsync(u => u.Schluessel, u => u.Englisch, ct);

    private static string Kurz(string text) => text.Length <= 60 ? text : text[..60] + "…";
}
