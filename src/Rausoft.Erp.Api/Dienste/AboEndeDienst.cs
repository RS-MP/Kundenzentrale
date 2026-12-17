using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vorgaenge;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Kündigung oder Ende eines Abos stößt einen Vorgang an, damit der Kunde in der Shared Cloud
/// deaktiviert wird (MP 15.12.2026). Vorlage ist der Vorgangstyp mit dem Haken
/// <see cref="Vorgangstyp.BeiAboEnde"/>; gibt es keinen, wird einmalig „Abo beendet“ mit dem einen
/// Schritt „Kunde in der Shared Cloud deaktivieren“ angelegt — danach ist er normale Vorlagenpflege.
/// Die Schritte starten am Tag nach dem Ende des Abos, nicht früher. Kein Odoo-Zugriff.
/// </summary>
public class AboEndeDienst(ErpDbContext db)
{
    public const string StandardName = "Abo beendet";
    public const string StandardSchritt = "Kunde in der Shared Cloud deaktivieren";

    /// <summary>
    /// Legt den Vorgang zum Ende an und hängt ihn ans Abo. Speichert selbst (der Vorgang braucht
    /// seine Nummer für den Strang). Hat das Abo schon einen Vorgang zum Ende, bleibt es bei ihm.
    /// </summary>
    /// <returns>Fehlertext, wenn kein Vorgang angelegt werden konnte; sonst <c>null</c>.</returns>
    public async Task<string?> VorgangAnlegenAsync(Abo abo, DateOnly ende, string? grund, int? ich, CancellationToken ct)
    {
        if (abo.EndeVorgangId is not null)
            return null;
        var (typ, fehler) = await TypAsync(ich, ct);
        if (typ is null)
            return fehler;

        var heute = DateOnly.FromDateTime(DateTime.Now);
        // Deaktiviert wird erst, wenn das Abo zu Ende ist — die Fristen der Schritte zählen ab dem Tag danach
        var start = ende.AddDays(1) > heute ? ende.AddDays(1) : heute;
        var schritte = VorgangsLogik.SchritteErzeugen(typ.Schritte, new HashSet<int>(), [], [], start);
        if (schritte.Count == 0 || schritte.All(s => s.Status == AufgabenStatus.Entfallen))
            return $"Der Vorgangstyp „{typ.Name}“ hat keinen Schritt, der ohne Bedingung gilt — bitte unter Vorgangstypen prüfen.";

        var jetzt = DateTime.UtcNow;
        var titel = VorgangsHilfen.Kuerzen($"{(abo.Probe ? "PROBE — " : "")}{typ.Name}: Abo {abo.Nummer}", 200);
        var vorgang = new Vorgang
        {
            KundeId = abo.KundeId,
            // Über die Navigation: Ein eben erst angelegter Typ hat seine Nummer noch nicht
            Vorgangstyp = typ,
            VorgangstypStand = typ.Stand,
            Titel = titel,
            Hinweis = Hinweis(abo, ende),
            Start = start,
            ErstelltAm = jetzt,
            ErstelltVonId = ich,
            StrangSchluessel = "vorgang:neu",
            StrangName = titel,
        };
        foreach (var s in schritte)
        {
            s.KundeId = abo.KundeId;
            s.Art = "Vorgang";
            s.ErstelltAm = jetzt;
            s.ErstelltVonId = ich;
            vorgang.Schritte.Add(s);
        }

        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        db.Vorgaenge.Add(vorgang);
        abo.EndeVorgang = vorgang;
        await db.SaveChangesAsync(ct);
        vorgang.StrangSchluessel = $"vorgang:{vorgang.Id}";
        foreach (var s in vorgang.Schritte)
        {
            s.StrangSchluessel = vorgang.StrangSchluessel;
            s.Bezug = vorgang.StrangName;
        }
        VorgangsProtokoll.Verlauf(db, vorgang, ich, $"Vorgang angelegt: {titel}",
            $"Abo {abo.Nummer} endet am {ende:dd.MM.yyyy}{(string.IsNullOrWhiteSpace(grund) ? "" : $" — {grund}")}\n" +
            $"Vorlage „{typ.Name}“, Stand {typ.Stand}{(ich is null ? " (automatisch)" : "")}",
            AktivitaetsStufe.Meilenstein);
        await db.SaveChangesAsync(ct);
        if (tx is not null)
            await tx.CommitAsync(ct);
        return null;
    }

