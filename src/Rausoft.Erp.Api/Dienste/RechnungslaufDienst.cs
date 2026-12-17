using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Rechnungslauf im Schatten und Belege (ANFORDERUNGEN.md): rechnet zu einem Stichtag für die
/// eigenen Abos, was zu berechnen ist (<see cref="Abrechnung"/>), nimmt die bestellten
/// Einmalangebote dazu und erzeugt daraus Probe-Rechnungen — ohne Nummer, ohne Versand an Kunden
/// oder DATEV. Erst der Lauf schiebt den Abrechnungszeitraum weiter und zieht die Bestellnummer für
/// den neuen Zeitraum nach. Ein Lauf lässt sich zurücknehmen, bis er festgeschrieben ist; danach
/// korrigieren nur noch Gutschrift und Storno (<see cref="Belegregeln"/>). Abos aus Odoo fasst der
/// Dienst nicht an: Sie führt bis zum Stichtag der Umstellung Odoo. Kein Odoo-Zugriff.
/// </summary>
public class RechnungslaufDienst(ErpDbContext db)
{
    /// <param name="Abo">Leer bei der Rechnung zu einem Einmalangebot.</param>
    private sealed record Plan(Abo? Abo, Kunde Kunde, Rechnung Rechnung, Abrechnung.Ergebnis? Ergebnis, List<Angebot> Einmalige);

    public async Task<RechnungslaufVorschau> VorschauAsync(DateOnly stichtag, CancellationToken ct)
    {
        var (plaene, zurueck, hinweise) = await PlanenAsync(stichtag, verfolgen: false, ct);
        var rechnungen = plaene.Select(p => Ansicht(p.Rechnung, p.Kunde.Firmenname, p.Kunde.Kundennummer, stichtag) with
        {
            AngebotId = p.Abo is null ? p.Einmalige[0].Id : null,
            AngebotKennung = p.Abo is null ? AngebotRegeln.Kennung(p.Einmalige[0].Nummer, p.Einmalige[0].ProbeNr) : null,
        }).ToList();
        return new RechnungslaufVorschau(stichtag, rechnungen, zurueck, hinweise, rechnungen.Sum(r => r.Netto));
    }

    /// <returns>Id des Laufs — oder ein Fehlertext, wenn es nichts zu berechnen gibt.</returns>
    public async Task<(int? LaufId, string? Fehler)> ErzeugenAsync(DateOnly stichtag, int? ich, CancellationToken ct)
    {
        var (plaene, _, _) = await PlanenAsync(stichtag, verfolgen: true, ct);
        if (plaene.Count == 0)
            return (null, "Zu diesem Stichtag ist nichts zu berechnen.");

        var lauf = new Rechnungslauf { Stichtag = stichtag, ErstelltAm = DateTime.UtcNow, ErstelltVonId = ich };
        var probeNr = await NaechsteProbeNrAsync(ct);
        foreach (var plan in plaene)
        {
            var rechnung = plan.Rechnung;
            rechnung.ProbeNr = probeNr++;
            rechnung.ErstelltAm = DateTime.UtcNow;
            foreach (var angebot in plan.Einmalige)
                angebot.EinmaligBerechnet = true;
            lauf.Rechnungen.Add(rechnung);
            if (plan.Abo is not { } abo || plan.Ergebnis is not { } e)
                continue;

            rechnung.VorherNaechsteVerlaengerung = abo.NaechsteVerlaengerung;
            rechnung.VorherAbgerechnetBis = abo.AbgerechnetBis;
            rechnung.VorherBestellnummer = abo.Bestellnummer;
            rechnung.VorherFolgeBestellnummer = abo.FolgeBestellnummer;

            // Der Stand je Position: Daran erkennt der nächste Lauf, was schon berechnet ist
            foreach (var zeile in e.Zeilen)
                abo.Positionen.First(p => p.Id == zeile.PositionId).AbgerechnetBis = zeile.NeuAbgerechnetBis;
            abo.AbgerechnetBis = e.AbgerechnetBis;
            if (e.NeuerZeitraum)
            {
                abo.NaechsteVerlaengerung = abo.NaechsteVerlaengerung!.Value.AddMonths(abo.IntervallMonate > 0 ? abo.IntervallMonate : 12);
                // Eine Bestellnummer, die nicht dauerhaft gilt, gehört zum abgelaufenen Zeitraum — jetzt gilt die neue (oder keine)
                if (!abo.BestellnummerDauerhaft)
                    abo.Bestellnummer = string.IsNullOrWhiteSpace(abo.FolgeBestellnummer) ? null : abo.FolgeBestellnummer;
                abo.FolgeBestellnummer = null;
                abo.BestellungPausiertBis = null;
            }
            abo.Protokoll.Add(new AboProtokoll
            {
                Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich,
                Text = $"Probe-Rechnung {rechnung.ProbeNr} im Rechnungslauf zum {stichtag:dd.MM.yyyy}" +
                       (rechnung.LeistungVon is { } von && rechnung.LeistungBis is { } bis ? $" für {von:dd.MM.yyyy}–{bis:dd.MM.yyyy}" : "") +
                       (e.NeuerZeitraum ? $" — neuer Zeitraum, nächste Verlängerung am {abo.NaechsteVerlaengerung:dd.MM.yyyy}" : ""),
            });
        }
        db.Rechnungslaeufe.Add(lauf);
        await db.SaveChangesAsync(ct);
        return (lauf.Id, null);
    }

