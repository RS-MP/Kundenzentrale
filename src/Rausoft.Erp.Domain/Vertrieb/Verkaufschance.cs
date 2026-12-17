using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Vertrieb;

/// <summary>
/// Verkaufschance (ANFORDERUNGEN.md, „Umstellung von Angebot, Abo und Rechnung“, MP 15.12.2026):
/// der Weg eines Interessenten durch die Stufen der Pipeline bis „gewonnen“ oder „verloren“.
/// Sie entsteht aus einer Website-Anfrage, von Hand (Telefon, Messe, Partner-Tipp) oder einmalig
/// aus Odoo (<see cref="OdooLeadId"/>). Aktivitäten und Wiedervorlagen sind gewöhnliche Aufgaben
/// (<see cref="Aufgabe.VerkaufschanceId"/>) — es gibt keine zweite Liste.
/// <para>
/// Bewusst ohne erwarteten Umsatz und Wahrscheinlichkeit, ohne eigene Nummer: Angebote führt bis
/// zum Stichtag Odoo.
/// </para>
/// </summary>
public class Verkaufschance
{
    public int Id { get; set; }

    public required string Titel { get; set; }

    /// <summary>Zugeordneter Kunde; leer, solange die Firma noch nicht im Bestand ist.</summary>
    public int? KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    /// <summary>Firmenname, solange kein Kunde zugeordnet ist (oder wie ihn der Interessent nannte).</summary>
    public string? Firma { get; set; }
    public string? Kontakt { get; set; }
    public string? Email { get; set; }
    public string? Telefon { get; set; }

    public int StufeId { get; set; }
    public VerkaufsStufe? Stufe { get; set; }
    /// <summary>Seit wann die Chance in dieser Stufe steht (UTC).</summary>
    public DateTime StufeSeit { get; set; }

    public int? VerkaeuferId { get; set; }
    public Mitarbeiter? Verkaeufer { get; set; }
    /// <summary>Verkäufer als Text, wenn der Odoo-Benutzer keinem Mitarbeiter zugeordnet werden konnte.</summary>
    public string? VerkaeuferName { get; set; }

    public VerkaufschanceStatus Status { get; set; }

    /// <summary>
    /// Zurückgestellt (MP 15.12.2026): Die Chance wartet auf den Kunden oder ruht für eine Zeit.
    /// Bis zu diesem Tag steht sie nicht in der Pipeline (einblendbar); am Tag selbst ist sie von
    /// allein wieder da und zeigt den Grund, bis jemand weitermacht oder neu zurückstellt.
    /// </summary>
    public DateOnly? ZurueckgestelltBis { get; set; }
    public string? ZurueckgestelltGrund { get; set; }

    public string? VerlustGrund { get; set; }
    public DateTime? AbgeschlossenAm { get; set; }

    public string? Notiz { get; set; }

    /// <summary>
    /// Vorgang, mit dem die gewonnene Chance abgearbeitet wird (MP 15.12.2026): beim Gewinnen neu
    /// angelegt oder aus den laufenden Vorgängen des Kunden gewählt. Leer heißt bei einer gewonnenen
    /// Chance: bewusst ohne Vorgang — oder noch nachzuholen.
    /// </summary>
    public int? VorgangId { get; set; }
    public Rausoft.Erp.Domain.Vorgaenge.Vorgang? Vorgang { get; set; }

    /// <summary>Website-Anfrage, aus der die Chance entstanden ist — je Anfrage höchstens eine.</summary>
    public int? AnfrageId { get; set; }
    public Anfrage? Anfrage { get; set; }

    /// <summary>Verkaufschance in Odoo (crm.lead), aus der sie übernommen wurde — macht die Übernahme wiederholbar.</summary>
    public int? OdooLeadId { get; set; }

    public DateTime ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }
    public Mitarbeiter? ErstelltVon { get; set; }

    public List<VerkaufschanceEreignis> Ereignisse { get; set; } = [];

    public byte[] RowVersion { get; set; } = [];
}

public enum VerkaufschanceStatus
{
    Offen = 0,
    Gewonnen = 1,
    Verloren = 2,
}