    /// <summary>Hinweis, der überall am Vorgang steht: wann frühestens deaktiviert wird — und dass ein Probe-Abo nichts auslöst.</summary>
    public static string Hinweis(Abo abo, DateOnly ende) => abo.Probe
        ? $"PROBE — NICHTS DEAKTIVIEREN. Das Probe-Abo {abo.Nummer} dient zum Durchspielen; es endet am {ende:dd.MM.yyyy}."
        : $"Abo {abo.Nummer} endet am {ende:dd.MM.yyyy} — erst danach deaktivieren. Vorher prüfen, ob der Kunde ein weiteres laufendes Abo hat.";

    /// <summary>Kündigung zurückgenommen: Der Vorgang bleibt stehen, sagt aber überall, dass nichts mehr zu tun ist.</summary>
    public async Task ZuruecknehmenAsync(Abo abo, int? ich, CancellationToken ct)
    {
        if (abo.EndeVorgangId is not { } vorgangId)
            return;
        var vorgang = await db.Vorgaenge.Include(v => v.Schritte).FirstOrDefaultAsync(v => v.Id == vorgangId, ct);
        abo.EndeVorgangId = null;
        if (vorgang is null || vorgang.AbgeschlossenAm is not null)
            return;
        vorgang.Hinweis = $"KÜNDIGUNG ZURÜCKGENOMMEN — NICHTS DEAKTIVIEREN. Das Abo {abo.Nummer} läuft weiter.";
        foreach (var s in vorgang.Schritte.Where(s => s.Status is not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen)))
        {
            s.Status = AufgabenStatus.Entfallen;
            s.EntfallenGrund = VorgangsLogik.GrundEntfernt;
        }
        VorgangsProtokoll.Verlauf(db, vorgang, ich, $"Kündigung zurückgenommen — offene Schritte entfallen: {vorgang.Titel}");
        VorgangsProtokoll.Abschluss(db, vorgang, ich);
    }

    private async Task<(Vorgangstyp? Typ, string? Fehler)> TypAsync(int? ich, CancellationToken ct)
    {
        var typ = await db.Vorgangstypen.Include(t => t.Schritte).FirstOrDefaultAsync(t => t.BeiAboEnde && t.Aktiv, ct);
        if (typ is not null)
            return (typ, null);

        // Noch kein Typ markiert: den Standard einmalig anlegen. Zuständig ist die Technik, sonst der Support.
        var bereiche = await db.Bereiche.Where(b => b.Aktiv).ToListAsync(ct);
        var rollen = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv && m.BereichId != null)
            .Select(m => new { m.BereichId, m.Rollen }).ToListAsync(ct);
        var bereich = bereiche.FirstOrDefault(b => b.Name.Contains("Technik", StringComparison.CurrentCultureIgnoreCase))
            ?? bereiche.FirstOrDefault(b => b.Name == BereichsAufgabe.Fuer(MitarbeiterRolle.Support,
                bereiche.Select(x => new BereichsAufgabe.Bereichsstand(x.Name, rollen.Where(r => r.BereichId == x.Id).Select(r => r.Rollen).ToList())),
                "Support", "Technik"));
        if (bereich is null)
            return (null, "Es gibt keinen Bereich für die Deaktivierung. Bitte unter Vorgangstypen einen Typ anlegen und „wird von selbst angelegt, wenn ein Abo gekündigt wird oder endet“ ankreuzen.");

        var name = StandardName;
        for (var nr = 2; await db.Vorgangstypen.AnyAsync(t => t.Name == name, ct); nr++)
            name = $"{StandardName} {nr}";
        typ = new Vorgangstyp
        {
            Name = name,
            Beschreibung = "Kündigung oder Ende eines Abos: Kunde in der Shared Cloud deaktivieren",
            BeiAboEnde = true,
            GeaendertAm = DateTime.UtcNow,
            GeaendertVonId = ich,
            Schritte =
            [
                new VorgangstypSchritt { Nr = 1, Titel = StandardSchritt, BereichId = bereich.Id, FristTage = 3, },
            ],
        };
        db.Vorgangstypen.Add(typ);
        return (typ, null);
    }
}
