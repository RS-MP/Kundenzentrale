using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Eine Verkaufschance, die ohne Kunden begonnen hat (Website-Anfrage), bekommt ihren Kunden
/// (MP 15.12.2026): von Hand, per Vorschlag oder von selbst, sobald die E-Mail-Adresse der Chance
/// bei Ansprechpartnern genau eines Kunden steht. Mit der Zuordnung zieht alles in die Akte um —
/// Aufgaben, Verlaufseinträge und die Mails, die bisher nur an der Chance standen.
/// </summary>
public static class VerkaufschancenKunde
{
    private const int MaxTreffer = 8;

    /// <summary>Ordnet zu; Aufruf vor dem Speichern.</summary>
    /// <param name="anlass">Steht im Verlauf der Chance, z. B. „automatisch über die E-Mail-Adresse“.</param>
    public static async Task ZuordnenAsync(ErpDbContext db, Verkaufschance chance, int kundeId, int? ich, string? anlass, CancellationToken ct)
    {
        var name = await db.Kunden.Where(k => k.Id == kundeId).Select(k => k.Firmenname).FirstAsync(ct);
        chance.KundeId = kundeId;

        // Die Aufgaben der Chance gehören in die Akte des Kunden
        foreach (var a in await db.Aufgaben.Where(a => a.VerkaufschanceId == chance.Id).ToListAsync(ct))
            a.KundeId = kundeId;

        // Verlaufseinträge einer früheren Zuordnung ziehen mit; sonst entsteht der erste
        var eintraege = await db.Aktivitaeten
            .Where(a => a.VerweisTyp == AktivitaetsVerweisTyp.Verkaufschance && a.VerweisId == chance.Id).ToListAsync(ct);
        eintraege.ForEach(e => e.KundeId = kundeId);
        if (eintraege.Count == 0)
            VerkaufschancenProtokoll.AkteEintrag(db, chance, ich, $"Verkaufschance zugeordnet: {chance.Titel}", null);

        // Mails an den Kontakt der Chance standen bisher in keiner Akte — jetzt mit ihrem Datum im Verlauf
        var mails = await db.Ausgangsmails.Include(m => m.Aktivitaet)
            .Where(m => m.VerkaufschanceId == chance.Id && m.KundeId == null && m.Status != AusgangsmailStatus.Verworfen)
            .ToListAsync(ct);
        foreach (var mail in mails)
        {
            mail.KundeId = kundeId;
            mail.Aktivitaet = new Aktivitaet
            {
                KundeId = kundeId, Typ = AktivitaetsTyp.EMail, MitarbeiterId = mail.MitarbeiterId,
                Richtung = AktivitaetsRichtung.Ausgehend, Betreff = "",
            };
            Controllers.MailController.InVerlauf(mail);
        }

        VerkaufschancenProtokoll.Vermerken(chance, ich,
            $"Kunde zugeordnet: {name}{(anlass is null ? "" : $" ({anlass})")}" +
            (mails.Count == 0 ? "" : $"\n{mails.Count} {(mails.Count == 1 ? "E-Mail" : "E-Mails")} in die Kundenakte übernommen"));
    }

