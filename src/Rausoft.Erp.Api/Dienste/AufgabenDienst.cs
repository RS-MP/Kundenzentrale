using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Gemeinsames für Akte und „Meine Aufgaben“: wer handelt, was er an der Aufgabe darf
/// (<see cref="AufgabenRegeln"/>), und der Verlauf an der Aufgabe samt „Neu“-Kennzeichen für
/// Ersteller und Zuständigen.
/// </summary>
public class AufgabenDienst(ErpDbContext db, AngemeldeterMitarbeiter angemeldet)
{
    private const int MaxText = 4000;

    private AufgabenBetrachter? _betrachter;

    public async Task<AufgabenBetrachter> BetrachterAsync(CancellationToken ct)
    {
        if (_betrachter is { } b)
            return b;
        var ich = await angemeldet.IdAsync(ct);
        var bereich = ich is null ? null
            : await db.Mitarbeiter.Where(m => m.Id == ich).Select(m => m.BereichId).FirstOrDefaultAsync(ct);
        b = new AufgabenBetrachter(ich, bereich, await angemeldet.HatRolleAsync(MitarbeiterRolle.Admin, ct));
        _betrachter = b;
        return b;
    }

    public async Task<AufgabenLage> LageAsync(Aufgabe a, CancellationToken ct)
    {
        var personBereich = a.ZustaendigId is { } p
            ? await db.Mitarbeiter.Where(m => m.Id == p).Select(m => m.BereichId).FirstOrDefaultAsync(ct)
            : null;
        return new AufgabenLage(a.VorgangId, a.OdooId, a.ErstelltVonId, a.ZustaendigId, a.ZustaendigBereichId, personBereich);
    }

    public static AufgabeRechte Rechte(AufgabenLage lage, AufgabenBetrachter b, bool erledigt) => new(
        Auftrag: !erledigt && AufgabenRegeln.DarfAuftragAendern(lage, b),
        Steuern: !erledigt && AufgabenRegeln.DarfSteuern(lage, b),
        Erledigen: AufgabenRegeln.DarfErledigen(lage, b),
        Uebernehmen: !erledigt && AufgabenRegeln.DarfUebernehmen(lage, b),
        Loeschen: AufgabenRegeln.DarfLoeschen(lage, b),
        Zurueckgeben: !erledigt && AufgabenRegeln.DarfZurueckgeben(lage, b),
        Notiz: AufgabenRegeln.DarfNotiz(lage, b));

    /// <summary>Gibt es an der Aufgabe etwas, das der Betrachter noch nicht gesehen hat?</summary>
    public static bool NeuFuer(AufgabenLage lage, AufgabenBetrachter b, bool erledigt, DateTime? fuerErsteller, DateTime? fuerZustaendig) =>
        b.Id is not null
        && ((fuerErsteller is not null && lage.ErstelltVonId == b.Id)
            || (fuerZustaendig is not null && !erledigt && AufgabenRegeln.IstZustaendig(lage, b)));

    /// <summary>
    /// Hält im Verlauf der Aufgabe fest, was passiert ist, und kennzeichnet sie für die jeweils
    /// andere Seite als „Neu“. Wer selbst handelt, hat den Stand gesehen — sein Kennzeichen erlischt.
    /// Aufruf nach der Änderung an der Aufgabe, vor dem Speichern.
    /// </summary>
    public void Vermerken(Aufgabe a, AufgabenBetrachter b, AufgabenEreignisArt art, string text)
    {
        var jetzt = DateTime.UtcNow;
        db.AufgabenEreignisse.Add(new AufgabenEreignis
        {
            Aufgabe = a,
            Zeitpunkt = jetzt,
            MitarbeiterId = b.Id,
            Art = art,
            Text = text.Length > MaxText ? text[..MaxText] + " …" : text,
        });

        if (a.ErstelltVonId is not null && a.ErstelltVonId == b.Id)
            a.NeuesFuerErstellerSeit = null;
        else if (a.ErstelltVonId is not null)
            a.NeuesFuerErstellerSeit ??= jetzt;

        var akteurIstZustaendig = b.Id is not null
            && (a.ZustaendigId == b.Id
                || (a.ZustaendigId is null && a.ZustaendigBereichId is not null && a.ZustaendigBereichId == b.BereichId));
        if (akteurIstZustaendig || a.Status == AufgabenStatus.Erledigt)
            a.NeuesFuerZustaendigSeit = null;
        else
            a.NeuesFuerZustaendigSeit ??= jetzt;
    }

    /// <summary>„Gesehen“: löscht die Kennzeichen, die den Betrachter betreffen.</summary>
    public void Gesehen(Aufgabe a, AufgabenLage lage, AufgabenBetrachter b)
    {
        if (b.Id is null)
            return;
        if (a.ErstelltVonId == b.Id)
            a.NeuesFuerErstellerSeit = null;
        if (AufgabenRegeln.IstZustaendig(lage, b))
            a.NeuesFuerZustaendigSeit = null;
    }

    /// <summary>Zuständigkeit als Text für den Verlauf: Name der Person oder „Pool …“.</summary>
    public async Task<string> ZustaendigTextAsync(int? personId, int? bereichId, string? name, CancellationToken ct)
    {
        if (personId is { } p)
            return await db.Mitarbeiter.Where(m => m.Id == p).Select(m => m.Anzeigename).FirstOrDefaultAsync(ct) ?? "unbekannt";
        if (bereichId is { } b)
            return "Pool " + (await db.Bereiche.Where(x => x.Id == b).Select(x => x.Name).FirstOrDefaultAsync(ct) ?? "unbekannt");
        return name ?? "niemand";
    }

    /// <summary>Verlauf mehrerer Aufgaben in einer Abfrage, je Aufgabe das Neueste zuerst.</summary>
    public async Task<ILookup<int, AufgabeEreignisEintrag>> VerlaufAsync(IReadOnlyCollection<int> aufgabeIds, CancellationToken ct)
    {
        if (aufgabeIds.Count == 0)
            return Array.Empty<AufgabeEreignisEintrag>().ToLookup(_ => 0);
        var roh = await db.AufgabenEreignisse.AsNoTracking()
            .Where(e => aufgabeIds.Contains(e.AufgabeId))
            .OrderByDescending(e => e.Zeitpunkt).ThenByDescending(e => e.Id)
            .Select(e => new { e.AufgabeId, e.Zeitpunkt, Von = e.Mitarbeiter != null ? e.Mitarbeiter.Anzeigename : null, e.Art, e.Text })
            .ToListAsync(ct);
        return roh.ToLookup(e => e.AufgabeId, e => new AufgabeEreignisEintrag(e.Zeitpunkt, e.Von, ArtText(e.Art), e.Text));
    }

    public static string ArtText(AufgabenEreignisArt art) => art switch
    {
        AufgabenEreignisArt.AuftragGeaendert => "Auftrag geändert",
        AufgabenEreignisArt.TerminVerschoben => "Termin verschoben",
        AufgabenEreignisArt.Weitergegeben => "Weitergegeben",
        AufgabenEreignisArt.Uebernommen => "Übernommen",
        AufgabenEreignisArt.Zurueckgegeben => "Zurückgegeben",
        AufgabenEreignisArt.Erledigt => "Erledigt",
        AufgabenEreignisArt.WiederGeoeffnet => "Wieder geöffnet",
        _ => "Notiz",
    };
}