    /// <summary>
    /// Nimmt einen Lauf zurück: Die Abos stehen wieder wie vorher, die Rechnungen sind weg.
    /// Geht nur, solange der Lauf nicht festgeschrieben ist und zu keinem seiner Abos eine jüngere
    /// Rechnung existiert.
    /// </summary>
    public async Task<string?> ZuruecknehmenAsync(int laufId, int? ich, CancellationToken ct)
    {
        var lauf = await db.Rechnungslaeufe.Include(l => l.Rechnungen).ThenInclude(r => r.Positionen)
            .FirstOrDefaultAsync(l => l.Id == laufId, ct);
        if (lauf is null)
            return "Diesen Lauf gibt es nicht (mehr).";
        if (lauf.Rechnungen.Any(r => !string.IsNullOrWhiteSpace(r.Nummer)))
            return "Ein Lauf mit Rechnungsnummern lässt sich nicht zurücknehmen.";
        if (lauf.Rechnungen.Any(r => r.FestgeschriebenAm is not null))
            return "Der Lauf ist festgeschrieben — korrigieren lässt sich jetzt nur noch mit Gutschrift oder Storno an der Rechnung.";
        var aboIds = lauf.Rechnungen.Where(r => r.AboId != null).Select(r => r.AboId!.Value).ToList();
        if (await db.Rechnungen.AnyAsync(r => r.AboId != null && aboIds.Contains(r.AboId.Value) && r.RechnungslaufId > laufId, ct))
            return "Zu mindestens einem Abo dieses Laufs gibt es schon eine jüngere Rechnung — bitte zuerst den jüngeren Lauf zurücknehmen.";

        foreach (var rechnung in lauf.Rechnungen)
            await StandZuruecksetzenAsync(rechnung,
                $"Probe-Rechnung {rechnung.ProbeNr} zurückgenommen (Rechnungslauf zum {lauf.Stichtag:dd.MM.yyyy})", ich, ct);
        db.Rechnungslaeufe.Remove(lauf);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Schreibt alle Rechnungen eines Laufs fest: Sie sind ab dann unveränderlich, der Lauf lässt
    /// sich nicht mehr zurücknehmen. Vor dem Stichtag der Umstellung bleiben es Probe-Rechnungen
    /// ohne Nummer; die Rechnungsnummer kommt später an genau dieser Stelle dazu.
    /// </summary>
    public async Task<string?> FestschreibenAsync(int laufId, int? ich, CancellationToken ct)
    {
        var rechnungen = await db.Rechnungen.Where(r => r.RechnungslaufId == laufId).ToListAsync(ct);
        if (rechnungen.Count == 0)
            return "Diesen Lauf gibt es nicht (mehr).";
        var offene = rechnungen.Where(r => r.FestgeschriebenAm is null).ToList();
        if (offene.Count == 0)
            return "Der Lauf ist schon festgeschrieben.";
        foreach (var rechnung in offene)
        {
            rechnung.FestgeschriebenAm = DateTime.UtcNow;
            rechnung.FestgeschriebenVonId = ich;
        }
        await NummernVergebenAsync(offene, ct);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return NummerVergeben;
        }
        return null;
    }

