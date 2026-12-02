using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Ansprechpartner in der Kundenakte anlegen und ändern (Regeln: <see cref="AnsprechpartnerRegeln"/>).
/// - Erst wird hier gespeichert (mit Eintrag im Verlauf), dann nach Odoo geschrieben — über
///   <see cref="OdooSchreibZugang"/>, also nur an das eingestellte Schreibziel.
/// - Klappt das Schreiben nicht (ausgeschaltet, Probebetrieb, Odoo nicht erreichbar), bleibt die
///   Änderung hier stehen und ist als „noch nicht in Odoo“ markiert; nachgetragen wird per Knopf
///   in der Akte. Der Odoo-Import überschreibt markierte Felder nicht.
/// - Gelöscht wird nie: Ansprechpartner hängen im Verlauf — sie werden auf inaktiv gesetzt.
/// </summary>
public class AnsprechpartnerDienst(
    ErpDbContext db, OdooSchreibZugang schreibZugang, OdooImportDienst import, ILogger<AnsprechpartnerDienst> log)
{
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(20);

    /// <summary>Antwort an den Controller: <paramref name="Status"/> ist der HTTP-Status.</summary>
    public record Antwort(int Status, AnsprechpartnerErgebnis? Ergebnis, string? Fehler)
    {
        public static Antwort Ok(AnsprechpartnerErgebnis ergebnis) => new(StatusCodes.Status200OK, ergebnis, null);
        public static Antwort Nein(int status, string fehler) => new(status, null, fehler);
    }

    public async Task<Antwort> AnlegenAsync(int kundeId, AnsprechpartnerEingabe eingabe, int? mitarbeiterId, CancellationToken ct)
    {
        if (ImportLaeuft() is { } sperre)
            return sperre;
        var kunde = await db.Kunden.Include(k => k.Ansprechpartner).FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        if (kunde is null)
            return Antwort.Nein(StatusCodes.Status404NotFound, "Kunde nicht gefunden.");
        if (Daten(eingabe, out var fehler) is not { } daten)
            return Antwort.Nein(StatusCodes.Status400BadRequest, fehler!);

        // Dieselbe Person nicht ein zweites Mal anlegen
        var doppelt = kunde.Ansprechpartner.FirstOrDefault(a =>
            string.Equals(a.Vorname ?? "", daten.Vorname ?? "", StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Nachname, daten.Nachname, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Email ?? "", daten.Email ?? "", StringComparison.OrdinalIgnoreCase));
        if (doppelt is not null)
            return Antwort.Nein(StatusCodes.Status409Conflict,
                $"„{doppelt.Anzeigename()}“ gibt es an diesem Kunden schon{(doppelt.Aktiv ? "" : " (inaktiv)")} — bitte den vorhandenen Eintrag bearbeiten.");

        var ap = new Ansprechpartner { KundeId = kunde.Id, Nachname = daten.Nachname! };
        AnsprechpartnerRegeln.Anwenden(ap, daten);
        // Ohne Odoo-Kontakt der Firma gibt es dort nichts anzulegen
        ap.OdooOffen = kunde.OdooId is null ? AnsprechpartnerOdooFeld.Keine : AnsprechpartnerOdooFeld.Alle;
        kunde.Ansprechpartner.Add(ap);
        db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId, $"Ansprechpartner angelegt: {Bezeichnung(ap)}",
            Zeilen(AnsprechpartnerRegeln.Aenderungen(new Ansprechpartner { Nachname = "", Aktiv = true }, daten))));
        await db.SaveChangesAsync(ct);
        log.LogInformation("Ansprechpartner {Ansprechpartner} an Kunde {Kunde} angelegt", ap.Id, kunde.Id);

        var meldung = await NachOdooAsync(kunde, ap, ct);
        return Antwort.Ok(new AnsprechpartnerErgebnis(ap.Id, Offen(ap),
            meldung is null ? "Ansprechpartner angelegt." : $"Ansprechpartner angelegt. {meldung}"));
    }

    public async Task<Antwort> AendernAsync(int kundeId, int id, AnsprechpartnerEingabe eingabe, int? mitarbeiterId, CancellationToken ct)
    {
        if (ImportLaeuft() is { } sperre)
            return sperre;
        var kunde = await db.Kunden.Include(k => k.Ansprechpartner).FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        var ap = kunde?.Ansprechpartner.FirstOrDefault(a => a.Id == id);
        if (kunde is null || ap is null)
            return Antwort.Nein(StatusCodes.Status404NotFound, "Ansprechpartner nicht gefunden.");
        if (eingabe.RowVersion is not { Length: > 0 } stand)
            return Antwort.Nein(StatusCodes.Status400BadRequest, "Der Stand des Ansprechpartners fehlt — bitte die Akte neu laden.");
        if (Daten(eingabe, out var fehler) is not { } daten)
            return Antwort.Nein(StatusCodes.Status400BadRequest, fehler!);

        var aenderungen = AnsprechpartnerRegeln.Aenderungen(ap, daten);
        var odooFelder = AnsprechpartnerRegeln.OdooFelder(aenderungen);
        if (AnsprechpartnerRegeln.IstSammelRechnungsempfang(ap) && aenderungen.Any(a => a.Feld is not ("Mobil" or "Notiz" or "Rolle Vertrag")))
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "Dieser Eintrag ist die Rechnungs-E-Mail der Firma aus Odoo (Feld „E-Mail Rechnungen“ an der Firma). " +
                "Name und Adresse werden dort geändert; hier lassen sich Mobilnummer, Notiz und die Rolle „Vertrag“ pflegen.");
        if (aenderungen.Count == 0)
            return Antwort.Ok(new AnsprechpartnerErgebnis(ap.Id, Offen(ap), "Es wurde nichts geändert."));

        // Gegen gleichzeitiges Überschreiben: gespeichert wird nur auf dem Stand, den das Fenster geladen hat
        db.Entry(ap).Property(a => a.RowVersion).OriginalValue = stand;
        var bezeichnungVorher = Bezeichnung(ap);
        AnsprechpartnerRegeln.Anwenden(ap, daten);
        if (kunde.OdooId is not null)
            ap.OdooOffen |= odooFelder;
        var bezeichnung = Bezeichnung(ap);
        db.Aktivitaeten.Add(Eintrag(kunde.Id, mitarbeiterId,
            Kuerzen($"Ansprechpartner geändert: {bezeichnung}{(bezeichnung == bezeichnungVorher ? "" : $" (vorher {bezeichnungVorher})")} — " +
                    string.Join(", ", aenderungen.Select(a => a.Feld)), 300),
            Zeilen(aenderungen)));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Antwort.Nein(StatusCodes.Status409Conflict,
                "Der Ansprechpartner wurde inzwischen von jemand anderem geändert. Bitte das Fenster schließen " +
                "(die Akte holt dann den neuen Stand) und die Änderung noch einmal eintragen.");
        }
        log.LogInformation("Ansprechpartner {Ansprechpartner} an Kunde {Kunde} geändert ({Felder})",
            ap.Id, kunde.Id, string.Join(", ", aenderungen.Select(a => a.Feld)));

        var meldung = ap.OdooOffen == AnsprechpartnerOdooFeld.Keine ? null : await NachOdooAsync(kunde, ap, ct);
        return Antwort.Ok(new AnsprechpartnerErgebnis(ap.Id, Offen(ap),
            meldung is null ? "Gespeichert." : $"Gespeichert. {meldung}"));
    }

    /// <summary>Eine hier gemachte Änderung bzw. Neuanlage (erneut) nach Odoo übertragen.</summary>
    public async Task<Antwort> UebertragenAsync(int kundeId, int id, CancellationToken ct)
    {
        if (ImportLaeuft() is { } sperre)
            return sperre;
        var kunde = await db.Kunden.Include(k => k.Ansprechpartner).FirstOrDefaultAsync(k => k.Id == kundeId, ct);
        var ap = kunde?.Ansprechpartner.FirstOrDefault(a => a.Id == id);
        if (kunde is null || ap is null)
            return Antwort.Nein(StatusCodes.Status404NotFound, "Ansprechpartner nicht gefunden.");
        if (ap.OdooOffen == AnsprechpartnerOdooFeld.Keine)
            return Antwort.Ok(new AnsprechpartnerErgebnis(ap.Id, false, "Der Ansprechpartner steht bereits so in Odoo."));

        var meldung = await NachOdooAsync(kunde, ap, ct);
        return Antwort.Ok(new AnsprechpartnerErgebnis(ap.Id, Offen(ap), meldung ?? "In Odoo eingetragen."));
    }

    /// <summary>
    /// Schreibt die offenen Felder nach Odoo und hält das Ergebnis am Ansprechpartner fest.
    /// Liefert den Klartext für die Oberfläche; <c>null</c> = steht jetzt im echten Odoo.
    /// </summary>
    private async Task<string?> NachOdooAsync(Kunde kunde, Ansprechpartner ap, CancellationToken ct)
    {
        var meldung = await SchreibenAsync(kunde, ap, ct);
        ap.OdooHinweis = ap.OdooOffen == AnsprechpartnerOdooFeld.Keine ? null : Kuerzen(meldung ?? "", 500);
        try
        {
            // Was in Odoo geschehen ist, festhalten — auch wenn der Aufrufer inzwischen abgebrochen hat
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Jemand hat den Ansprechpartner währenddessen geändert: Die Markierung bleibt; der nächste
            // Versuch (oder der Import) findet den Kontakt in Odoo vor und verknüpft ihn
            log.LogWarning("Ansprechpartner {Ansprechpartner}: Stand der Odoo-Übertragung ließ sich nicht festhalten (parallel geändert)", ap.Id);
            await db.Entry(ap).ReloadAsync(CancellationToken.None);
        }
        return meldung;
    }

    private async Task<string?> SchreibenAsync(Kunde kunde, Ansprechpartner ap, CancellationToken ct)
    {
        if (kunde.OdooId is not { } firmaId)
        {
            ap.OdooOffen = AnsprechpartnerOdooFeld.Keine;
            return null;
        }

        OdooSchreibZugang.SchreibVerbindung verbindung;
        try
        {
            verbindung = await schreibZugang.SchreibClientAsync(ct);
        }
        catch (InvalidOperationException ex)
        {
            // Klartext aus OdooSchreibRegeln (ausgeschaltet, Testdatenbank abgelaufen …)
            return $"In Odoo steht es noch nicht: {ex.Message}";
        }

        var test = verbindung.Ziel == OdooSchreibZiel.Test;
        var vergeben = kunde.Ansprechpartner.Where(a => a.Id != ap.Id && a.OdooId is not null).Select(a => a.OdooId!.Value).ToHashSet();
        AnsprechpartnerSchreibErgebnis ergebnis;
        try
        {
            ergebnis = await AnsprechpartnerOdoo
                .SchreibenAsync(verbindung.Odoo, ap, firmaId, kunde.Firmenname, ap.OdooOffen, firmaPruefen: test, vergeben)
                .WaitAsync(Wartezeit, ct);
        }
        catch (Exception ex) when (IstOdooStoerung(ex))
        {
            log.LogWarning("Ansprechpartner {Ansprechpartner}: Schreiben nach Odoo fehlgeschlagen ({Art})", ap.Id, Art(ex));
            return "In Odoo steht es noch nicht: Odoo war nicht erreichbar oder hat die Änderung abgelehnt.";
        }

        var zusatz = ergebnis.Hinweise is { Count: > 0 } hinweise ? " " + string.Join(' ', hinweise) : "";
        switch (ergebnis.Ausgang)
        {
            case AnsprechpartnerSchreibAusgang.FirmaFehlt:
                return test
                    ? "Die Odoo-Testdatenbank kennt diese Firma nicht — ihre Kopie ist älter als der Kunde. Im echten Odoo steht die Änderung noch nicht."
                    : "In Odoo steht es noch nicht: Odoo kennt die Firma dieses Kunden nicht (mehr) — bitte dort prüfen.";
            case AnsprechpartnerSchreibAusgang.AndereFirma:
                return "In der Odoo-Testdatenbank steht unter der Nummer dieser Firma eine andere Firma — es wurde nichts geschrieben.";
            case AnsprechpartnerSchreibAusgang.KontaktFehlt:
                return test
                    ? "Die Odoo-Testdatenbank kennt diesen Kontakt nicht — ihre Kopie ist älter als der Kontakt. Im echten Odoo steht die Änderung noch nicht."
                    : "In Odoo steht es noch nicht: Odoo kennt diesen Kontakt nicht (mehr) — bitte dort prüfen.";
            case AnsprechpartnerSchreibAusgang.AndererKontakt:
                return "In Odoo steht es noch nicht: Der Kontakt hängt dort an einer anderen Firma — bitte in Odoo prüfen.";
        }

        if (test)
            // Die Nummer aus der Testdatenbank wird nie übernommen — Test und Produktiv nicht vermischen
            return "Probebetrieb: Die Änderung steht in der Odoo-Testdatenbank, im echten Odoo noch nicht." + zusatz;

        if (ap.OdooId is null && ergebnis.OdooId is { } neueId)
        {
            // Die Nummer darf hier nur einmal vorkommen (der Import erkennt Kontakte an ihr)
            if (await db.Ansprechpartner.AnyAsync(a => a.OdooId == neueId && a.Id != ap.Id, CancellationToken.None))
                return "In Odoo steht es noch nicht: Den passenden Odoo-Kontakt führt die Kundenzentrale schon an anderer Stelle — bitte auf Dubletten prüfen.";
            ap.OdooId = neueId;
        }
        ap.OdooOffen = ergebnis.NichtGeschrieben;
        log.LogInformation("Ansprechpartner {Ansprechpartner}: nach Odoo übertragen ({Ausgang})", ap.Id, ergebnis.Ausgang);
        if (ergebnis.NichtGeschrieben != AnsprechpartnerOdooFeld.Keine)
            return $"In Odoo eingetragen, aber nicht vollständig: {zusatz.Trim()}";
        return null;
    }

    private Antwort? ImportLaeuft() => import.Laeuft
        ? Antwort.Nein(StatusCodes.Status409Conflict,
            "Gerade läuft der Odoo-Import. Bitte in ein paar Minuten noch einmal speichern — sonst könnte der Import die Änderung überschreiben.")
        : null;

    /// <summary>Eingabe in geprüfte, bereinigte Angaben; <c>null</c> mit Klartext in <paramref name="fehler"/>.</summary>
    private static AnsprechpartnerDaten? Daten(AnsprechpartnerEingabe e, out string? fehler)
    {
        Anrede? anrede = (e.Anrede ?? "").Trim() switch
        {
            "" => Anrede.Keine,
            "Herr" => Anrede.Herr,
            "Frau" => Anrede.Frau,
            _ => null,
        };
        if (anrede is null)
        {
            fehler = "Die Anrede ist unbekannt — bitte Herr, Frau oder keine wählen.";
            return null;
        }
        var daten = AnsprechpartnerRegeln.Bereinigen(new AnsprechpartnerDaten(
            anrede.Value, e.Titel, e.Vorname, e.Nachname, e.Position, e.Email, e.TelefonFestnetz, e.TelefonMobil,
            e.Notiz, e.Vertrag, e.Aktiv));
        fehler = AnsprechpartnerRegeln.Fehler(daten);
        return fehler is null ? daten : null;
    }

    private static bool Offen(Ansprechpartner ap) => ap.OdooOffen != AnsprechpartnerOdooFeld.Keine;

    /// <summary>„Frau Dr. Eva Muster“ — für den Verlauf.</summary>
    private static string Bezeichnung(Ansprechpartner ap) =>
        string.Join(' ', new[] { AnsprechpartnerRegeln.AnredeText(ap.Anrede), ap.Anzeigename() }.Where(t => !string.IsNullOrWhiteSpace(t)));

    private static string? Zeilen(IEnumerable<AnsprechpartnerAenderung> aenderungen)
    {
        var zeilen = aenderungen.Select(a => a.Alt is null ? $"{a.Feld}: {a.Neu}" : $"{a.Feld}: {a.Alt} → {a.Neu ?? "(leer)"}").ToList();
        return zeilen.Count == 0 ? null : string.Join('\n', zeilen);
    }

    private static Aktivitaet Eintrag(int kundeId, int? mitarbeiterId, string betreff, string? inhalt) => new()
    {
        KundeId = kundeId,
        Typ = AktivitaetsTyp.System,
        // In der Akte unter „Feldänderungen“ — kein Meilenstein, keine Kommunikation
        Stufe = AktivitaetsStufe.Feldaenderung,
        Zeitpunkt = DateTime.UtcNow,
        MitarbeiterId = mitarbeiterId,
        Richtung = AktivitaetsRichtung.Intern,
        Betreff = betreff,
        Inhalt = inhalt,
    };

    private static bool IstOdooStoerung(Exception ex) =>
        ex is HttpRequestException or TaskCanceledException or TimeoutException or InvalidOperationException or JsonException;

    /// <summary>Nur die Art der Störung gehört ins Log — Odoos Antworttext nicht.</summary>
    private static string Art(Exception ex) => ex is OdooFehlerException o ? o.Art ?? "Odoo-Fehler" : ex.GetType().Name;

    private static string Kuerzen(string text, int max) => text.Length <= max ? text : text[..max];
}
