using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Zahlungen;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Zahlungswarnung der Kundenakte (Entscheidung MP 03.12.2026): für alle sichtbar, ohne Betrag,
/// frühestens nach 30 Tagen Verzug oder wenn gemahnt wurde. Odoo führt die Rechnungen — der
/// Abgleich liest die offenen Rechnungen (nur lesend) und merkt je Kunde, seit wann die älteste
/// fällig ist. Die Akte liest nur diese Tabelle und wartet nie auf Odoo.
/// </summary>
public class ZahlungslageDienst(ErpDbContext db, ZahlungsDienst zahlungen, ILogger<ZahlungslageDienst> log)
{
    private static DateOnly Heute => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>Ersetzt die Zahlungslage durch den Stand aus Odoo.</summary>
    /// <returns>Meldung für die Oberfläche und ob der Abgleich gelang.</returns>
    public async Task<(bool Ok, string Meldung)> AbgleichenAsync(CancellationToken ct)
    {
        var (rechnungen, hinweis) = await zahlungen.RechnungenAsync(ct);
        if (rechnungen is null)
            return (false, hinweis ?? "Odoo ist nicht erreichbar.");

        // „Oder wenn gemahnt wurde“: Tag der letzten Mahnung aus Odoo. Lässt er sich nicht lesen, zählt nur der Verzug —
        // die Meldung sagt es dann, statt still weniger zu warnen.
        var mahnungen = await zahlungen.MahnungenAsync(ct);
        var lagen = ZahlungsWarnRegel.JeFirma(rechnungen, Heute, mahnungen);
        var kunden = await zahlungen.KundenAsync(rechnungen, ct);
        var neu = lagen.Where(l => kunden.ContainsKey(l.FirmaId))
            .GroupBy(l => kunden[l.FirmaId])
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.AeltesteFaellig ?? DateOnly.MaxValue).First());

        var vorhanden = await db.Zahlungslagen.ToListAsync(ct);
        foreach (var alt in vorhanden.Where(z => !neu.ContainsKey(z.KundeId)))
            db.Zahlungslagen.Remove(alt);
        foreach (var (kundeId, lage) in neu)
        {
            var zeile = vorhanden.FirstOrDefault(z => z.KundeId == kundeId);
            if (zeile is null)
                db.Zahlungslagen.Add(zeile = new Zahlungslage { KundeId = kundeId, AeltesteRechnung = lage.AeltesteRechnung });
            zeile.Rechnungen = lage.Rechnungen;
            zeile.AeltesteRechnung = VorgangsHilfen.Kuerzen(lage.AeltesteRechnung, 60);
            zeile.AeltesteFaellig = lage.AeltesteFaellig;
            zeile.GemahntAm = lage.GemahntAm;
        }

        // Hat der Kunde bezahlt, ist die Aussetzung erledigt — sonst unterdrückte sie still die nächste Warnung
        var imVerzug = neu.Keys.ToList();
        var erledigt = await db.ZahlungswarnungAussetzungen.Where(a => !imVerzug.Contains(a.KundeId)).ToListAsync(ct);
        db.ZahlungswarnungAussetzungen.RemoveRange(erledigt);

        var stand = await db.Einstellungen.FirstOrDefaultAsync(e => e.Schluessel == EinstellungsSchluessel.ZahlungenLetzterLageAbgleich, ct);
        if (stand is null)
            db.Einstellungen.Add(stand = new Einstellung
            {
                Schluessel = EinstellungsSchluessel.ZahlungenLetzterLageAbgleich,
                Beschreibung = "Letzter Abgleich der Zahlungslage mit Odoo für die Warnung in der Kundenakte (automatisch).",
            });
        stand.Wert = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        await db.SaveChangesAsync(ct);

        var warnen = neu.Values.Count(l => ZahlungsWarnRegel.Warnen(l.AeltesteFaellig, l.GemahntAm, Heute));
        log.LogInformation("Zahlungslage abgeglichen: {Kunden} Kunden mit überfälligen Rechnungen, {Warnen} mit Warnung", neu.Count, warnen);
        var gemahnt = neu.Values.Count(l => l.GemahntAm is not null);
        var nurGemahnt = neu.Values.Count(l => l.GemahntAm is not null && !ZahlungsWarnRegel.Warnen(l.AeltesteFaellig, null, Heute));
        return (true, $"Zahlungslage abgeglichen: {neu.Count} Kunden mit überfälligen oder gemahnten Rechnungen, bei {warnen} warnt die Akte "
                      + $"(ab {ZahlungsWarnRegel.VerzugTage} Tagen Verzug oder gemahnt). "
                      + (mahnungen is null
                          ? "Der Mahnstatus ließ sich nicht aus Odoo lesen — diesmal zählt nur der Verzug."
                          : $"Gemahnt: {gemahnt} Kunden, davon {nurGemahnt} mit weniger als {ZahlungsWarnRegel.VerzugTage} Tagen Verzug.")
                      + (rechnungen.Count >= OdooImport.OffenePosten.MaxRechnungen ? " Odoo hat mehr offene Rechnungen, als gelesen wurden." : ""));
    }

    public async Task<DateTime?> StandAsync(CancellationToken ct)
    {
        var wert = await db.Einstellungen.AsNoTracking()
            .Where(e => e.Schluessel == EinstellungsSchluessel.ZahlungenLetzterLageAbgleich)
            .Select(e => e.Wert).FirstOrDefaultAsync(ct);
        return DateTime.TryParse(wert, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var stand) ? stand : null;
    }

    /// <summary>Was die Akte zu diesem Kunden zeigt. Greift die Regel nicht, ist alles leer.</summary>
    public async Task<ZahlungswarnungInfo> FuerKundeAsync(int kundeId, bool darfAussetzen, CancellationToken ct)
    {
        var heute = Heute;
        var lage = await db.Zahlungslagen.AsNoTracking().FirstOrDefaultAsync(z => z.KundeId == kundeId, ct);
        if (lage is null || !ZahlungsWarnRegel.Warnen(lage.AeltesteFaellig, lage.GemahntAm, heute))
            return new ZahlungswarnungInfo(false, 0, null, 0, null, null, null, darfAussetzen);

        var aussetzung = await db.ZahlungswarnungAussetzungen.AsNoTracking()
            .Where(a => a.KundeId == kundeId)
            .Select(a => new { a.Grund, a.Bis, a.ErstelltAm, Von = a.ErstelltVon != null ? a.ErstelltVon.Anzeigename : null })
            .FirstOrDefaultAsync(ct);
        var gilt = aussetzung is not null && ZahlungsWarnRegel.AussetzungGilt(aussetzung.Bis, heute);
        return new ZahlungswarnungInfo(!gilt, lage.Rechnungen, lage.AeltesteRechnung,
            ZahlungsWarnRegel.TageUeberFaelligkeit(lage.AeltesteFaellig, heute), lage.GemahntAm, await StandAsync(ct),
            gilt ? new ZahlungAussetzungInfo(aussetzung!.Grund, aussetzung.Bis, aussetzung.Von, aussetzung.ErstelltAm) : null,
            darfAussetzen);
    }

}
