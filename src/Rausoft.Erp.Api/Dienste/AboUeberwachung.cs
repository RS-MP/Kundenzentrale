using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Abos mit Ablaufdatum („nur mit Bestellung“, MP 15.12.2026): 90 Tage vor dem Ablauf entsteht die
/// Aufgabe „Erneuerungsangebot erstellen“. Liegt bis zum Ablauf keine Bestellung vor, läuft das Abo
/// weiter, die Rechnung wird zurückgehalten, und der Zuständige bekommt eine Nachricht an der
/// Aufgabe. Während einer Pause („Bestellung ist auf dem Weg“) geschieht nichts.
/// Kein Odoo-Zugriff.
/// </summary>
public class AboUeberwachung(ErpDbContext db, AboEndeDienst aboEnde)
{
    public async Task<AboPruefErgebnis> PruefenAsync(CancellationToken ct)
    {
        var heute = DateOnly.FromDateTime(DateTime.Now);
        // Der Filter für Probe-Abos ist hier aufgehoben: Vor dem Stichtag sind es gerade sie, die durchgespielt werden
        var abos = await db.Abos.IgnoreQueryFilters()
            .Include(a => a.ErneuerungsAufgabe)
            .Where(a => a.Status == AboStatus.Laufend && a.Verlaengerung == AboVerlaengerung.NurMitBestellung
                        && a.Ende == null && a.NaechsteVerlaengerung != null && (a.FolgeBestellnummer == null || a.FolgeBestellnummer == ""))
            .ToListAsync(ct);

        int aufgaben = 0, meldungen = 0;
        int? vertriebsPool = null;
        var poolGesucht = false;
        foreach (var abo in abos)
        {
            var stand = AboRegeln.Stand(abo.Verlaengerung, abo.FolgeBestellnummer, abo.NaechsteVerlaengerung, abo.BestellungPausiertBis, heute);
            if (stand.Pausiert || stand.Lage is not (AboLage.ErneuerungFaellig or AboLage.RechnungZurueckgehalten))
                continue;
            var termin = abo.NaechsteVerlaengerung!.Value;
            var aufgabeOffen = abo.ErneuerungsAufgabe is { Status: not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen) };

            if (abo.ErneuerungGemeldetFuer != termin || (!aufgabeOffen && stand.Lage == AboLage.RechnungZurueckgehalten && abo.AblaufGemeldetFuer != termin))
            {
                int? zustaendig = abo.VerkaeuferId ?? abo.ErstelltVonId;
                if (zustaendig is { } person && !await db.Mitarbeiter.AnyAsync(m => m.Id == person && m.Aktiv, ct))
                    zustaendig = null;
                if (zustaendig is null && !poolGesucht)
                {
                    vertriebsPool = await VertriebsPoolAsync(ct);
                    poolGesucht = true;
                }
                var abgelaufen = stand.Lage == AboLage.RechnungZurueckgehalten;
                var aufgabe = new Aufgabe
                {
                    KundeId = abo.KundeId,
                    Titel = $"Erneuerungsangebot erstellen — Abo {abo.Nummer}",
                    Art = "To-do",
                    Beschreibung =
                        (abgelaufen
                            ? $"Das Abo {abo.Nummer} ist am {termin:dd.MM.yyyy} abgelaufen, ohne dass eine neue Bestellung vorliegt. " +
                              "Es läuft weiter, die Rechnung wird zurückgehalten."
                            : $"Das Abo {abo.Nummer} läuft am {termin:dd.MM.yyyy} ab.") +
                        " Der Kunde braucht ein Angebot, um neu bestellen zu können: auf der Seite des Abos „Erneuerung anbieten“. " +
                        "Sobald die neue Bestellnummer eingetragen ist, erledigt sich diese Aufgabe von selbst.\n" +
                        $"Ist die Bestellung schon unterwegs, lässt sich der Fall am Abo für {AboRegeln.PauseTage} Tage pausieren.",
                    Faellig = heute,
                    ZustaendigId = zustaendig,
                    ZustaendigBereichId = zustaendig is null ? vertriebsPool : null,
                    Bezug = $"Abo {abo.Nummer}",
                    Quelle = AktivitaetsQuelle.Kundenzentrale,
                    ErstelltAm = DateTime.UtcNow,
                    NeuesFuerZustaendigSeit = DateTime.UtcNow,
                };
                abo.ErneuerungsAufgabe = aufgabe;
                abo.ErneuerungGemeldetFuer = termin;
                if (abgelaufen)
                    abo.AblaufGemeldetFuer = termin;
                abo.Protokoll.Add(new AboProtokoll
                {
                    Zeitpunkt = DateTime.UtcNow,
                    Text = abgelaufen
                        ? $"Am {termin:dd.MM.yyyy} abgelaufen ohne Bestellung — Rechnung zurückgehalten, Aufgabe „Erneuerungsangebot erstellen“ angelegt (automatisch)"
                        : $"Aufgabe „Erneuerungsangebot erstellen“ angelegt — {AboRegeln.VorlaufTage} Tage vor dem Ablauf am {termin:dd.MM.yyyy} (automatisch)",
                });
                aufgaben++;
                continue;
            }

            // Ablauf erreicht, die Aufgabe ist noch offen: Nachricht an der Aufgabe, einmal je Termin (nach einer Pause erneut)
            if (stand.Lage == AboLage.RechnungZurueckgehalten && abo.AblaufGemeldetFuer != termin && aufgabeOffen)
            {
                var aufgabe = abo.ErneuerungsAufgabe!;
                aufgabe.Ereignisse.Add(new AufgabenEreignis
                {
                    Zeitpunkt = DateTime.UtcNow,
                    Art = AufgabenEreignisArt.Notiz,
                    Text = $"Das Abo {abo.Nummer} ist am {termin:dd.MM.yyyy} abgelaufen, eine neue Bestellung liegt nicht vor. " +
                           "Es läuft weiter, die Rechnung wird zurückgehalten (automatisch).",
                });
                aufgabe.Faellig = heute;
                aufgabe.NeuesFuerZustaendigSeit = DateTime.UtcNow;
                abo.AblaufGemeldetFuer = termin;
                abo.Protokoll.Add(new AboProtokoll
                {
                    Zeitpunkt = DateTime.UtcNow,
                    Text = $"Am {termin:dd.MM.yyyy} abgelaufen ohne Bestellung — Rechnung zurückgehalten, Nachricht an der Aufgabe (automatisch)",
                });
                meldungen++;
            }
        }