    /// <summary>
    /// Storniert eine festgeschriebene Rechnung ganz: ein eigener Beleg mit den Gegenbeträgen.
    /// Mit <paramref name="neuBerechnen"/> stehen Abo und Einmalangebot danach wieder wie vor der
    /// Rechnung — der nächste Lauf berechnet neu. Das geht nur bei der jüngsten Rechnung des Abos.
    /// </summary>
    public async Task<(int? Id, string? Fehler)> StornierenAsync(int id, string? grund, bool neuBerechnen, int? ich, CancellationToken ct)
    {
        var original = await db.Rechnungen.Include(r => r.Positionen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (original is null)
            return (null, "Diese Rechnung gibt es nicht (mehr).");
        var hatBelege = await db.Rechnungen.AnyAsync(r => r.BezugRechnungId == id, ct);
        if (Belegregeln.StornoPruefen(original, hatBelege) is { } fehler)
            return (null, fehler);
        if (grund?.Trim().Length > 500)
            return (null, "Der Grund ist zu lang (höchstens 500 Zeichen).");
        if (neuBerechnen && !await NeuBerechnenMoeglichAsync(original, ct))
            return (null, "Neu berechnen geht nur bei der jüngsten Rechnung des Abos — zu diesem Abo gibt es schon eine jüngere.");

        var storno = Belegregeln.Storno(original, DateOnly.FromDateTime(DateTime.Now), grund);
        await FertigstellenAsync(storno, ich, ct);
        var text = $"{Kennung(storno.Nummer, storno.ProbeNr, storno.Art)} zu {Kennung(original.Nummer, original.ProbeNr, original.Art)}" +
                   (storno.Grund is null ? "" : $" — {storno.Grund}");
        if (neuBerechnen)
            await StandZuruecksetzenAsync(original, text + " — der nächste Rechnungslauf berechnet neu", ich, ct);
        else
            await ProtokollAsync(original.AboId, text, ich, ct);
        db.Rechnungen.Add(storno);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (null, NummerVergeben);
        }
        return (storno.Id, null);
    }

    /// <summary>Schreibt gewählte Zeilen einer festgeschriebenen Rechnung ganz oder zum Teil gut — ein eigener Beleg.</summary>
    public async Task<(int? Id, string? Fehler)> GutschreibenAsync(int id, string? grund, List<GutschriftZeileDaten> zeilen, int? ich, CancellationToken ct)
    {
        var original = await db.Rechnungen.Include(r => r.Positionen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (original is null)
            return (null, "Diese Rechnung gibt es nicht (mehr).");
        var belege = await db.Rechnungen.Where(r => r.BezugRechnungId == id).Select(r => new { r.Art, r.Netto }).ToListAsync(ct);
        var gewaehlt = (zeilen ?? []).Select(z => new Belegregeln.GutschriftZeile(z.Nr, z.Betrag)).ToList();
        if (Belegregeln.GutschriftPruefen(original, gewaehlt, belege.Select(b => b.Netto), belege.Any(b => b.Art == RechnungArt.Storno)) is { } fehler)
            return (null, fehler);
        if (string.IsNullOrWhiteSpace(grund))
            return (null, "Bitte den Grund der Gutschrift eintragen — er steht auf dem Beleg.");
        if (grund.Trim().Length > 500)
            return (null, "Der Grund ist zu lang (höchstens 500 Zeichen).");

        var gutschrift = Belegregeln.Gutschrift(original, DateOnly.FromDateTime(DateTime.Now), grund, gewaehlt);
        await FertigstellenAsync(gutschrift, ich, ct);
        await ProtokollAsync(original.AboId,
            $"{Kennung(gutschrift.Nummer, gutschrift.ProbeNr, gutschrift.Art)} zu {Kennung(original.Nummer, original.ProbeNr, original.Art)} — {gutschrift.Grund}", ich, ct);
        db.Rechnungen.Add(gutschrift);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return (null, NummerVergeben);
        }
        return (gutschrift.Id, null);
    }

