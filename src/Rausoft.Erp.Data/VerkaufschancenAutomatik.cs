using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Data;

/// <summary>
/// Was an einer Verkaufschance von selbst geschieht (MP 15.12. und 17.12.2026: „niemand soll den
/// Kunden mehr manuell in die neue Stufe heben“). Auslöser, alle an der Stufe hinterlegt:
/// <list type="bullet">
/// <item>eine gesendete E-Mail-Vorlage (<see cref="Textbaustein.VerkaufsStufeId"/>),</item>
/// <item>ein Angebot — hier angelegt oder in Odoo (<see cref="VerkaufsStufe.BeiAngebot"/>),</item>
/// <item>eine in die Akte übernommene Mail mit bestimmtem Betreff, etwa die Bestätigung einer
/// Terminbuchung (<see cref="VerkaufsStufe.EingangBetreff"/>).</item>
/// </list>
/// Es geht nur nach vorn (<see cref="VerkaufschancenRegeln.RuecktVor"/>); jeder Wechsel steht mit
/// „(automatisch)“ im Verlauf der Chance. Jede erreichte Stufe, jedes Angebot, jeder Termin und jede
/// Antwort des Kunden wird als Station vermerkt (<see cref="VerkaufschanceEreignisArt"/>). Erreicht
/// eine Chance eine Stufe mit hinterlegter Aufgabe, entsteht die Aufgabe beim Verkäufer.
/// Liegt hier, weil API (Mail, Angebot) und Odoo-Import (Angebote) es brauchen.
/// </summary>
public static class VerkaufschancenAutomatik
{
    /// <summary>
    /// Die Chance steht ab jetzt in <paramref name="ziel"/>: Station im Werdegang, Verlaufseintrag und
    /// — falls an der Stufe hinterlegt — die Aufgabe beim Verkäufer. Gespeichert wird beim Aufrufer.
    /// </summary>
    /// <param name="anlass">Was den Wechsel ausgelöst hat (erste Zeile des Verlaufseintrags); leer bei einem Wechsel von Hand.</param>
    public static void StufeSetzen(ErpDbContext db, Verkaufschance chance, VerkaufsStufe ziel, DateTime jetztUtc, int? mitarbeiterId,
        string? anlass, bool automatisch, VerkaufschanceEreignisArt art = VerkaufschanceEreignisArt.Stufe, int? angebotId = null)
    {
        var bisher = chance.Stufe?.Name ?? "?";
        var wechsel = $"Stufe: {bisher} → {ziel.Name}{(automatisch ? " (automatisch)" : "")}";
        chance.Ereignisse.Add(new VerkaufschanceEreignis
        {
            Zeitpunkt = jetztUtc, MitarbeiterId = mitarbeiterId, Art = art, StufeId = ziel.Id, AngebotId = angebotId,
            Text = string.IsNullOrWhiteSpace(anlass) ? wechsel : $"{anlass}\n{wechsel}",
        });
        chance.Stufe = ziel;
        chance.StufeId = ziel.Id;
        chance.StufeSeit = jetztUtc;
        StufenAufgabe(db, chance, ziel, jetztUtc, mitarbeiterId);
    }