    /// <summary>
    /// Ordnet offene Chancen ohne Kunden von selbst zu, wo es eindeutig ist
    /// (<see cref="VerkaufschancenRegeln.EindeutigerKunde"/>). Speichert selbst.
    /// </summary>
    /// <returns>Anzahl der zugeordneten Chancen.</returns>
    public static async Task<int> AutomatischAsync(ErpDbContext db, CancellationToken ct)
    {
        var offene = await db.Verkaufschancen
            .Where(c => c.KundeId == null && c.Status == VerkaufschanceStatus.Offen && c.Email != null && c.Email != "")
            .ToListAsync(ct);
        if (offene.Count == 0)
            return 0;
        var adressen = offene.Select(c => c.Email!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var kunden = (await db.Ansprechpartner.AsNoTracking()
                .Where(a => a.Email != null && adressen.Contains(a.Email) && a.Kunde!.ArchiviertAm == null)
                .Select(a => new { a.Email, a.KundeId }).ToListAsync(ct))
            .ToLookup(a => a.Email!.Trim(), a => a.KundeId, StringComparer.OrdinalIgnoreCase);

        var zugeordnet = 0;
        foreach (var chance in offene)
        {
            if (VerkaufschancenRegeln.EindeutigerKunde(kunden[chance.Email!.Trim()]) is not { } kundeId)
                continue;
            await ZuordnenAsync(db, chance, kundeId, null, "automatisch: die E-Mail-Adresse gehört zu einem Ansprechpartner dieses Kunden", ct);
            zugeordnet++;
        }
        if (zugeordnet > 0)
            await db.SaveChangesAsync(ct);
        return zugeordnet;
    }

    /// <summary>
    /// Kunden, die zur Chance passen könnten — Vorschläge für die Zuordnung von Hand. Dieselben
    /// Spuren wie bei den Website-Anfragen: gleiche Adresse, gleiche E-Mail-Domäne (nicht bei
    /// Freemailern), ähnlicher Firmenname.
    /// </summary>
    public static async Task<List<AnfrageDublette>> TrefferAsync(ErpDbContext db, string? firma, string? email, CancellationToken ct)
    {
        var treffer = new Dictionary<int, (int Punkte, string Grund)>();
        void Merke(int kundeId, int punkte, string grund)
        {
            if (!treffer.TryGetValue(kundeId, out var bisher) || bisher.Punkte < punkte)
                treffer[kundeId] = (punkte, grund);
        }

        var klammer = email?.LastIndexOf('@') ?? -1;
        if (email is not null && klammer > 0 && klammer < email.Length - 1)
        {
            var domaene = email[(klammer + 1)..].ToLowerInvariant();
            var endung = "@" + domaene;
            var adressen = await db.Ansprechpartner.AsNoTracking()
                .Where(a => a.Email != null && a.Email.EndsWith(endung))
                .Select(a => new { a.KundeId, a.Email }).ToListAsync(ct);
            foreach (var gruppe in adressen.GroupBy(a => a.KundeId))
            {
                if (gruppe.Any(a => string.Equals(a.Email!.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase)))
                    Merke(gruppe.Key, 100, "Ansprechpartner mit dieser E-Mail-Adresse vorhanden");
                else if (!WebsiteAnfrageLeser.IstFreemailer(domaene))
                    Merke(gruppe.Key, 90, gruppe.Count() == 1
                        ? "gleiche E-Mail-Domäne (1 Ansprechpartner)"
                        : $"gleiche E-Mail-Domäne ({gruppe.Count()} Ansprechpartner)");
            }
        }
        if (!string.IsNullOrWhiteSpace(firma))
        {
            var namen = await db.Kunden.AsNoTracking().Select(k => new { k.Id, k.Firmenname }).ToListAsync(ct);
            foreach (var k in namen)
            {
                var punkte = Firmenname.Aehnlichkeit(firma, k.Firmenname);
                if (punkte > 0)
                    Merke(k.Id, punkte, punkte switch
                    {
                        100 => "gleicher Firmenname",
                        80 => "Firmenname beginnt gleich",
                        _ => "ähnlicher Firmenname",
                    });
            }
        }
        if (treffer.Count == 0)
            return [];
        var ids = treffer.OrderByDescending(t => t.Value.Punkte).Take(MaxTreffer).Select(t => t.Key).ToList();
        var kunden = await db.Kunden.AsNoTracking().Where(k => ids.Contains(k.Id))
            .Select(k => new { k.Id, k.Kundennummer, k.Firmenname, k.ArchiviertAm }).ToListAsync(ct);
        return kunden
            .Select(k => new AnfrageDublette(k.Id, k.Kundennummer, k.Firmenname, k.ArchiviertAm is not null,
                treffer[k.Id].Punkte, treffer[k.Id].Grund))
            .OrderByDescending(d => d.Uebereinstimmung).ThenBy(d => d.Firmenname)
            .ToList();
    }
}