    /// <summary>
    /// Löscht eine Probe-Rechnung zu einem Einmalangebot samt ihren Gutschriften und ihrem Storno —
    /// zum Aufräumen nach dem Durchspielen. Rechnungen zu einem Abo gehen mit dem Probe-Abo.
    /// </summary>
    public async Task<string?> ProbeLoeschenAsync(int id, CancellationToken ct)
    {
        var rechnung = await db.Rechnungen.Include(r => r.Positionen).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rechnung is null)
            return "Diese Rechnung gibt es nicht (mehr).";
        if (!Belegregeln.IstProbe(rechnung.Nummer))
            return "Eine Rechnung mit echter Nummer lässt sich nicht löschen.";
        if (rechnung.Art != RechnungArt.Rechnung)
            return "Gutschrift und Storno gehen mit ihrer Rechnung — bitte die Rechnung löschen.";
        if (rechnung.AboId is not null)
            return "Die Probe-Rechnungen eines Abos gehen mit dem Probe-Abo — bitte das Probe-Abo löschen.";

        var belege = await db.Rechnungen.Where(r => r.BezugRechnungId == id).ToListAsync(ct);
        if (belege.Any(b => !Belegregeln.IstProbe(b.Nummer)))
            return "Zu dieser Rechnung gibt es Belege mit Nummer — sie lässt sich nicht löschen.";
        // Das Einmalangebot gilt wieder als nicht berechnet — es sei denn, es steht (nach einem Storno mit
        // „neu berechnen“) schon auf einer neuen Rechnung
        var angebotIds = rechnung.Positionen.Where(p => p.AngebotId != null).Select(p => p.AngebotId!.Value).Distinct().ToList();
        var woanders = await db.RechnungPositionen.Where(p => p.RechnungId != id && p.AngebotId != null && angebotIds.Contains(p.AngebotId.Value))
            .Select(p => p.AngebotId!.Value).Distinct().ToListAsync(ct);
        foreach (var angebot in await db.Angebote.Where(a => angebotIds.Contains(a.Id) && !woanders.Contains(a.Id)).ToListAsync(ct))
            angebot.EinmaligBerechnet = false;
        db.Rechnungen.RemoveRange(belege);
        db.Rechnungen.Remove(rechnung);
        if (rechnung.RechnungslaufId is { } laufId && !await db.Rechnungen.AnyAsync(r => r.RechnungslaufId == laufId && r.Id != id, ct)
            && await db.Rechnungslaeufe.FirstOrDefaultAsync(l => l.Id == laufId, ct) is { } lauf)
            db.Rechnungslaeufe.Remove(lauf);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Beim Storno „neu berechnen“: Zu dem Abo gibt es keine jüngere Rechnung aus einem Lauf.</summary>
    public async Task<bool> NeuBerechnenMoeglichAsync(Rechnung original, CancellationToken ct) =>
        original.RechnungslaufId is not null
        && (original.AboId is not { } aboId
            || !await db.Rechnungen.AnyAsync(r => r.AboId == aboId && r.Art == RechnungArt.Rechnung && r.Id > original.Id, ct));

    /// <summary>Gutschrift und Storno entstehen fertig: mit laufender Probe-Nummer und sofort festgeschrieben.</summary>
    private async Task FertigstellenAsync(Rechnung beleg, int? ich, CancellationToken ct)
    {
        beleg.ProbeNr = await NaechsteProbeNrAsync(ct);
        beleg.ErstelltAm = DateTime.UtcNow;
        beleg.FestgeschriebenAm = DateTime.UtcNow;
        beleg.FestgeschriebenVonId = ich;
        await NummernVergebenAsync([beleg], ct);
    }