    /// <summary>
    /// Die an der Stufe hinterlegte Aufgabe für den Verkäufer der Chance — auch beim Anlegen einer
    /// Chance in ihrer ersten Stufe. Ohne Verkäufer oder ohne hinterlegte Aufgabe entsteht nichts.
    /// </summary>
    public static void StufenAufgabe(ErpDbContext db, Verkaufschance chance, VerkaufsStufe stufe, DateTime jetztUtc, int? mitarbeiterId)
    {
        if (string.IsNullOrWhiteSpace(stufe.AufgabeTitel) || chance.VerkaeuferId is not { } verkaeufer)
            return;
        db.Aufgaben.Add(new Aufgabe
        {
            // Wer die Stufe selbst gesetzt hat, kennt die Aufgabe schon — sonst ist sie für den Verkäufer neu
            NeuesFuerZustaendigSeit = verkaeufer == mitarbeiterId ? null : jetztUtc,
            KundeId = chance.KundeId,
            Verkaufschance = chance,
            Titel = stufe.AufgabeTitel.Trim(),
            Art = string.IsNullOrWhiteSpace(stufe.AufgabeArt) ? "To-do" : stufe.AufgabeArt.Trim(),
            Beschreibung = $"Automatisch angelegt: Die Verkaufschance hat die Stufe „{stufe.Name}“ erreicht.",
            Faellig = DateOnly.FromDateTime(jetztUtc.ToLocalTime()).AddDays(stufe.AufgabeTage),
            ZustaendigId = verkaeufer,
            Bezug = VerkaufschancenRegeln.Bezug(chance.Titel),
            // Bei einer neuen Chance steht die Id erst nach dem Speichern fest — den Strang setzt dann der Aufrufer
            StrangSchluessel = chance.Id > 0 ? VerkaufschancenRegeln.StrangSchluessel(chance.Id) : null,
            ErstelltAm = jetztUtc,
            ErstelltVonId = mitarbeiterId,
        });
    }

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
            chance = await EinzigeOffeneAsync(db, mail.KundeId.Value, ct);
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
            StufeSetzen(db, chance, ziel, DateTime.UtcNow, mail.MitarbeiterId, text, automatisch: true);
        else
            chance.Ereignisse.Add(new VerkaufschanceEreignis { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = mail.MitarbeiterId, Text = text });
    }

    /// <summary>
    /// Ein Angebot aus der Kundenzentrale ist zur Chance angelegt (MP 17.12.2026: „wenn wir ein Angebot
    /// schreiben, dass automatisch in die Stufe Angebot geschoben wird“): Station „Angebot“ mit dem
    /// Angebot, und die offene Chance rückt in die Stufe, an der „Angebot“ als Auslöser hinterlegt
    /// ist — nur nach vorn. Gespeichert wird beim Aufrufer.
    /// </summary>
    public static async Task AngebotAngelegtAsync(ErpDbContext db, int chanceId, int angebotId, string kennung, int? mitarbeiterId, CancellationToken ct = default)
    {
        var chance = await db.Verkaufschancen.Include(c => c.Stufe).FirstOrDefaultAsync(c => c.Id == chanceId, ct);
        if (chance is null)
            return;
        var jetzt = DateTime.UtcNow;
        var text = $"Angebot {kennung} angelegt";
        var ziel = await db.VerkaufsStufen.FirstOrDefaultAsync(s => s.BeiAngebot && s.Aktiv, ct);
        if (ziel is not null && chance.Stufe is { } bisher
            && VerkaufschancenRegeln.RuecktVor(chance.Status, bisher.Reihenfolge, ziel.Reihenfolge, ziel.Aktiv))
            StufeSetzen(db, chance, ziel, jetzt, mitarbeiterId, text, automatisch: true, VerkaufschanceEreignisArt.Angebot, angebotId);
        else
            chance.Ereignisse.Add(new VerkaufschanceEreignis
            {
                Zeitpunkt = jetzt, MitarbeiterId = mitarbeiterId, Text = text, Art = VerkaufschanceEreignisArt.Angebot, AngebotId = angebotId,
            });
    }

    /// <summary>Der Kunde hat das Angebot bestellt: Station an der Chance. Abgeschlossen wird weiter von Hand.</summary>
    public static async Task AngebotBestelltAsync(ErpDbContext db, int chanceId, int angebotId, string kennung, int? mitarbeiterId, CancellationToken ct = default)
    {
        if (await db.Verkaufschancen.FirstOrDefaultAsync(c => c.Id == chanceId, ct) is { } chance)
            chance.Ereignisse.Add(new VerkaufschanceEreignis
            {
                Zeitpunkt = DateTime.UtcNow, MitarbeiterId = mitarbeiterId, Text = $"Angebot {kennung} bestellt",
                Art = VerkaufschanceEreignisArt.Bestellung, AngebotId = angebotId,
            });
    }

    /// <summary>
    /// Eine Mail wurde über den Outlook-Knopf in die Akte des Kunden übernommen (MP 17.12.2026). An der
    /// einzigen offenen Chance des Kunden wird vermerkt:
    /// <list type="bullet">
    /// <item>trifft der Betreff die Stichwörter einer Stufe (Bestätigung einer Terminbuchung): ein
    /// Termin — und die Chance rückt in diese Stufe, wenn sie noch davor steht. Jede Bestätigung zählt,
    /// so sieht man auch mehrere Präsentationen;</item>
    /// <item>sonst bei einer eingehenden Mail: „Kunde hat geantwortet“ — ohne Wechsel der Stufe und
    /// ohne Aufgabe.</item>
    /// </list>
    /// Gespeichert wird beim Aufrufer.
    /// </summary>
    /// <returns>Was an der Chance vermerkt wurde — für die Rückmeldung im Add-in; leer, wenn nichts.</returns>
    public static async Task<string?> MailUebernommenAsync(ErpDbContext db, int kundeId, string? betreff, bool eingehend,
        DateTime zeitpunktUtc, int? mitarbeiterId, CancellationToken ct = default)
    {
        if (await EinzigeOffeneAsync(db, kundeId, ct) is not { } chance)
            return null;
        var stufen = await db.VerkaufsStufen.Where(s => s.Aktiv && s.EingangBetreff != null).OrderBy(s => s.Reihenfolge).ToListAsync(ct);
        var titel = string.IsNullOrWhiteSpace(betreff) ? "(ohne Betreff)" : betreff.Trim();
        if (stufen.FirstOrDefault(s => VerkaufschancenRegeln.EingangTrifft(s.EingangBetreff, betreff)) is { } ziel)
        {
            var text = $"Termin bestätigt: {titel}";
            if (chance.Stufe is { } bisher && VerkaufschancenRegeln.RuecktVor(chance.Status, bisher.Reihenfolge, ziel.Reihenfolge, ziel.Aktiv))
            {
                StufeSetzen(db, chance, ziel, zeitpunktUtc, mitarbeiterId, text, automatisch: true, VerkaufschanceEreignisArt.Termin);
                return $"Verkaufschance „{chance.Titel}“: Termin vermerkt, Stufe {ziel.Name}.";
            }
            chance.Ereignisse.Add(new VerkaufschanceEreignis
            {
                Zeitpunkt = zeitpunktUtc, MitarbeiterId = mitarbeiterId, Text = text, Art = VerkaufschanceEreignisArt.Termin, StufeId = ziel.Id,
            });
            return $"Verkaufschance „{chance.Titel}“: Termin vermerkt.";
        }
        if (!eingehend)
            return null;
        chance.Ereignisse.Add(new VerkaufschanceEreignis
        {
            Zeitpunkt = zeitpunktUtc, MitarbeiterId = mitarbeiterId, Text = $"Kunde hat geantwortet: {titel}", Art = VerkaufschanceEreignisArt.Antwort,
        });
        return $"Verkaufschance „{chance.Titel}“: Antwort des Kunden vermerkt.";
    }

    private static async Task<Verkaufschance?> EinzigeOffeneAsync(ErpDbContext db, int kundeId, CancellationToken ct)
    {
        var offene = await db.Verkaufschancen
            .Where(c => c.KundeId == kundeId && c.Status == VerkaufschanceStatus.Offen)
            .Select(c => c.Id).ToListAsync(ct);
        return VerkaufschancenRegeln.EinzigeOffene(offene) is { } einzige
            ? await db.Verkaufschancen.Include(c => c.Stufe).FirstAsync(c => c.Id == einzige, ct)
            : null;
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
            StufeSetzen(db, chance, ziel, jetztUtc, null, $"Angebot {angebot.Nummer} vom {angebot.Datum:dd.MM.yyyy} in Odoo angelegt",
                automatisch: true, VerkaufschanceEreignisArt.Angebot);
            gehoben++;
        }
        if (gehoben > 0)
            await db.SaveChangesAsync(ct);
        return gehoben;
    }
}
