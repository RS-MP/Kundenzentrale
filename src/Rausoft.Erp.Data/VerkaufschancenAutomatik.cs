using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Data;

/// <summary>
/// Automatischer Stufenwechsel einer Verkaufschance (MP 15.12.2026: „niemand soll den Kunden mehr
/// manuell in die neue Stufe heben“). Zwei Auslöser, beide an der Stufe hinterlegt:
/// eine gesendete E-Mail-Vorlage (<see cref="Textbaustein.VerkaufsStufeId"/>) und ein Angebot in
/// Odoo (<see cref="VerkaufsStufe.BeiAngebot"/>). Es geht nur nach vorn
/// (<see cref="VerkaufschancenRegeln.RuecktVor"/>); jeder Wechsel steht mit „(automatisch)“ im
/// Verlauf der Chance. Liegt hier, weil API (Mailversand) und Odoo-Import (Angebote) es brauchen.
/// </summary>
public static class VerkaufschancenAutomatik
{
    /// <summary>
    /// Aufruf, sobald eine Mail als gesendet feststeht, vor dem Speichern. Ordnet die Mail ihrer
    /// Chance zu, hält den Versand im Verlauf der Chance fest und hebt die Stufe, wenn der Baustein
    /// eine auslöst.
    /// </summary>
    public static async Task MailGesendetAsync(ErpDbContext db, Ausgangsmail mail, CancellationToken ct = default)
    {
        var baustein = mail.TextbausteinId is { } bausteinId
            ? await db.Textbausteine.AsNoTracking().Where(t => t.Id == bausteinId)
                .Select(t => new { t.Name, t.VerkaufsStufeId }).FirstOrDefaultAsync(ct)
            : null;

        Verkaufschance? chance;
        if (mail.VerkaufschanceId is { } chanceId)
        {
            // Von der Seite der Chance aus geschrieben
            chance = await db.Verkaufschancen.Include(c => c.Stufe)
                .FirstOrDefaultAsync(c => c.Id == chanceId && c.KundeId == mail.KundeId, ct);
        }
        else if (baustein?.VerkaufsStufeId is not null && mail.KundeId is not null)
        {
            // Aus der Akte mit einer Vertriebs-Vorlage: die einzige offene Chance des Kunden.
            // Andere Mails aus der Akte bleiben der Chance fern — sie hätten mit ihr oft nichts zu tun.
            var offene = await db.Verkaufschancen
                .Where(c => c.KundeId == mail.KundeId && c.Status == VerkaufschanceStatus.Offen)
                .Select(c => c.Id).ToListAsync(ct);
            chance = VerkaufschancenRegeln.EinzigeOffene(offene) is { } einzige
                ? await db.Verkaufschancen.Include(c => c.Stufe).FirstAsync(c => c.Id == einzige, ct)
                : null;
        }
        else
            chance = null;

        mail.VerkaufschanceId = chance?.Id;
        if (chance is null)
            return;

        var text = baustein is null ? $"E-Mail gesendet: {mail.Betreff}" : $"E-Mail „{baustein.Name}“ gesendet";
        if (baustein?.VerkaufsStufeId is { } zielId
            && await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.Id == zielId, ct) is { } ziel
            && chance.Stufe is { } bisher
            && VerkaufschancenRegeln.RuecktVor(chance.Status, bisher.Reihenfolge, ziel.Reihenfolge, ziel.Aktiv))
        {
            text += $"\nStufe: {bisher.Name} → {ziel.Name} (automatisch)";
            chance.Stufe = ziel;
            chance.StufeSeit = DateTime.UtcNow;
        }
        chance.Ereignisse.Add(new VerkaufschanceEreignis { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = mail.MitarbeiterId, Text = text });
    }

    /// <summary>
    /// Angebote schreibt der Vertrieb bis zum Stichtag in Odoo. Sobald der Abo-Import ein Angebot
    /// oder einen Auftrag des Kunden kennt, das seit dem Anlegen der Chance datiert, rückt die
    /// offene Chance in die dafür markierte Stufe. Läuft nach dem Abo-Import — der Wechsel kommt
    /// also mit dem nächsten Importlauf, nicht im Moment des Anlegens in Odoo. Speichert selbst.
    /// <para>
    /// Schneller geht es über <paramref name="ausOdoo"/>: Die stündliche Prüfung der offenen
    /// Angebote liest gesendete Angebote und bestätigte Aufträge ohnehin live aus Odoo und gibt
    /// sie hier mit — dann rückt die Chance binnen einer Stunde vor, nicht erst am nächsten Morgen.
    /// </para>
    /// </summary>
    /// <returns>Anzahl der Chancen, die vorgerückt sind.</returns>
    public static async Task<int> AngeboteNachziehenAsync(ErpDbContext db, DateTime jetztUtc,
        IReadOnlyCollection<(int KundeId, string Nummer, DateOnly? Datum, string? OdooStatus)>? ausOdoo = null,
        CancellationToken ct = default)
    {
        var ziel = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.BeiAngebot && s.Aktiv, ct);
        if (ziel is null)
            return 0;
        var chancen = await db.Verkaufschancen.Include(c => c.Stufe)
            .Where(c => c.Status == VerkaufschanceStatus.Offen && c.KundeId != null && c.Stufe!.Reihenfolge < ziel.Reihenfolge)
            .ToListAsync(ct);
        if (chancen.Count == 0)
            return 0;

        var kundenIds = chancen.Select(c => c.KundeId!.Value).Distinct().ToList();
        var angebote = (await db.Abos.AsNoTracking()
                .Where(a => kundenIds.Contains(a.KundeId) && a.OdooStatus != null)
                .Select(a => new { a.KundeId, a.Nummer, a.Auftragsdatum, a.OdooStatus })
                .ToListAsync(ct))
            .Select(a => (a.KundeId, a.Nummer, Datum: a.Auftragsdatum, a.OdooStatus))
            .Concat(ausOdoo ?? [])
            .ToLookup(a => a.KundeId, a => (a.Nummer, a.Datum, a.OdooStatus));

        var gehoben = 0;
        foreach (var chance in chancen)
        {
            if (VerkaufschancenRegeln.ErstesAngebotSeit(chance.ErstelltAm, angebote[chance.KundeId!.Value]) is not { } angebot)
                continue;
            chance.Ereignisse.Add(new VerkaufschanceEreignis
            {
                Zeitpunkt = jetztUtc,
                Text = $"Angebot {angebot.Nummer} vom {angebot.Datum:dd.MM.yyyy} in Odoo angelegt\n" +
                       $"Stufe: {chance.Stufe!.Name} → {ziel.Name} (automatisch)",
            });
            chance.Stufe = ziel;
            chance.StufeSeit = jetztUtc;
            gehoben++;
        }
        if (gehoben > 0)
            await db.SaveChangesAsync(ct);
        return gehoben;
    }
}