    private const string NummerVergeben = "Gleichzeitig wurde an anderer Stelle eine Belegnummer vergeben — bitte noch einmal versuchen.";

    /// <summary>
    /// Vergibt die Belegnummern aus dem Nummernkreis des Jahres (<see cref="Belegregeln.NummernPraefix"/>) —
    /// lückenlos, weil Zähler und Belege mit demselben Speichern geschrieben werden. Das Speichern
    /// macht der Aufrufer; trifft es auf eine gleichzeitige Vergabe, scheitert es als Ganzes.
    /// </summary>
    private async Task NummernVergebenAsync(IEnumerable<Rechnung> belege, CancellationToken ct)
    {
        foreach (var jahr in belege.Where(b => string.IsNullOrWhiteSpace(b.Nummer)).GroupBy(b => b.Rechnungsdatum.Year).OrderBy(g => g.Key))
        {
            var schluessel = Belegregeln.NummernkreisSchluessel(jahr.Key);
            var kreis = await db.Nummernkreise.FirstOrDefaultAsync(n => n.Schluessel == schluessel, ct);
            if (kreis is null)
            {
                kreis = new Domain.Shared.Nummernkreis
                {
                    Schluessel = schluessel, Praefix = Belegregeln.NummernPraefix(jahr.Key), Format = Belegregeln.NummernFormat, NaechsterWert = 1,
                };
                db.Nummernkreise.Add(kreis);
            }
            foreach (var beleg in jahr.OrderBy(b => b.ProbeNr).ThenBy(b => b.Id))
                beleg.Nummer = kreis.Formatieren(kreis.NaechsterWert++);
        }
    }

    private async Task<int> NaechsteProbeNrAsync(CancellationToken ct) =>
        (await db.Rechnungen.MaxAsync(r => (int?)r.ProbeNr, ct) ?? 0) + 1;

    private async Task ProtokollAsync(int? aboId, string text, int? ich, CancellationToken ct)
    {
        if (aboId is { } id && await db.Abos.IgnoreQueryFilters().FirstOrDefaultAsync(a => a.Id == id, ct) is { } abo)
            abo.Protokoll.Add(new AboProtokoll { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Text = text });
    }

    /// <summary>
    /// Stellt Abo und Einmalangebote auf den Stand vor dieser Rechnung zurück: Abrechnungsstand,
    /// Verlängerungstermin, Bestellnummern — und die einmaligen Positionen gelten wieder als nicht
    /// berechnet. Gespeichert wird beim Aufrufer.
    /// </summary>
    private async Task StandZuruecksetzenAsync(Rechnung rechnung, string protokoll, int? ich, CancellationToken ct)
    {
        var angebotIds = rechnung.Positionen.Where(p => p.AngebotId != null).Select(p => p.AngebotId!.Value).Distinct().ToList();
        foreach (var angebot in await db.Angebote.Where(a => angebotIds.Contains(a.Id)).ToListAsync(ct))
            angebot.EinmaligBerechnet = false;
        if (rechnung.AboId is not { } aboId
            || await db.Abos.IgnoreQueryFilters().Include(a => a.Positionen).FirstOrDefaultAsync(a => a.Id == aboId, ct) is not { } abo)
            return;
        abo.NaechsteVerlaengerung = rechnung.VorherNaechsteVerlaengerung;
        abo.AbgerechnetBis = rechnung.VorherAbgerechnetBis;
        abo.Bestellnummer = rechnung.VorherBestellnummer;
        abo.FolgeBestellnummer = rechnung.VorherFolgeBestellnummer;
        foreach (var zeile in rechnung.Positionen.Where(z => z.AboPositionId != null))
            if (abo.Positionen.FirstOrDefault(p => p.Id == zeile.AboPositionId) is { } position)
                position.AbgerechnetBis = zeile.VorherAbgerechnetBis;
        if (protokoll.Length > 0)
            abo.Protokoll.Add(new AboProtokoll { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Text = protokoll });
    }