/// <summary>
/// Stufe der Pipeline (Spalte). „Gewonnen“ und „Verloren“ sind keine Stufen, sondern der Ausgang
/// (<see cref="VerkaufschanceStatus"/>) — die Stufe bleibt stehen und zeigt, wie weit die Chance kam.
/// </summary>
public class VerkaufsStufe
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public int Reihenfolge { get; set; }
    /// <summary>Nicht mehr wählbar; Chancen, die noch darin stehen, bleiben sichtbar.</summary>
    public bool Aktiv { get; set; } = true;
    /// <summary>Stufe in Odoo (crm.stage), aus der sie übernommen wurde.</summary>
    public int? OdooId { get; set; }
    /// <summary>
    /// Diese Stufe ist erreicht, sobald in Odoo ein Angebot für den Kunden angelegt ist
    /// (MP 15.12.2026) — der Odoo-Import hebt offene Chancen dann von selbst hierher. Höchstens eine Stufe.
    /// </summary>
    public bool BeiAngebot { get; set; }

    /// <summary>
    /// Stichwörter (durch Komma getrennt): Eine in die Akte übernommene Mail, deren Betreff eines davon
    /// enthält, hebt die offene Chance des Kunden in diese Stufe — gedacht für die Bestätigung einer
    /// Terminbuchung (MS Bookings → Stufe „Präsentation“, MP 17.12.2026). Jede solche Mail wird an der
    /// Chance als Termin vermerkt, auch wenn die Stufe schon erreicht ist.
    /// </summary>
    public string? EingangBetreff { get; set; }

    /// <summary>
    /// Aufgabe, die beim Verkäufer entsteht, sobald eine Chance diese Stufe erreicht (MP 17.12.2026:
    /// je Stufe einstellbar). Leer = keine Aufgabe.
    /// </summary>
    public string? AufgabeTitel { get; set; }
    public string? AufgabeArt { get; set; }
    /// <summary>Fällig so viele Tage nach dem Erreichen der Stufe.</summary>
    public int AufgabeTage { get; set; }
}

/// <summary>Eine Zeile im Verlauf der Verkaufschance: angelegt, Stufe gewechselt, Notiz, Ausgang.</summary>
public class VerkaufschanceEreignis
{
    public int Id { get; set; }
    public int VerkaufschanceId { get; set; }
    public Verkaufschance? Verkaufschance { get; set; }
    public DateTime Zeitpunkt { get; set; }
    public int? MitarbeiterId { get; set; }
    public Mitarbeiter? Mitarbeiter { get; set; }
    public required string Text { get; set; }

    /// <summary>Was das Ereignis für den Werdegang der Chance bedeutet — Stufe erreicht, Angebot, Termin …</summary>
    public VerkaufschanceEreignisArt Art { get; set; }
    /// <summary>Bei <see cref="VerkaufschanceEreignisArt.Stufe"/>: die erreichte Stufe.</summary>
    public int? StufeId { get; set; }
    /// <summary>Bei Angebot und Bestellung: das eigene Angebot.</summary>
    public int? AngebotId { get; set; }
}

/// <summary>
/// Stationen im Werdegang einer Verkaufschance (MP 17.12.2026: „dass wir sehen, wann der eine
/// Präsentation hatte und ob er mehrere hatte und ob er ein Angebot bekommen hat und welches und wann“).
/// </summary>
public enum VerkaufschanceEreignisArt
{
    /// <summary>Notiz, Zuordnung, Abschluss — steht nur im Verlauf.</summary>
    Vermerk = 0,
    Stufe = 1,
    Angebot = 2,
    Bestellung = 3,
    /// <summary>Bestätigung einer Terminbuchung — jede zählt, auch mehrere.</summary>
    Termin = 4,
    /// <summary>Der Kunde hat geantwortet (eingehende Mail in der Akte) — nur vermerkt, ohne Wechsel der Stufe.</summary>
    Antwort = 5,
}

/// <summary>Regeln der Pipeline, ohne Datenbank prüfbar.</summary>
public static class VerkaufschancenRegeln
{
    /// <summary>Stufen für den Anfang, falls noch keine gepflegt oder aus Odoo übernommen sind.</summary>
    public static readonly string[] StandardStufen = ["Neu", "Qualifiziert", "Angebot"];

    public const int MaxTitel = 300;
    public const int MaxNotiz = 4000;
    public const int MaxGrund = 300;

    /// <summary>Strang-Schlüssel der Aufgaben und Verlaufseinträge einer Chance.</summary>
    public static string StrangSchluessel(int id) => $"chance:{id}";

