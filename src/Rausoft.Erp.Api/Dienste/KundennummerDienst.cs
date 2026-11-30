using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Kundennummern vergeben und nach Odoo zurücktragen (Regeln: <see cref="Kundennummern"/>).
/// - Vergeben wird auf Knopfdruck in der Akte, für Kunden mit vorläufiger Nummer (Odoo-ID).
/// - Vor dem Ziehen einer neuen Nummer wird in Odoo nachgesehen: Steht dort inzwischen eine
///   KundenNr, wird sie übernommen — so entsteht keine zweite Nummer für denselben Kunden.
/// - Solange das alte CRM weiterläuft (<see cref="AltCrmZugang.Aktiv"/>), zählt es: Die
///   Kundenzentrale sucht dort erst nach einem vorhandenen Eintrag, übernimmt dessen Nummer oder
///   legt den Kunden dort an und nimmt die neue (<see cref="AltCrm"/>). Der eigene Nummernkreis
///   ruht so lange.
/// - Nach Odoo geschrieben wird nur über <see cref="OdooSchreibZugang"/> (Schreibziel) und nur
///   in ein leeres Feld. Klappt das Schreiben nicht, bleibt die Nummer vergeben und als
///   „noch nicht in Odoo“ markiert; nachgetragen wird in der Akte oder in der Administration.
/// </summary>
public class KundennummerDienst(
    ErpDbContext db, NummernkreisDienst nummernkreis, OdooSchreibZugang schreibZugang, AltCrmZugang altCrm,
    IServiceScopeFactory scopeFactory, IConfiguration konfiguration, ILogger<KundennummerDienst> log)
{
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(20);
    private const int MaxNachtragJeLauf = 200;

    /// <summary>Antwort an den Controller: <paramref name="Status"/> ist der HTTP-Status.</summary>
    public record Antwort(int Status, KundennummerErgebnis? Ergebnis, string? Fehler)
    {
        public static Antwort Ok(KundennummerErgebnis ergebnis) => new(StatusCodes.Status200OK, ergebnis, null);
        public static Antwort Nein(int status, string fehler) => new(status, null, fehler);
    }

    /// <summary>Antwort auf die Vorschau fürs alte CRM.</summary>
    public record VorschauAntwort(int Status, KundennummerAltCrmVorschau? Vorschau, string? Fehler)
    {
        public static VorschauAntwort Ok(KundennummerAltCrmVorschau vorschau) => new(StatusCodes.Status200OK, vorschau, null);
        public static VorschauAntwort Nein(int status, string fehler) => new(status, null, fehler);
    }

    public async Task<bool> EingerichtetAsync(CancellationToken ct) =>
        Kundennummern.Eingerichtet(await KreisAsync(ct));

    /// <summary>Lässt sich überhaupt vergeben? Über das alte CRM oder über den eigenen Nummernkreis.</summary>
    public async Task<bool> VergabeMoeglichAsync(CancellationToken ct) =>
        altCrm.Aktiv || await EingerichtetAsync(ct);

    /// <summary>Die Nummer kommt aus dem alten CRM (dort suchen und anlegen).</summary>
    public bool AusAltCrm => altCrm.Aktiv;

    public async Task<KundennummernStand> StandAsync(CancellationToken ct)
    {
        var kreis = await KreisAsync(ct);
        var kunden = await db.Kunden.AsNoTracking()
            .Select(k => new { k.Kundennummer, k.OdooId, k.KundennummerOdooOffen, k.KundennummerVergebenAm }).ToListAsync(ct);
        var schreibStand = await schreibZugang.StandAsync(ct);
        var eingerichtet = Kundennummern.Eingerichtet(kreis);
        var (altBereit, altText) = await AltCrmStandAsync(ct);
        return new KundennummernStand(
            eingerichtet, eingerichtet ? kreis!.NaechsterWert : null,
            Kundennummern.HoechsteVergebene(kunden.Select(k => (k.Kundennummer, k.OdooId))),
            kunden.Count(k => Kundennummern.IstVorlaeufig(k.Kundennummer, k.OdooId, k.KundennummerVergebenAm)),
            kunden.Count(k => k.KundennummerOdooOffen),
            schreibStand.Ziel.ToString(), schreibZugang.SchreibSperre(schreibStand),
            altCrm.Aktiv, altBereit, altText);
    }

    private async Task<(bool Bereit, string? Text)> AltCrmStandAsync(CancellationToken ct)
    {
        if (!altCrm.Aktiv)
            return (false, null);
        if (altCrm.Sperre is { } sperre)
            return (false, sperre);
        try
        {
            var stand = await altCrm.StandAsync(null, ct);
            var ersatz = stand.ErsatzVorhanden
                ? $"Ersatz-Mitarbeiter „{altCrm.ErsatzMitarbeiter}“ vorhanden"
                : $"der Ersatz-Mitarbeiter „{altCrm.ErsatzMitarbeiter}“ fehlt dort oder ist nicht eindeutig";
            return (stand.ErsatzVorhanden,
                $"verbunden mit der Datenbank {stand.Datenbank} · höchste Kundennummer dort {stand.HoechsteNummer?.ToString() ?? "—"} · {ersatz}");
        }
        catch (AltCrmStoerung ex)
        {
            log.LogWarning("Altes CRM: Stand nicht lesbar (SQL {Nummer})", ex.SqlNummer);
            return (false, ex.Message);
        }
    }

    /// <summary>Nächste Kundennummer eintragen (Übernahme aus dem alten CRM). Liefert den Fehler oder <c>null</c>.</summary>
    public async Task<string?> EinrichtenAsync(int naechste, CancellationToken ct)
    {
        var kreis = await db.Nummernkreise.FirstOrDefaultAsync(n => n.Schluessel == Kundennummern.Kreis, ct);
        if (kreis is null)
            return "Der Nummernkreis „Kunde“ fehlt — Migration nicht angewendet?";
        var kunden = await db.Kunden.AsNoTracking().Select(k => new { k.Kundennummer, k.OdooId }).ToListAsync(ct);
        var hoechste = Kundennummern.HoechsteVergebene(kunden.Select(k => (k.Kundennummer, k.OdooId)));
        if (Kundennummern.StartFehler(naechste, hoechste, Kundennummern.Eingerichtet(kreis) ? kreis.NaechsterWert : null) is { } fehler)
            return fehler;

        kreis.Praefix = "";
        kreis.Format = Kundennummern.Format;
        kreis.NaechsterWert = naechste;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return "Der Nummernkreis wurde gerade geändert — bitte neu laden und noch einmal eintragen.";
        }
        log.LogInformation("Kundennummern: nächste Nummer auf {Nummer} gesetzt", naechste);
        return null;
    }

    /// <summary>Dem Kunden die nächste Kundennummer geben und sie in Odoo eintragen.</summary>
    /// <param name="auftrag">Nur wenn das alte CRM zählt: vorhandene Nummer übernehmen oder neu anlegen.</param>
    public async Task<Antwort> VergebenAsync(int kundeId, int? mitarbeiterId, KundennummerAuftrag? auftrag, CancellationToken ct)
    {
        var kunde = await db.Kunden.Include(k => k.Ansprechpartner).Include(k => k.Adressen)
            .FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        if (kunde is null)
            return Antwort.Nein(StatusCodes.Status404NotFound, "Kunde nicht gefunden.");
        if (!Kundennummern.IstVorlaeufig(kunde.Kundennummer, kunde.OdooId, kunde.KundennummerVergebenAm))
            return Antwort.Nein(StatusCodes.Status409Conflict, $"Der Kunde hat bereits die Kundennummer {kunde.Kundennummer}.");
        if (!await VergabeMoeglichAsync(ct))
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "Die Vergabe von Kundennummern ist noch nicht eingerichtet (Administration → Odoo → Kundennummern).");

        // Erst in Odoo nachsehen: Hat dort inzwischen jemand eine KundenNr eingetragen, gilt die
        var (inOdoo, odooFehler) = await InOdooNachsehenAsync(kunde, ct);
        if (odooFehler is not null)
            return Antwort.Nein(StatusCodes.Status503ServiceUnavailable, odooFehler);
        if (inOdoo?.Nummer is { } vorhandene)
            return await AusOdooUebernehmenAsync(kunde, vorhandene, mitarbeiterId, ct);

        if (altCrm.Aktiv)
            return await AusAltCrmAsync(kunde, mitarbeiterId, auftrag, ct);

        // Nummer vor den fachlichen Änderungen ziehen (NummernkreisDienst speichert den Kontext)
        var nummer = await nummernkreis.NaechsteFreieNummerAsync(Kundennummern.Kreis,
            async n => Kundennummern.Verwendbar(n, await db.Kunden.AnyAsync(k => k.Kundennummer == n, ct), kunde.OdooId), ct);

        var vorlaeufig = kunde.Kundennummer;
        kunde.Kundennummer = nummer;
        kunde.KundennummerVergebenAm = DateTime.UtcNow;
        kunde.KundennummerOdooOffen = true;
        kunde.KundennummerOdooHinweis = null;
        db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId, $"Kundennummer {nummer} vergeben (vorher vorläufig {vorlaeufig})"));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Die gezogene Nummer bleibt frei — Kundennummern müssen nicht lückenlos sein
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "Der Kunde wurde gerade von jemand anderem geändert — bitte die Akte neu laden.");
        }
        log.LogInformation("Kundennummer {Nummer} an Kunde {Kunde} vergeben", nummer, kundeId);

        var meldung = await NachOdooAsync(kunde, mitarbeiterId, null, ct);
        return Antwort.Ok(new KundennummerErgebnis(nummer, kunde.KundennummerOdooOffen,
            kunde.KundennummerOdooOffen ? $"Kundennummer {nummer} vergeben. {meldung}" : $"Kundennummer {nummer} vergeben und in Odoo eingetragen."));
    }

    /// <summary>Eine hier vergebene Nummer (erneut) nach Odoo übertragen.</summary>
    public async Task<Antwort> UebertragenAsync(int kundeId, int? mitarbeiterId, CancellationToken ct)
    {
        var kunde = await db.Kunden.FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        if (kunde is null)
            return Antwort.Nein(StatusCodes.Status404NotFound, "Kunde nicht gefunden.");
        if (!kunde.KundennummerOdooOffen)
            return Antwort.Ok(new KundennummerErgebnis(kunde.Kundennummer, false, "Die Kundennummer steht bereits in Odoo."));

        var meldung = await NachOdooAsync(kunde, mitarbeiterId, null, ct);
        return Antwort.Ok(new KundennummerErgebnis(kunde.Kundennummer, kunde.KundennummerOdooOffen, meldung));
    }

    /// <summary>Alle offenen Nummern nachtragen — z. B. nachdem das Schreibziel auf „Produktiv“ gestellt wurde.</summary>
    public async Task<KundennummernNachtrag> OffeneUebertragenAsync(int? mitarbeiterId, CancellationToken ct)
    {
        var offene = await db.Kunden.Where(k => k.KundennummerOdooOffen)
            .OrderBy(k => k.KundennummerVergebenAm).Take(MaxNachtragJeLauf).ToListAsync(ct);
        var hinweise = new List<string>();
        if (offene.Count == 0)
            return new(0, 0, hinweise);

        OdooSchreibZugang.SchreibVerbindung verbindung;
        try
        {
            verbindung = await schreibZugang.SchreibClientAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            // Klartext aus OdooSchreibRegeln (ausgeschaltet, Testdatenbank abgelaufen …)
            return new(0, await db.Kunden.CountAsync(k => k.KundennummerOdooOffen, ct), [ex.Message]);
        }

        var uebertragen = 0;
        foreach (var kunde in offene)
        {
            var meldung = await NachOdooAsync(kunde, mitarbeiterId, verbindung, ct);
            if (!kunde.KundennummerOdooOffen)
                uebertragen++;
            else if (hinweise.Count < 20)
                hinweise.Add($"{kunde.Kundennummer} · {kunde.Firmenname}: {meldung}");
        }
        return new(uebertragen, await db.Kunden.CountAsync(k => k.KundennummerOdooOffen, ct), hinweise);
    }

    /// <summary>
    /// Vor dem Vergeben, wenn das alte CRM zählt: Was steht in Odoo, was findet sich im alten CRM
    /// (mit <paramref name="nummer"/> genau dieser Eintrag), und was würde neu angelegt? Nur lesend.
    /// </summary>
    public async Task<VorschauAntwort> AltCrmVorschauAsync(int kundeId, int? nummer, int? mitarbeiterId, CancellationToken ct)
    {
        if (!altCrm.Aktiv)
            return VorschauAntwort.Nein(StatusCodes.Status409Conflict, "Die Kundennummern kommen hier nicht aus dem alten CRM.");
        var kunde = await db.Kunden.AsNoTracking().Include(k => k.Ansprechpartner).Include(k => k.Adressen)
            .FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        if (kunde is null)
            return VorschauAntwort.Nein(StatusCodes.Status404NotFound, "Kunde nicht gefunden.");
        if (!Kundennummern.IstVorlaeufig(kunde.Kundennummer, kunde.OdooId, kunde.KundennummerVergebenAm))
            return VorschauAntwort.Nein(StatusCodes.Status409Conflict, $"Der Kunde hat bereits die Kundennummer {kunde.Kundennummer}.");

        var (inOdoo, odooFehler) = await InOdooNachsehenAsync(kunde, ct);
        if (odooFehler is not null)
            return VorschauAntwort.Nein(StatusCodes.Status503ServiceUnavailable, odooFehler);
        if (inOdoo?.Nummer is { } vorhandene)
            return VorschauAntwort.Ok(new KundennummerAltCrmVorschau(vorhandene, [], null, null, []));

        try
        {
            var (login, _) = await AnlegerAsync(mitarbeiterId, ct);
            var stand = await altCrm.StandAsync(login, ct);
            var eintraege = nummer is { } gesucht
                ? await altCrm.SuchenAsync(gesucht, null, null, null, ct)
                : await altCrm.SuchenAsync(null, kunde.UStIdNr, AltCrm.Suchname(kunde.Firmenname),
                    AltCrm.Hauptadresse(kunde.Adressen)?.Plz, ct);

            var anlage = AltCrm.Anlage(kunde, out var sperre);
            var hinweise = new List<string>();
            AltCrmAnlageVorschau? vorschau = null;
            if (anlage is not null && !stand.MitarbeiterBekannt && !stand.ErsatzVorhanden)
            {
                (anlage, sperre) = (null, ErsatzFehlt());
            }
            else if (anlage is not null)
            {
                hinweise.AddRange(AltCrm.Kuerzungen(anlage, stand.FirmaZeichen, stand.StrasseZeichen, stand.OrtZeichen));
                if (anlage.ApName is null && kunde.Ansprechpartner.Any(a => a.Aktiv))
                    hinweise.Add("Am Kunden ist kein Hauptansprechpartner gekennzeichnet — im alten CRM wird wie dort üblich „Zentrale“ eingetragen.");
                if (!stand.MitarbeiterBekannt)
                    hinweise.Add($"Sie sind im alten CRM nicht als Mitarbeiter angelegt — der neue Eintrag läuft dort unter „{altCrm.ErsatzMitarbeiter}“.");
                vorschau = new AltCrmAnlageVorschau(
                    anlage.Firma,
                    $"{anlage.Strasse}, {anlage.Plz} {anlage.Ort}" + (anlage.LandAlpha2 is { } land and not "DE" ? $" ({land})" : ""),
                    anlage.ApName is null
                        ? "Zentrale"
                        : string.Join(' ', new[] { anlage.ApAnrede == AltCrm.AnredeOhne ? null : anlage.ApAnrede, anlage.ApTitel, anlage.ApVorname, anlage.ApName }
                            .Where(t => !string.IsNullOrWhiteSpace(t))));
            }
            return VorschauAntwort.Ok(new KundennummerAltCrmVorschau(
                null, await TrefferAsync(eintraege, kunde.Id, ct), vorschau, sperre, hinweise));
        }
        catch (AltCrmStoerung ex)
        {
            log.LogWarning("Kundennummer für Kunde {Kunde}: altes CRM nicht lesbar (SQL {Nummer})", kundeId, ex.SqlNummer);
            return VorschauAntwort.Nein(StatusCodes.Status503ServiceUnavailable,
                $"{ex.Message} Solange das alte CRM die Kundennummern zählt, lässt sich ohne es keine vergeben.");
        }
    }

    /// <summary>
    /// Das alte CRM zählt: eine dort vorhandene Nummer übernehmen oder den Kunden dort anlegen und
    /// die neue Nummer nehmen. Ohne Auftrag geschieht nichts — erst suchen (Vorschau), dann entscheiden.
    /// </summary>
    private async Task<Antwort> AusAltCrmAsync(Kunde kunde, int? mitarbeiterId, KundennummerAuftrag? auftrag, CancellationToken ct)
    {
        if (auftrag is null || (auftrag.Uebernehmen is null) == !auftrag.NeuAnlegen)
            return Antwort.Nein(StatusCodes.Status400BadRequest,
                "Die Kundennummer kommt aus dem alten CRM: Bitte dort erst suchen und dann eine vorhandene Nummer übernehmen oder neu anlegen.");

        var vorlaeufig = kunde.Kundennummer;
        try
        {
            var (login, name) = await AnlegerAsync(mitarbeiterId, ct);

            if (auftrag.Uebernehmen is { } gewaehlt)
            {
                var eintrag = gewaehlt > 0 ? (await altCrm.SuchenAsync(gewaehlt, null, null, null, ct)).FirstOrDefault() : null;
                if (eintrag is null)
                    return Antwort.Nein(StatusCodes.Status409Conflict, $"Die Kundennummer {gewaehlt} gibt es im alten CRM nicht.");
                return await FestschreibenAsync(kunde, eintrag.Nummer, mitarbeiterId,
                    $"Kundennummer {eintrag.Nummer} aus dem alten CRM übernommen (dort „{Kuerzen(eintrag.Firma, 80)}“; vorher vorläufig {vorlaeufig})",
                    $"Kundennummer {eintrag.Nummer} aus dem alten CRM übernommen.", neuAngelegt: false, ct);
            }

            var anlage = AltCrm.Anlage(kunde, out var sperre);
            if (anlage is null)
                return Antwort.Nein(StatusCodes.Status409Conflict, sperre!);
            var stand = await altCrm.StandAsync(login, ct);
            if (!stand.MitarbeiterBekannt && !stand.ErsatzVorhanden)
                return Antwort.Nein(StatusCodes.Status409Conflict, ErsatzFehlt());
            // Die nächste Nummer des alten CRM darf hier nicht schon einem anderen Kunden gehören —
            // sonst entstünde dort ein Eintrag, dessen Nummer sich hier nicht speichern lässt
            if (stand.HoechsteNummer is { } hoechste && await InhaberAsync(hoechste + 1, kunde.Id, ct) is { } inhaber)
                return Antwort.Nein(StatusCodes.Status409Conflict,
                    $"Die nächste Nummer des alten CRM ({hoechste + 1}) gehört in der Kundenzentrale schon zu „{inhaber}“. " +
                    "Es wurde nichts angelegt — bitte der Administration melden.");

            // Vormerken, bevor im alten CRM etwas entsteht: Klicken zwei gleichzeitig, scheitert der
            // zweite hier an der Versionsprüfung — und es gibt dort nur einen Eintrag.
            kunde.KundennummerOdooHinweis = $"Anlage im alten CRM begonnen am {DateTime.Now:dd.MM.yyyy HH:mm}";
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Antwort.Nein(StatusCodes.Status409Conflict,
                    "Der Kunde wurde gerade von jemand anderem geändert — bitte die Akte neu laden.");
            }

            int neu;
            bool unterErsatz;
            try
            {
                (neu, unterErsatz) = await altCrm.AnlegenAsync(anlage, AltCrm.Bemerkung(DateTime.Now, name, kunde.OdooId), login, name, ct);
            }
            catch (AltCrmStoerung)
            {
                // Die Prozedur schreibt alles oder nichts: Es ist nichts entstanden, die Vormerkung kann weg
                kunde.KundennummerOdooHinweis = null;
                await db.SaveChangesAsync(CancellationToken.None);
                throw;
            }
            log.LogInformation("Kunde {Kunde} im alten CRM angelegt, Kundennummer {Nummer} (unter Ersatz-Mitarbeiter: {Ersatz})",
                kunde.Id, neu, unterErsatz);

            var zusatz = unterErsatz ? $", dort unter „{altCrm.ErsatzMitarbeiter}“ geführt" : "";
            return await FestschreibenAsync(kunde, neu, mitarbeiterId,
                $"Kundennummer {neu} vergeben — Kunde im alten CRM angelegt{zusatz} (vorher vorläufig {vorlaeufig})",
                $"Kundennummer {neu} vergeben — der Kunde ist im alten CRM angelegt{zusatz}.", neuAngelegt: true, ct);
        }
        catch (AltCrmStoerung ex)
        {
            log.LogWarning("Kundennummer für Kunde {Kunde}: altes CRM (SQL {Nummer})", kunde.Id, ex.SqlNummer);
            return Antwort.Nein(StatusCodes.Status503ServiceUnavailable, $"{ex.Message} Es wurde keine Kundennummer vergeben.");
        }
    }

    /// <summary>
    /// Schreibt die Nummer aus dem alten CRM am Kunden fest und trägt sie in Odoo ein. Trägt ein
    /// anderer Kunde dieselbe Zahl nur als Platzhalter (seine Odoo-ID), weicht dessen Platzhalter aus.
    /// </summary>
    private async Task<Antwort> FestschreibenAsync(
        Kunde kunde, int nummer, int? mitarbeiterId, string betreff, string einleitung, bool neuAngelegt, CancellationToken ct)
    {
        var text = nummer.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var nichtGespeichert = neuAngelegt
            ? $"Im alten CRM ist der Kunde unter der Nummer {text} angelegt, sie ließ sich hier aber nicht speichern: "
            : "";
        var folge = neuAngelegt
            ? $" Bitte „Kundennummer vergeben“ noch einmal aufrufen und die Nummer {text} übernehmen — nicht noch einmal neu anlegen."
            : "";
        try
        {
            var anderer = await db.Kunden.FirstOrDefaultAsync(k => k.Kundennummer == text && k.Id != kunde.Id, CancellationToken.None);
            if (anderer is not null)
            {
                if (!Kundennummern.IstVorlaeufig(anderer.Kundennummer, anderer.OdooId, anderer.KundennummerVergebenAm))
                    return Antwort.Nein(StatusCodes.Status409Conflict,
                        $"{nichtGespeichert}Die Kundennummer {text} gehört in der Kundenzentrale schon zu „{anderer.Firmenname}“. " +
                        "Bitte klären, ob es derselbe Kunde ist (Dublette).");
                var ausweich = Kundennummern.Ausweichnummer(anderer.OdooId!.Value);
                if (await db.Kunden.AnyAsync(k => k.Kundennummer == ausweich, CancellationToken.None))
                    ausweich = $"{anderer.OdooId}-{anderer.Id}";
                db.Aktivitaeten.Add(Eintrag(anderer.Id, mitarbeiterId,
                    $"Vorläufige Nummer geändert ({anderer.Kundennummer} → {ausweich}): {text} ist jetzt die Kundennummer von „{Kuerzen(kunde.Firmenname, 80)}“"));
                anderer.Kundennummer = ausweich;
                await db.SaveChangesAsync(CancellationToken.None);
            }

            kunde.Kundennummer = text;
            kunde.KundennummerVergebenAm = DateTime.UtcNow;
            kunde.KundennummerOdooOffen = true;
            kunde.KundennummerOdooHinweis = null;
            db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId, betreff));
            // Ohne Abbruch-Token: Was im alten CRM geschehen ist, muss hier ankommen
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException ex)
        {
            log.LogError("Kundennummer {Nummer} aus dem alten CRM ließ sich an Kunde {Kunde} nicht speichern ({Art}, neu angelegt: {Neu})",
                text, kunde.Id, ex.GetType().Name, neuAngelegt);
            return Antwort.Nein(StatusCodes.Status409Conflict,
                $"{nichtGespeichert}Der Kunde wurde gerade von jemand anderem geändert.{folge}" +
                (neuAngelegt ? "" : " Bitte die Akte neu laden."));
        }
        log.LogInformation("Kundennummer {Nummer} aus dem alten CRM an Kunde {Kunde} (neu angelegt: {Neu})", text, kunde.Id, neuAngelegt);

        var meldung = await NachOdooAsync(kunde, mitarbeiterId, null, ct);
        return Antwort.Ok(new KundennummerErgebnis(text, kunde.KundennummerOdooOffen,
            kunde.KundennummerOdooOffen ? $"{einleitung} {meldung}" : $"{einleitung} Sie steht auch in Odoo."));
    }

    /// <summary>Treffer des alten CRM für die Oberfläche — mit dem Vermerk, wem die Nummer hier schon gehört.</summary>
    private async Task<List<AltCrmTreffer>> TrefferAsync(List<AltCrmZugang.Eintrag> eintraege, int kundeId, CancellationToken ct)
    {
        var treffer = new List<AltCrmTreffer>();
        foreach (var e in eintraege)
            treffer.Add(new AltCrmTreffer(e.Nummer, e.Firma, e.Zusatz, e.Strasse, e.Plz, e.Ort, e.Status, e.KundeSeit, e.UStIdNr, e.Lizenzen,
                e.Art switch { 0 => "Nummer", 1 => "UStIdNr", 2 => "NameUndPlz", _ => "Name" },
                await InhaberAsync(e.Nummer, kundeId, ct)));
        return treffer;
    }

    /// <summary>Firmenname des anderen Kunden, der diese Nummer hier als echte Kundennummer trägt.</summary>
    private async Task<string?> InhaberAsync(int nummer, int kundeId, CancellationToken ct)
    {
        var text = nummer.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var anderer = await db.Kunden.AsNoTracking().Where(k => k.Kundennummer == text && k.Id != kundeId)
            .Select(k => new { k.Firmenname, k.Kundennummer, k.OdooId, k.KundennummerVergebenAm }).FirstOrDefaultAsync(ct);
        return anderer is not null && !Kundennummern.IstVorlaeufig(anderer.Kundennummer, anderer.OdooId, anderer.KundennummerVergebenAm)
            ? anderer.Firmenname
            : null;
    }

    /// <summary>Anmeldename fürs alte CRM und Anzeigename des angemeldeten Mitarbeiters.</summary>
    private async Task<(string? Login, string? Name)> AnlegerAsync(int? mitarbeiterId, CancellationToken ct)
    {
        if (mitarbeiterId is not { } id)
            return (null, null);
        var m = await db.Mitarbeiter.AsNoTracking().Where(x => x.Id == id)
            .Select(x => new { x.WindowsKonto, x.Anzeigename }).FirstOrDefaultAsync(ct);
        return (AltCrm.Login(m?.WindowsKonto), m?.Anzeigename);
    }

    private string ErsatzFehlt() =>
        $"Sie sind im alten CRM nicht als Mitarbeiter angelegt, und der Ersatz-Mitarbeiter „{altCrm.ErsatzMitarbeiter}“ fehlt dort " +
        "oder ist nicht eindeutig — bitte der Administration melden.";

    /// <summary>
    /// Steht am Odoo-Kontakt schon eine KundenNr? <c>Fehler</c> gesetzt = Odoo war nicht erreichbar,
    /// dann wird nichts vergeben (sonst könnte eine zweite Nummer entstehen).
    /// </summary>
    private async Task<(OdooKundennummer? InOdoo, string? Fehler)> InOdooNachsehenAsync(Kunde kunde, CancellationToken ct)
    {
        try
        {
            var (odoo, _) = await OdooImportDienst.VerbindenAsync(scopeFactory, konfiguration);
            return (await KundennummerOdoo.LesenAsync(odoo, kunde.OdooId!.Value).WaitAsync(Wartezeit, ct), null);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("Odoo-Zugangsdaten unvollständig"))
        {
            // Ohne Odoo-Anbindung gibt es nichts nachzusehen
            return (null, null);
        }
        catch (Exception ex) when (IstOdooStoerung(ex))
        {
            log.LogWarning("Kundennummer für Kunde {Kunde}: Odoo nicht lesbar ({Art})", kunde.Id, Art(ex));
            return (null,
                "Odoo ist gerade nicht erreichbar. Vor dem Vergeben sieht die Kundenzentrale nach, ob in Odoo schon eine " +
                "Kundennummer steht, damit keine doppelt entsteht — bitte später noch einmal versuchen.");
        }
    }

    private async Task<Antwort> AusOdooUebernehmenAsync(Kunde kunde, string vorhandene, int? mitarbeiterId, CancellationToken ct)
    {
        if (vorhandene.Length > 20)
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "In Odoo steht für diesen Kontakt eine KundenNr mit mehr als 20 Zeichen — bitte dort prüfen.");
        var inhaber = await db.Kunden.AsNoTracking().Where(k => k.Kundennummer == vorhandene && k.Id != kunde.Id)
            .Select(k => k.Firmenname).FirstOrDefaultAsync(ct);
        if (inhaber is not null)
            return Antwort.Nein(StatusCodes.Status409Conflict,
                $"In Odoo steht für diesen Kontakt die Kundennummer {vorhandene}. In der Kundenzentrale gehört sie aber schon zu " +
                $"„{inhaber}“ — bitte in Odoo klären, welche Nummer gilt.");

        var vorlaeufig = kunde.Kundennummer;
        kunde.Kundennummer = vorhandene;
        kunde.KundennummerOdooOffen = false;
        kunde.KundennummerOdooHinweis = null;
        db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId, $"Kundennummer {vorhandene} aus Odoo übernommen (vorher vorläufig {vorlaeufig})"));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "Der Kunde wurde gerade von jemand anderem geändert — bitte die Akte neu laden.");
        }
        return Antwort.Ok(new KundennummerErgebnis(vorhandene, false,
            $"In Odoo war inzwischen die Kundennummer {vorhandene} eingetragen — sie wurde übernommen, eine neue Nummer wurde nicht vergeben."));
    }

    /// <summary>
    /// Trägt die Nummer des Kunden in Odoo ein und hält das Ergebnis am Kunden fest.
    /// Liefert den Klartext für die Oberfläche.
    /// </summary>
    private async Task<string> NachOdooAsync(Kunde kunde, int? mitarbeiterId, OdooSchreibZugang.SchreibVerbindung? verbindung, CancellationToken ct)
    {
        var meldung = await SchreibenAsync(kunde, mitarbeiterId, verbindung, ct);
        kunde.KundennummerOdooHinweis = kunde.KundennummerOdooOffen ? Kuerzen(meldung, 500) : null;
        try
        {
            // Was in Odoo geschehen ist, festhalten — auch wenn der Aufrufer inzwischen abgebrochen hat
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Jemand hat den Kunden währenddessen geändert: Die Markierung bleibt, der nächste Versuch findet die Nummer in Odoo vor
            log.LogWarning("Kundennummer {Nummer}: Stand der Odoo-Übertragung ließ sich nicht festhalten (Kunde parallel geändert)", kunde.Kundennummer);
            await db.Entry(kunde).ReloadAsync(CancellationToken.None);
        }
        return meldung;
    }

    private async Task<string> SchreibenAsync(Kunde kunde, int? mitarbeiterId, OdooSchreibZugang.SchreibVerbindung? verbindung, CancellationToken ct)
    {
        if (kunde.OdooId is not { } partnerId)
        {
            kunde.KundennummerOdooOffen = false;
            return "Der Kunde hat keinen Kontakt in Odoo — dort ist nichts einzutragen.";
        }

        if (verbindung is null)
        {
            try
            {
                verbindung = await schreibZugang.SchreibClientAsync(ct);
            }
            catch (InvalidOperationException ex)
            {
                return $"In Odoo steht sie noch nicht: {ex.Message}";
            }
        }

        var test = verbindung.Ziel == OdooSchreibZiel.Test;
        KundennummerSchreibErgebnis ergebnis;
        try
        {
            ergebnis = await KundennummerOdoo.EintragenAsync(verbindung.Odoo, partnerId, kunde.Kundennummer, kunde.Firmenname, namePruefen: test)
                .WaitAsync(Wartezeit, ct);
        }
        catch (Exception ex) when (IstOdooStoerung(ex))
        {
            log.LogWarning("Kundennummer {Nummer}: Eintragen in Odoo fehlgeschlagen ({Art})", kunde.Kundennummer, Art(ex));
            return "In Odoo steht sie noch nicht: Odoo war nicht erreichbar oder hat die Änderung abgelehnt.";
        }

        switch (ergebnis.Ausgang)
        {
            case KundennummerSchreibAusgang.Geschrieben or KundennummerSchreibAusgang.SchonEingetragen when test:
                return "Probebetrieb: Die Nummer steht in der Odoo-Testdatenbank, im echten Odoo noch nicht.";
            case KundennummerSchreibAusgang.Geschrieben or KundennummerSchreibAusgang.SchonEingetragen:
                kunde.KundennummerOdooOffen = false;
                if (ergebnis.Ausgang == KundennummerSchreibAusgang.Geschrieben)
                    db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId, $"Kundennummer {kunde.Kundennummer} in Odoo eingetragen"));
                return $"Die Kundennummer {kunde.Kundennummer} steht in Odoo.";
            case KundennummerSchreibAusgang.KontaktFehlt:
                return test
                    ? "Die Odoo-Testdatenbank kennt diesen Kontakt nicht — ihre Kopie ist älter als der Kontakt."
                    : $"In Odoo steht sie noch nicht: Odoo kennt den Kontakt Nr. {partnerId} nicht (mehr) — bitte dort prüfen.";
            case KundennummerSchreibAusgang.AndererKontakt:
                return "In der Odoo-Testdatenbank steht unter dieser Kontaktnummer eine andere Firma — es wurde nichts geschrieben.";
            case KundennummerSchreibAusgang.AndereNummer:
                return $"In Odoo steht für diesen Kontakt bereits die Kundennummer {ergebnis.VorhandeneNummer} — sie wurde nicht " +
                       "überschrieben. Bitte klären, welche Nummer gilt.";
            default:
                return $"In Odoo steht sie noch nicht: Das Feld für die KundenNr ({Kundennummern.OdooFeld}) gibt es in dieser " +
                       "Odoo-Datenbank nicht oder es ist schreibgeschützt.";
        }
    }

    private Task<Nummernkreis?> KreisAsync(CancellationToken ct) =>
        db.Nummernkreise.AsNoTracking().FirstOrDefaultAsync(n => n.Schluessel == Kundennummern.Kreis, ct);

    private static Aktivitaet Eintrag(int kundeId, int? mitarbeiterId, string betreff) => new()
    {
        KundeId = kundeId,
        Typ = AktivitaetsTyp.System,
        Zeitpunkt = DateTime.UtcNow,
        MitarbeiterId = mitarbeiterId,
        Richtung = AktivitaetsRichtung.Intern,
        Betreff = betreff,
    };

    private static bool IstOdooStoerung(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or TimeoutException or InvalidOperationException or JsonException;

    /// <summary>Nur die Art der Störung gehört ins Log — Odoos Antworttext nicht.</summary>
    private static string Art(Exception ex) => ex is OdooFehlerException o ? o.Art ?? "Odoo-Fehler" : ex.GetType().Name;

    private static string Kuerzen(string text, int max) => text.Length <= max ? text : text[..max];
}