    private async Task<(List<Plan> Plaene, List<RechnungZurueckgehalten> Zurueckgehalten, List<string> Hinweise)> PlanenAsync(
        DateOnly stichtag, bool verfolgen, CancellationToken ct)
    {
        // Nur eigene Abos — der Filter für Probe-Abos ist hier aufgehoben, weil es vor dem Stichtag gerade sie sind
        var abfrage = db.Abos.IgnoreQueryFilters().Include(a => a.Kunde).Include(a => a.Positionen)
            .Where(a => a.Probe && a.Status == AboStatus.Laufend && a.Beginn != null && a.NaechsteVerlaengerung != null);
        var abos = await (verfolgen ? abfrage : abfrage.AsNoTracking()).OrderBy(a => a.Kunde!.Firmenname).ThenBy(a => a.Id).ToListAsync(ct);
        var ids = abos.Select(a => a.Id).ToList();
        var angebotAbfrage = db.Angebote.Include(a => a.Positionen)
            .Where(a => a.BestelltAm != null && !a.EinmaligBerechnet && a.AboId != null && ids.Contains(a.AboId.Value)
                        && a.Positionen.Any(p => p.Einmalig));
        var einmalAngebote = (await (verfolgen ? angebotAbfrage : angebotAbfrage.AsNoTracking()).ToListAsync(ct)).ToLookup(a => a.AboId!.Value);
        // Die Rechnung spricht die Sprache des Angebots, aus dem das Abo entstanden ist
        var sprachen = (await db.Angebote.AsNoTracking().Where(a => a.AboId != null && ids.Contains(a.AboId.Value) && a.Art == AngebotArt.Neu)
                .Select(a => new { AboId = a.AboId!.Value, a.Sprache }).ToListAsync(ct))
            .GroupBy(x => x.AboId).ToDictionary(g => g.Key, g => g.First().Sprache);

        var plaene = new List<Plan>();
        var zurueck = new List<RechnungZurueckgehalten>();
        var hinweise = new List<string>();
        foreach (var abo in abos)
        {
            var e = Abrechnung.Berechnen(
                new Abrechnung.AboStand(abo.Beginn!.Value, abo.NaechsteVerlaengerung!.Value, abo.IntervallMonate, abo.AbgerechnetBis, abo.Ende,
                    abo.Verlaengerung, abo.FolgeBestellnummer, abo.Preisangabe),
                abo.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id)
                    .Select(p => new Abrechnung.PositionStand(p.Id, p.Menge, p.Einzelpreis, p.GueltigAb, p.GueltigBis, p.AbgerechnetBis)),
                stichtag);
            if (e.Zurueckgehalten is { } grund)
                zurueck.Add(new RechnungZurueckgehalten(abo.Id, abo.Nummer, abo.KundeId, abo.Kunde!.Firmenname, grund));
            // Vor dem Beginn des Abos wird nichts berechnet — auch nichts Einmaliges
            if (e.AbgerechnetBis is null)
                continue;
            if (e.OhnePreis > 0)
                hinweise.Add($"Abo {abo.Nummer} ({abo.Kunde!.Firmenname}): {e.OhnePreis} {(e.OhnePreis == 1 ? "Position hat" : "Positionen haben")} keinen Preis und {(e.OhnePreis == 1 ? "fehlt" : "fehlen")} in der Rechnung.");

            var einmalige = einmalAngebote[abo.Id].OrderBy(a => a.Id).ToList();
            if (e.Zeilen.Count == 0 && einmalige.Count == 0)
                continue;

            var rechnung = new Rechnung
            {
                KundeId = abo.KundeId,
                AboId = abo.Id,
                AboNummer = abo.Nummer,
                Sprache = sprachen.GetValueOrDefault(abo.Id, AngebotRegeln.Deutsch),
                Rechnungsdatum = stichtag,
                // Für den neuen Zeitraum gilt die neue Bestellnummer, sonst die des laufenden
                Bestellnummer = AboRegeln.BestellnummerFuer(abo.Bestellnummer, abo.BestellnummerDauerhaft, abo.FolgeBestellnummer,
                    abo.NaechsteVerlaengerung, e.NeuerZeitraum ? abo.NaechsteVerlaengerung.Value : abo.NaechsteVerlaengerung.Value.AddDays(-1)),
                Kundenreferenz = abo.Kundenreferenz,
                Steuerfall = abo.Steuerfall,
                ZahlungszielTage = abo.ZahlungszielTage,
                NeuerZeitraum = e.NeuerZeitraum,
            };
            var nr = 0;
            foreach (var zeile in e.Zeilen)
            {
                var p = abo.Positionen.First(x => x.Id == zeile.PositionId);
                rechnung.Positionen.Add(new RechnungPosition
                {
                    Reihenfolge = ++nr,
                    Art = zeile.Art,
                    Bezeichnung = p.Produkt,
                    Beschreibung = p.Beschreibung,
                    Menge = p.Menge,
                    Einzelpreis = p.Einzelpreis ?? 0m,
                    Preisangabe = abo.Preisangabe,
                    Monate = zeile.Monate,
                    Von = zeile.Von,
                    Bis = zeile.Bis,
                    Betrag = zeile.Betrag,
                    AboPositionId = p.Id,
                    VorherAbgerechnetBis = p.AbgerechnetBis,
                });
            }
            EinmaligeZeilen(rechnung, einmalige, abo.Preisangabe);
            Abschliessen(rechnung);
            plaene.Add(new Plan(abo, abo.Kunde!, rechnung, e, einmalige));
        }