    public static string Bezug(string titel)
    {
        var text = $"Verkaufschance: {titel}";
        return text.Length <= 300 ? text : text[..300];
    }

    /// <summary>Wer auf der Karte steht: der zugeordnete Kunde, sonst die Firma laut Chance, sonst der Kontakt.</summary>
    public static string Anzeige(string? kunde, string? firma, string? kontakt) =>
        Erster(kunde, firma, kontakt) ?? "ohne Firma";

    /// <summary>
    /// Titel, wenn keiner angegeben ist: „Infomappe – Muster GmbH“ bei einer Website-Anfrage,
    /// sonst der Firmen- oder Kontaktname.
    /// </summary>
    public static string TitelVorschlag(string? formular, string? firma, string? kontakt)
    {
        var wer = Erster(firma, kontakt);
        var titel = string.IsNullOrWhiteSpace(formular) ? wer ?? "Verkaufschance"
            : wer is null ? formular.Trim() : $"{formular.Trim()} – {wer}";
        return titel.Length <= MaxTitel ? titel : titel[..MaxTitel];
    }

    /// <summary>Was zum Speichern fehlt oder nicht passt; <c>null</c>, wenn alles in Ordnung ist.</summary>
    public static string? Pruefen(string? titel, int? kundeId, string? firma, string? kontakt, string? notiz)
    {
        if (string.IsNullOrWhiteSpace(titel) || titel.Trim().Length > MaxTitel)
            return $"Die Verkaufschance braucht einen Titel (höchstens {MaxTitel} Zeichen).";
        if (kundeId is null && Erster(firma, kontakt) is null)
            return "Bitte einen Kunden wählen oder Firma bzw. Kontakt eintragen.";
        if (notiz is { Length: > MaxNotiz })
            return $"Die Notiz ist zu lang (höchstens {MaxNotiz} Zeichen).";
        return null;
    }

    /// <summary>
    /// Ausgang setzen. Ein Verlust braucht einen Grund — sonst weiß später niemand, woran es lag.
    /// </summary>
    public static string? AbschlussPruefen(VerkaufschanceStatus bisher, bool gewonnen, string? grund)
    {
        if (bisher != VerkaufschanceStatus.Offen)
            return "Die Verkaufschance ist schon abgeschlossen — bitte erst wieder öffnen.";
        if (!gewonnen && string.IsNullOrWhiteSpace(grund))
            return "Bitte kurz angeben, warum die Verkaufschance verloren ist.";
        if (grund is { Length: > MaxGrund })
            return $"Der Grund ist zu lang (höchstens {MaxGrund} Zeichen).";
        return null;
    }

    /// <summary>
    /// Automatischer Stufenwechsel (MP 15.12.2026: „niemand soll den Kunden mehr manuell in die neue
    /// Stufe heben“): Eine gesendete E-Mail-Vorlage oder ein Angebot in Odoo hebt eine offene Chance
    /// in die hinterlegte Stufe — aber nur nach vorn. Wer schon weiter ist, bleibt, wo er ist;
    /// zurück geht es nur von Hand.
    /// </summary>
    public static bool RuecktVor(VerkaufschanceStatus status, int aktuelleReihenfolge, int zielReihenfolge, bool zielAktiv) =>
        status == VerkaufschanceStatus.Offen && zielAktiv && zielReihenfolge > aktuelleReihenfolge;

    /// <summary>
    /// Trifft der Betreff einer übernommenen Mail eines der Stichwörter der Stufe? Groß- und
    /// Kleinschreibung zählen nicht; leere Stichwörter treffen nie.
    /// </summary>
    public static bool EingangTrifft(string? stichwoerter, string? betreff) =>
        !string.IsNullOrWhiteSpace(betreff) && Stichwoerter(stichwoerter).Any(s => betreff.Contains(s, StringComparison.OrdinalIgnoreCase));