        if (aufgaben + meldungen > 0)
            await db.SaveChangesAsync(ct);

        // Ende erreicht (gekündigt oder beendet): Das Abo läuft nicht mehr. Fehlt der Vorgang zur Deaktivierung
        // noch, entsteht er jetzt. Nur eigene Abos — die aus Odoo führt bis zum Stichtag der Import.
        var beendet = 0;
        foreach (var abo in await db.Abos.IgnoreQueryFilters()
                     .Where(a => a.Probe && a.Status == AboStatus.Laufend && a.Ende != null && a.Ende < heute).ToListAsync(ct))
        {
            abo.Status = AboStatus.Beendet;
            var ohneVorgang = abo.EndeVorgangId is null
                ? await aboEnde.VorgangAnlegenAsync(abo, abo.Ende!.Value, abo.KuendigungGrund, null, ct)
                : null;
            abo.Protokoll.Add(new AboProtokoll
            {
                Zeitpunkt = DateTime.UtcNow,
                Text = $"Beendet — das Abo ist am {abo.Ende:dd.MM.yyyy} ausgelaufen (automatisch)" +
                       (ohneVorgang is null ? "" : $"\nKein Vorgang zur Deaktivierung angelegt: {ohneVorgang}"),
            });
            await db.SaveChangesAsync(ct);
            beendet++;
        }
        return new AboPruefErgebnis(aufgaben, meldungen, beendet);
    }

    /// <summary>
    /// Die Bestellung für den neuen Zeitraum ist da: Die offene Aufgabe erledigt sich, die Pause endet.
    /// Speichert nicht selbst.
    /// </summary>
    public static void BestellungEingegangen(Abo abo, int? mitarbeiterId)
    {
        abo.BestellungPausiertBis = null;
        if (abo.ErneuerungsAufgabe is not { Status: not (AufgabenStatus.Erledigt or AufgabenStatus.Entfallen) } aufgabe)
            return;
        aufgabe.Status = AufgabenStatus.Erledigt;
        aufgabe.ErledigtAm = DateTime.UtcNow;
        aufgabe.ErledigtVonId = mitarbeiterId;
        aufgabe.Ereignisse.Add(new AufgabenEreignis
        {
            Zeitpunkt = DateTime.UtcNow,
            MitarbeiterId = mitarbeiterId,
            Art = AufgabenEreignisArt.Erledigt,
            Text = $"Erledigt: Die Bestellung für den neuen Zeitraum ist am Abo {abo.Nummer} eingetragen.",
        });
    }

    private async Task<int?> VertriebsPoolAsync(CancellationToken ct)
    {
        var bereiche = await db.Bereiche.AsNoTracking().Where(b => b.Aktiv).Select(b => new { b.Id, b.Name }).ToListAsync(ct);
        var rollen = await db.Mitarbeiter.AsNoTracking().Where(m => m.Aktiv && m.BereichId != null)
            .Select(m => new { m.BereichId, m.Rollen }).ToListAsync(ct);
        var name = BereichsAufgabe.Fuer(MitarbeiterRolle.Vertrieb,
            bereiche.Select(b => new BereichsAufgabe.Bereichsstand(b.Name, rollen.Where(r => r.BereichId == b.Id).Select(r => r.Rollen).ToList())),
            "Vertrieb", "Sales");
        return bereiche.FirstOrDefault(b => b.Name == name)?.Id;
    }
}

/// <summary>Stündlicher Takt der Abo-Prüfung (nur im Produktivsystem). Fehler brechen den Takt nie ab.</summary>
public class AboHintergrund(IServiceScopeFactory scopeFactory, ILogger<AboHintergrund> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromMinutes(4), stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var ergebnis = await scope.ServiceProvider.GetRequiredService<AboUeberwachung>().PruefenAsync(stoppingToken);
                if (ergebnis.Aufgaben + ergebnis.Meldungen + ergebnis.Beendet > 0)
                    log.LogInformation("Abo-Prüfung: {Aufgaben} Erneuerungsaufgaben, {Meldungen} Meldungen", ergebnis.Aufgaben, ergebnis.Meldungen);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Abo-Prüfung fehlgeschlagen");
            }
            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }
}