        // Bestellte Einmalangebote: kein Abo, eine Rechnung je Angebot — sobald die Bestellung eingetragen ist
        var grenze = stichtag.AddDays(1).ToDateTime(TimeOnly.MinValue).ToUniversalTime();
        var ohneAbo = db.Angebote.Include(a => a.Kunde).Include(a => a.Positionen)
            .Where(a => a.BestelltAm != null && a.BestelltAm < grenze && !a.EinmaligBerechnet && a.AboId == null && a.Art == AngebotArt.Neu
                        && a.Positionen.Any(p => p.Einmalig));
        foreach (var angebot in await (verfolgen ? ohneAbo : ohneAbo.AsNoTracking()).OrderBy(a => a.Kunde!.Firmenname).ThenBy(a => a.Id).ToListAsync(ct))
        {
            var rechnung = new Rechnung
            {
                KundeId = angebot.KundeId,
                Sprache = angebot.Sprache,
                Rechnungsdatum = stichtag,
                Bestellnummer = angebot.Bestellnummer,
                Kundenreferenz = angebot.Kundenreferenz,
                Steuerfall = angebot.Steuerfall,
                ZahlungszielTage = angebot.ZahlungszielTage,
            };
            var einmalige = new List<Angebot> { angebot };
            EinmaligeZeilen(rechnung, einmalige, angebot.Preisangabe);
            Abschliessen(rechnung);
            plaene.Add(new Plan(null, angebot.Kunde!, rechnung, null, einmalige));
        }
        return (plaene, zurueck, hinweise);
    }

    /// <summary>Die einmaligen Positionen der bestellten Angebote, danach je Rabatt eine eigene Zeile — wie im Angebot.</summary>
    private static void EinmaligeZeilen(Rechnung rechnung, List<Angebot> einmalige, AngebotPreisangabe preisangabe)
    {
        var nr = rechnung.Positionen.Count;
        foreach (var angebot in einmalige)
            foreach (var p in angebot.Positionen.Where(p => p.Einmalig).OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id))
                rechnung.Positionen.Add(new RechnungPosition
                {
                    Reihenfolge = ++nr,
                    Art = RechnungZeile.Einmalig,
                    Bezeichnung = p.Bezeichnung,
                    Beschreibung = p.Beschreibung,
                    Menge = p.Menge,
                    Einzelpreis = p.Einzelpreis,
                    Preisangabe = preisangabe,
                    Betrag = AngebotRegeln.Betrag(p.Menge, p.Einzelpreis),
                    AngebotId = angebot.Id,
                });
        foreach (var angebot in einmalige)
            foreach (var p in angebot.Positionen.Where(p => p.Einmalig).OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id))
                if (AngebotRegeln.RabattBetrag(p.Menge, p.Einzelpreis, p.Rabatt, p.RabattWert) is var rabatt and not 0)
                    rechnung.Positionen.Add(new RechnungPosition
                    {
                        Reihenfolge = ++nr,
                        Art = RechnungZeile.Einmalig,
                        Bezeichnung = AngebotRegeln.RabattText(angebot.Sprache, p.Rabatt, p.RabattWert, null, p.Bezeichnung),
                        Menge = 1,
                        Einzelpreis = -rabatt,
                        Preisangabe = preisangabe,
                        Betrag = -rabatt,
                        AngebotId = angebot.Id,
                    });
    }

    private static void Abschliessen(Rechnung rechnung)
    {
        rechnung.LeistungVon = rechnung.Positionen.Where(z => z.Von != null).Select(z => z.Von).Min();
        rechnung.LeistungBis = rechnung.Positionen.Where(z => z.Bis != null).Select(z => z.Bis).Max();
        rechnung.SteuerProzent = AngebotRegeln.SteuerProzent(rechnung.Steuerfall);
        Belegregeln.Summen(rechnung);
    }

    /// <summary>„Probe-Rechnung 7“, „Probe-Gutschrift 8“, „Probe-Storno 9“ — oder die Nummer, sobald es eine gibt.</summary>
    public static string Kennung(string? nummer, int probeNr, RechnungArt art = RechnungArt.Rechnung) =>
        !string.IsNullOrWhiteSpace(nummer) ? nummer : probeNr > 0 ? $"Probe-{ArtName(art)} {probeNr}" : "Vorschau";

    public static string ArtName(RechnungArt art) => art switch
    {
        RechnungArt.Gutschrift => "Gutschrift",
        RechnungArt.Storno => "Storno",
        _ => "Rechnung",
    };

    public static string ArtText(RechnungArt art) => art switch
    {
        RechnungArt.Gutschrift => "gutschrift",
        RechnungArt.Storno => "storno",
        _ => "rechnung",
    };

    public static RechnungAnsicht Ansicht(Rechnung r, string kunde, string? kundennummer, DateOnly? laufStichtag) => new(
        r.Id, Kennung(r.Nummer, r.ProbeNr, r.Art), Belegregeln.IstProbe(r.Nummer), r.RechnungslaufId is null or 0 ? null : r.RechnungslaufId, laufStichtag,
        r.KundeId, kunde, kundennummer, r.AboId, r.AboNummer,
        r.Rechnungsdatum, r.LeistungVon, r.LeistungBis, r.Bestellnummer, r.Kundenreferenz,
        r.Steuerfall switch { AngebotSteuerfall.EuAusland => "eu", AngebotSteuerfall.Drittland => "drittland", _ => "inland" },
        r.ZahlungszielTage, r.Rechnungsdatum.AddDays(r.ZahlungszielTage),
        r.Netto, r.SteuerProzent, r.Steuer, r.Brutto, r.NeuerZeitraum,
        r.Positionen.OrderBy(p => p.Reihenfolge).ThenBy(p => p.Id).Select(p => new RechnungZeileAnsicht(
            p.Art switch { RechnungZeile.Einmalig => "einmalig", RechnungZeile.Gutschrift => "gutschrift", _ => "laufend" },
            p.Bezeichnung, p.Beschreibung, p.Menge, p.Einzelpreis, p.Preisangabe == AngebotPreisangabe.JeJahr ? "jahr" : "monat",
            p.Monate, p.Von, p.Bis, p.Betrag, p.Reihenfolge)).ToList(),
        ArtText(r.Art), r.Sprache, r.FestgeschriebenAm, r.FestgeschriebenVon?.Anzeigename, r.Grund, r.BezugRechnungId);
}