    public static IEnumerable<string> Stichwoerter(string? text) =>
        (text ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(s => s.Length >= 3);

    public const int MaxAufgabeTage = 365;

    /// <summary>Was an der Automatik einer Stufe nicht passt; <c>null</c>, wenn alles in Ordnung ist.</summary>
    public static string? AutomatikPruefen(string? eingangBetreff, string? aufgabeTitel, string? aufgabeArt, int aufgabeTage)
    {
        if (eingangBetreff is { Length: > 300 })
            return "Die Stichwörter sind zu lang (höchstens 300 Zeichen).";
        if (!string.IsNullOrWhiteSpace(eingangBetreff) && !Stichwoerter(eingangBetreff).Any())
            return "Ein Stichwort braucht mindestens drei Zeichen.";
        if (aufgabeTitel is { Length: > 200 })
            return "Der Titel der Aufgabe ist zu lang (höchstens 200 Zeichen).";
        if (aufgabeArt is { Length: > 50 })
            return "Die Art der Aufgabe ist zu lang.";
        if (aufgabeTage is < 0 or > MaxAufgabeTage)
            return $"Fällig in 0 bis {MaxAufgabeTage} Tagen.";
        return null;
    }

    /// <summary>
    /// Hinweis an einer offenen Chance: Ein Angebot aus der Kundenzentrale, das zu ihr gehört, ist
    /// bestellt. Abgeschlossen wird weiter von Hand (MP 17.12.2026) — so schließt eine Probe-Bestellung
    /// keine echte Chance.
    /// </summary>
    public static string? BestelltHinweisEigen(IEnumerable<(string Kennung, DateTime? BestelltAm)> angebote)
    {
        var bestellt = angebote.Where(a => a.BestelltAm is not null).OrderBy(a => a.BestelltAm).FirstOrDefault();
        return bestellt.Kennung is null ? null
            : $"Angebot {bestellt.Kennung} ist bestellt ({bestellt.BestelltAm!.Value.ToLocalTime():dd.MM.yyyy}) — bitte mit „Gewonnen …“ abschließen.";
    }

    /// <summary>
    /// Welche Chance des Kunden eine Mail betrifft, wenn sie nicht von der Seite einer Chance aus
    /// geschrieben wurde: die einzige offene. Bei mehreren ist es nicht zu entscheiden — dann keine.
    /// </summary>
    public static int? EinzigeOffene(IReadOnlyCollection<int> offeneChancenDesKunden) =>
        offeneChancenDesKunden.Count == 1 ? offeneChancenDesKunden.First() : null;

    /// <summary>
    /// Das erste Angebot (oder der erste Auftrag) des Kunden in Odoo, das seit dem Anlegen der
    /// Chance datiert — ältere gehören zu früheren Geschäften, stornierte zählen nicht.
    /// </summary>
    public static (string Nummer, DateOnly Datum)? ErstesAngebotSeit(
        DateTime chanceErstelltUtc, IEnumerable<(string Nummer, DateOnly? Datum, string? OdooStatus)> angebote)
    {
        var ab = DateOnly.FromDateTime(chanceErstelltUtc.ToLocalTime());
        var treffer = angebote
            .Where(a => a.OdooStatus is "draft" or "sent" or "sale" or "done" && a.Datum is { } d && d >= ab)
            .OrderBy(a => a.Datum).ThenBy(a => a.Nummer).FirstOrDefault();
        return treffer.Nummer is null ? null : (treffer.Nummer, treffer.Datum!.Value);
    }

    /// <summary>
    /// Automatische Zuordnung einer Chance ohne Kunden (MP 15.12.2026): nur, wenn die E-Mail-Adresse
    /// der Chance bei Ansprechpartnern genau eines Kunden steht. Bei mehreren Kunden oder nur
    /// ähnlichem Namen wird vorgeschlagen, nicht geraten.
    /// </summary>
    public static int? EindeutigerKunde(IEnumerable<int> kundenMitDieserAdresse) =>
        kundenMitDieserAdresse.Distinct().Take(2).ToList() is [var einziger] ? einziger : null;

    /// <summary>
    /// Anrede für eine Mail an den Kontakt einer Chance ohne Kunden: Das Website-Formular fragt keine
    /// Anrede ab — „Guten Tag Dana Beispiel“ stimmt immer, „Sehr geehrter Herr …“ wäre geraten.
    /// </summary>
    public static string? AnredeOhneKunde(string? kontakt) =>
        string.IsNullOrWhiteSpace(kontakt) ? null : $"Guten Tag {kontakt.Trim()}";

    /// <summary>So weit in die Zukunft lässt sich eine Chance höchstens zurückstellen.</summary>
    public const int MaxZurueckstellenTage = 730;

    /// <summary>Ausgeblendet ist eine offene Chance, solange ihr Datum noch in der Zukunft liegt.</summary>
    public static bool IstZurueckgestellt(VerkaufschanceStatus status, DateOnly? bis, DateOnly heute) =>
        status == VerkaufschanceStatus.Offen && bis is { } tag && tag > heute;

    /// <summary>
    /// Zurückstellen braucht ein Datum in der Zukunft — sonst käme die Chance nie von allein
    /// wieder — und einen Grund, damit jeder sieht, worauf gewartet wird.
    /// </summary>
    public static string? ZurueckstellenPruefen(VerkaufschanceStatus status, DateOnly? bis, string? grund, DateOnly heute)
    {
        if (status != VerkaufschanceStatus.Offen)
            return "Zurückstellen lässt sich nur eine offene Verkaufschance.";
        if (bis is not { } tag || tag <= heute)
            return "Bitte ein Datum in der Zukunft wählen — an diesem Tag steht die Verkaufschance wieder in der Pipeline.";
        if (tag.DayNumber - heute.DayNumber > MaxZurueckstellenTage)
            return "Höchstens zwei Jahre im Voraus. Was länger ruht, bitte als „verloren“ abschließen — es lässt sich wieder öffnen.";
        if (string.IsNullOrWhiteSpace(grund))
            return "Bitte kurz angeben, worauf gewartet wird.";
        if (grund.Length > MaxGrund)
            return $"Der Grund ist zu lang (höchstens {MaxGrund} Zeichen).";
        return null;
    }

    /// <summary>
    /// Darf dieser Vorgang an die Chance? Er muss zum selben Kunden gehören — eine Chance ohne
    /// Kunden kann keinen Vorgang haben. Gewählt wird beim Gewinnen oder danach, nicht an einer
    /// offenen oder verlorenen Chance.
    /// </summary>
    public static string? VorgangPruefen(VerkaufschanceStatus status, bool gewinntGerade, int? chanceKundeId, int? vorgangKundeId)
    {
        if (status == VerkaufschanceStatus.Verloren || (status == VerkaufschanceStatus.Offen && !gewinntGerade))
            return "Ein Vorgang gehört zu einer gewonnenen Verkaufschance.";
        if (chanceKundeId is null)
            return "Für einen Vorgang muss die Verkaufschance erst einem Kunden zugeordnet sein („Bearbeiten“).";
        if (vorgangKundeId is null)
            return "Den gewählten Vorgang gibt es nicht (mehr).";
        if (vorgangKundeId != chanceKundeId)
            return "Der Vorgang gehört zu einem anderen Kunden als die Verkaufschance.";
        return null;
    }

    /// <summary>
    /// Hinweis „in Odoo bestellt“: Zum Kunden gibt es einen bestätigten Auftrag, der nach dem
    /// Anlegen der Chance datiert. Die Kundenzentrale schlägt dann „gewonnen“ vor, setzt es aber
    /// nicht selbst — ein Kunde kann mehrere Chancen haben.
    /// </summary>
    public static string? BestelltHinweis(DateTime chanceErstelltUtc, IEnumerable<(string Nummer, DateOnly? Datum, bool Bestaetigt)> auftraege)
    {
        var ab = DateOnly.FromDateTime(chanceErstelltUtc.ToLocalTime());
        var treffer = auftraege
            .Where(a => a.Bestaetigt && a.Datum is { } d && d >= ab)
            .OrderBy(a => a.Datum).FirstOrDefault();
        return treffer.Nummer is null ? null
            : $"In Odoo ist Auftrag {treffer.Nummer} vom {treffer.Datum:dd.MM.yyyy} bestätigt.";
    }

    /// <summary>
    /// Was in der Lage-Zeile „Vertrieb“ der Kundenakte steht: eine einzelne Chance mit Stufe und
    /// Titel, mehrere als Zahl. <c>null</c>, wenn keine offen ist.
    /// </summary>
    public static string? LageText(IReadOnlyList<(string Titel, string Stufe)> offene) => offene.Count switch
    {
        0 => null,
        1 => $"Verkaufschance ({offene[0].Stufe}): {(offene[0].Titel.Length <= 70 ? offene[0].Titel : offene[0].Titel[..70] + "…")}",
        _ => $"{offene.Count} Verkaufschancen offen",
    };

    private static string? Erster(params string?[] werte) =>
        werte.FirstOrDefault(w => !string.IsNullOrWhiteSpace(w))?.Trim();
}
