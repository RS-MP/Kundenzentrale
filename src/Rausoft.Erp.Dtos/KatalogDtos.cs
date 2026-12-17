namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Produktkatalog (ANFORDERUNGEN.md, „Produktkatalog“ und „Angebot — Vorgaben
// von MP“, 15.12.2026): Man wählt eine Vorlage, markiert Stufe und Volumen —
// daraus entstehen die Positionen eines Angebots, samt der abhängigen
// einmaligen Einrichtung. Der Katalog hat keine eigenen Preise: Er rechnet
// mit der importierten Preisliste (PreislisteDaten). Die Odoo-Produkte sind
// bewusst nicht die Vorlage (Produktleichen, SaaS dort unsauber angelegt).
// Diese Datei rechnet nur; gespeichert wird hier nichts.
// ---------------------------------------------------------------------------

/// <summary>Antwort der Katalog-Seite: die Preisliste, mit der gerechnet wird. Nur Vertrieb, Admin, Compliance.</summary>
public record KatalogAnsicht(PreislisteDaten? Daten);

/// <summary>Für den Menüpunkt: Darf der Angemeldete den Produktkatalog sehen?</summary>
public record KatalogZugang(bool Darf);

/// <summary>Ein gewähltes Sanktionslisten-Paket; die Anzahl zählt nur bei der Einzelliste.</summary>
public record KatalogPaketWahl(string Schluessel, int Anzahl = 1);

/// <summary>Was im Katalog markiert wurde.</summary>
public record KatalogAuswahl
{
    /// <summary><see cref="Angebotskatalog.VorlageSaas"/> oder <see cref="Angebotskatalog.VorlageWorldcheck"/>.</summary>
    public string Vorlage { get; init; } = Angebotskatalog.VorlageSaas;

    /// <summary>Schlüssel der Stufe, z. B. „professional“.</summary>
    public string? Stufe { get; init; }

    /// <summary>Stammdaten-Volumen der gewählten Volumenstufe, z. B. 5000.</summary>
    public long? Stammdaten { get; init; }

    /// <summary>Benutzer über die in der Stufe enthaltenen hinaus.</summary>
    public int ZusatzBenutzer { get; init; }

    /// <summary>Name der Benutzer-Pauschale (z. B. „Unlimited“) statt einzelner Zusatz-Benutzer.</summary>
    public string? BenutzerPauschale { get; init; }

    public List<string> Addons { get; init; } = [];

    public List<KatalogPaketWahl> Pakete { get; init; } = [];

    public string? WorldcheckPaket { get; init; }

    public long? WorldcheckStammdaten { get; init; }

    /// <summary>
    /// Erweiterung eines laufenden Abos (Upsell): Stufe und Volumen sagen nur, was der Kunde schon hat —
    /// für Verfügbarkeit, Enthaltenes und Benutzerstaffel. Grundposition und Schulung kommen nicht aufs Angebot.
    /// </summary>
    public bool NurZusatz { get; init; }

    /// <summary>
    /// Nur bei <see cref="NurZusatz"/>: Schlüssel der Grundposition, die der Kunde heute hat (z. B.
    /// „saas.professional.5000“). Sind Stufe oder Volumen anders markiert, ist das ein Wechsel — die
    /// neue Grundposition kommt aufs Angebot, die bisherige zieht das Angebot ab. Leer = unbekannt
    /// (Abo aus Odoo): Die Markierung sagt dann nur, was der Kunde hat.
    /// </summary>
    public string? BisherGrund { get; init; }

    /// <summary>Nur bei <see cref="NurZusatz"/>: zusätzliche Benutzer, die der Kunde schon bezahlt.</summary>
    public int BisherBenutzer { get; init; }
}

public enum KatalogAbrechnung
{
    /// <summary>Wiederkehrend; der Preis gilt je Monat.</summary>
    Monatlich = 0,
    Einmalig = 1,
}

/// <summary>
/// Eine Position, wie sie aufs Angebot käme. <see cref="Schluessel"/> bleibt über Preislisten-Versionen
/// gleich (z. B. „saas.professional.5000“) — daran hängt später die Zuordnung der Odoo-Produkte.
/// </summary>
/// <param name="Einzelpreis">Null, wenn die Preisliste keinen festen Preis nennt — dann steht er in <paramref name="PreisText"/>.</param>
/// <param name="Abhaengig">Kam nicht durch eine eigene Markierung, sondern folgt aus einer anderen Position (Einrichtung).</param>
public record KatalogPosition(
    string Schluessel, string Bezeichnung, string? Zusatz, decimal Menge, string Einheit,
    decimal? Einzelpreis, string? PreisText, KatalogAbrechnung Abrechnung, bool Abhaengig = false)
{
    public decimal? Gesamt => Einzelpreis is { } preis ? Math.Round(preis * Menge, 2, MidpointRounding.AwayFromZero) : null;
}

/// <param name="Hinweise">Was an der Auswahl nicht passt oder fehlt — in Worten für den Vertrieb.</param>
/// <param name="OhneFestenPreis">Mindestens eine Position ist „auf Anfrage“; die Summen sind dann unvollständig.</param>
public record KatalogErgebnis(
    List<KatalogPosition> Positionen, decimal SummeMonat, decimal SummeJahr, decimal SummeEinmalig,
    List<string> Hinweise, bool OhneFestenPreis);

/// <summary>Rechnet aus Preisliste und Auswahl die Positionen eines Angebots.</summary>
public static class Angebotskatalog
{
    public const string VorlageSaas = "saas";
    /// <summary>World-Check allein, für einen Kunden, der das SaaS schon hat.</summary>
    public const string VorlageWorldcheck = "worldcheck";

    public const string NameEinrichtung = "Schulung inkl. Einrichtung";

    /// <summary>Volumenstufen, die es für diese Stufe gibt (Preis oder „auf Anfrage“, nicht leer).</summary>
    public static List<PreislisteVolumenstufe> VolumenFuer(PreislisteDaten p, string stufe) =>
        p.Volumenstufen.Where(v => v.Preise.TryGetValue(stufe, out var preis) && !preis.IstLeer).ToList();

    /// <summary>Ist ein Add-on oder World-Check ab dieser Stufe zu haben? Ohne Angabe oder ohne gewählte Stufe: ja.</summary>
    public static bool VerfuegbarAb(PreislisteDaten p, string? verfuegbarAb, string? stufe)
    {
        if (string.IsNullOrWhiteSpace(verfuegbarAb) || stufe is null)
            return true;
        var ab = p.Stufen.FindIndex(s => Gleich(s.Schluessel, verfuegbarAb));
        var gewaehlt = p.Stufen.FindIndex(s => Gleich(s.Schluessel, stufe));
        // Unbekannter Schlüssel in der Preisliste soll nichts sperren
        return ab < 0 || gewaehlt < 0 || gewaehlt >= ab;
    }

    /// <summary>
    /// Ist das Add-on in dieser Stufe schon enthalten? Dann gehört es nicht in die Auswahl und nicht
    /// als Position aufs Angebot (MP 15.12.2026). Die Preisliste sagt das nicht als eigenes Feld,
    /// sondern über den Preis 0 oder im Hinweis („in PROFESSIONAL/ENTERPRISE inklusive“,
    /// „ab PROFESSIONAL inklusive“) — der wird hier gelesen.
    /// </summary>
    public static bool Inklusive(PreislisteDaten p, PreislisteAddon addon, string? stufe)
    {
        if (stufe is null || !VerfuegbarAb(p, addon.VerfuegbarAb, stufe))
            return false;
        if (addon.PreisMonat?.Zahl == 0)
            return true;
        var hinweis = addon.VerfuegbarkeitHinweis;
        if (hinweis is null || !hinweis.Contains("inklusiv", StringComparison.OrdinalIgnoreCase))
            return false;
        var gewaehlt = p.Stufen.FindIndex(s => Gleich(s.Schluessel, stufe));
        if (gewaehlt < 0)
            return false;
        // „ab X inklusive“ gilt für X und alle höheren Stufen, sonst muss die Stufe selbst genannt sein
        for (var i = 0; i <= gewaehlt; i++)
            if (hinweis.Contains("ab " + p.Stufen[i].Name, StringComparison.OrdinalIgnoreCase))
                return true;
        return hinweis.Contains(p.Stufen[gewaehlt].Name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Staffelstufe der Benutzer. Es zählen immer alle Benutzer — auch die in der Stufe enthaltenen
    /// (MP 15.12.2026); bezahlt werden die zusätzlichen, alle zum Preis dieser Staffelstufe.
    /// </summary>
    /// <param name="benutzerGesamt">Enthaltene plus zusätzliche Benutzer.</param>
    public static PreislisteBenutzerStufe? BenutzerStufe(PreislisteDaten p, int benutzerGesamt) =>
        benutzerGesamt <= 0
            ? null
            : p.BenutzerStaffel?.Stufen.FirstOrDefault(s => benutzerGesamt >= s.Von && (s.Bis is null || benutzerGesamt <= s.Bis));

    /// <param name="u">Sprache der Positionen; ohne Angabe Deutsch. Englisch nimmt die Übersetzung aus dem Wiki.</param>
    public static KatalogErgebnis Berechnen(PreislisteDaten p, KatalogAuswahl a, Uebersetzer? u = null)
    {
        u ??= Uebersetzer.Deutsch;
        var positionen = new List<KatalogPosition>();
        var hinweise = new List<string>();
        var saas = a.Vorlage != VorlageWorldcheck;
        var stufe = saas && a.Stufe is not null ? p.Stufen.FirstOrDefault(s => Gleich(s.Schluessel, a.Stufe)) : null;

        if (saas)
        {
            if (stufe is null)
                hinweise.Add(a.NurZusatz ? "Bitte die Stufe markieren, die der Kunde hat." : "Bitte eine Stufe markieren.");
            else
                Saas(p, a, stufe, positionen, hinweise, u);
        }
        Worldcheck(p, a, saas ? stufe : null, positionen, hinweise, u);

        decimal Summe(KatalogAbrechnung art) => positionen.Where(x => x.Abrechnung == art).Sum(x => x.Gesamt ?? 0m);
        var monat = Summe(KatalogAbrechnung.Monatlich);
        return new KatalogErgebnis(positionen, monat, monat * 12, Summe(KatalogAbrechnung.Einmalig), hinweise,
            positionen.Any(x => x.Einzelpreis is null));
    }

    private static void Saas(PreislisteDaten p, KatalogAuswahl a, PreislisteStufe stufe,
        List<KatalogPosition> positionen, List<string> hinweise, Uebersetzer u)
    {
        // Stufe und Volumen: die Grundposition
        var volumen = a.Stammdaten is { } menge ? VolumenFuer(p, stufe.Schluessel).FirstOrDefault(v => v.Stammdaten == menge) : null;
        var grund = volumen is null ? null : $"saas.{stufe.Schluessel}.{volumen.Stammdaten}";
        // Erweiterung: Die Grundposition kommt nur aufs Angebot, wenn Stufe oder Volumen wechseln
        var wechsel = a.NurZusatz && a.BisherGrund is not null && grund is not null && !Gleich(grund, a.BisherGrund);
        if (a.NurZusatz && !wechsel)
        {
            if (a.BisherGrund is not null && a.Stammdaten is not null && volumen is null)
                hinweise.Add($"{stufe.Name} gibt es nicht mit {Zahl(a.Stammdaten.Value)} Stammdaten — bitte ein anderes Volumen oder eine andere Stufe wählen.");
            volumen = null; // der Kunde hat sein Grundprodukt schon
        }
        else if (a.Stammdaten is null)
            hinweise.Add("Bitte das Stammdaten-Volumen markieren.");
        else if (volumen is null)
            hinweise.Add($"{stufe.Name} gibt es nicht mit {Zahl(a.Stammdaten.Value)} Stammdaten — bitte ein anderes Volumen oder eine andere Stufe wählen.");
        else
            positionen.Add(Position($"saas.{stufe.Schluessel}.{volumen.Stammdaten}", $"{p.Produkt} {stufe.Name}",
                Bis(u, volumen.Label is { } label && label.Any(char.IsLetter) ? u.Text(label) : u.Zahl(volumen.Stammdaten)), 1, "Monat",
                volumen.Preise[stufe.Schluessel], KatalogAbrechnung.Monatlich));

        // Abhängig von der Stufe: Schulung inkl. Einrichtung (MP 15.12.2026). Bei 0 € entfällt die Position.
        if (volumen is not null && !a.NurZusatz && stufe.SetupEinmalig is { IstLeer: false } setup && setup.Zahl != 0)
            positionen.Add(Position($"setup.{stufe.Schluessel}", u.T(NameEinrichtung, "Training incl. setup"),
                stufe.SetupHinweis is { } setupHinweis ? u.Text(setupHinweis) : null, 1, "einmalig",
                setup, KatalogAbrechnung.Einmalig, abhaengig: true));

        // Benutzer über die enthaltenen hinaus
        if (!string.IsNullOrWhiteSpace(a.BenutzerPauschale))
        {
            var pauschale = p.BenutzerStaffel?.Pauschalen?.FirstOrDefault(x => Gleich(x.Name, a.BenutzerPauschale));
            if (pauschale is null)
                hinweise.Add($"Die Benutzer-Pauschale „{a.BenutzerPauschale}“ steht nicht in der Preisliste.");
            else if (pauschale.NurStufe is not null && !Gleich(pauschale.NurStufe, stufe.Schluessel))
                hinweise.Add($"Die Benutzer-Pauschale „{pauschale.Name}“ gibt es nur in {StufenName(p, pauschale.NurStufe)}.");
            else
                positionen.Add(Position($"benutzer.{Kennung(pauschale.Name)}", u.T($"Benutzer {pauschale.Name}", $"Users {u.Text(pauschale.Name)}"), null, 1, "Monat",
                    pauschale.PreisMonat, KatalogAbrechnung.Monatlich));
        }
        else if (a.ZusatzBenutzer > 0)
        {
            // Alle zählen: enthaltene, schon bezahlte und neue. Bei einer Erweiterung ersetzt die Position die
            // bisherige — alle zusätzlichen Benutzer zum Preis der neuen Staffelstufe.
            var enthalten = stufe.InklusiveBenutzer ?? 0;
            var bisher = a.NurZusatz ? Math.Max(0, a.BisherBenutzer) : 0;
            var gesamt = enthalten + bisher + a.ZusatzBenutzer;
            var staffel = BenutzerStufe(p, gesamt);
            if (staffel is null)
                hinweise.Add($"Für {gesamt} Benutzer nennt die Preisliste keine Staffel.");
            else
                positionen.Add(Position("benutzer", u.T("Zusätzliche Benutzer", "Additional users"),
                    $"{u.T("Staffel", "Tier")} {staffel.Von}{(staffel.Bis is { } bis ? $"–{bis}" : "+")}: " +
                    u.T($"{gesamt} Benutzer gesamt, davon {enthalten} enthalten", $"{gesamt} users in total, {enthalten} of them included"),
                    bisher + a.ZusatzBenutzer, "Benutzer/Monat", staffel.PreisProBenutzerMonat, KatalogAbrechnung.Monatlich));
        }

        foreach (var schluessel in a.Addons.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var addon = p.Addons.FirstOrDefault(x => Gleich(x.Schluessel, schluessel));
            if (addon is null)
            {
                hinweise.Add($"Das Add-on „{schluessel}“ steht nicht in der Preisliste.");
                continue;
            }
            if (!VerfuegbarAb(p, addon.VerfuegbarAb, stufe.Schluessel))
            {
                hinweise.Add($"{addon.Name} gibt es erst ab {StufenName(p, addon.VerfuegbarAb!)}.");
                continue;
            }
            if (Inklusive(p, addon, stufe.Schluessel))
            {
                hinweise.Add($"{addon.Name} ist in {stufe.Name} schon enthalten.");
                continue;
            }
            positionen.Add(Position($"addon.{addon.Schluessel}", u.Text(addon.Name),
                addon.VerfuegbarkeitHinweis is { } verfuegbar ? u.Text(verfuegbar) : null, 1, "Monat",
                addon.PreisMonat, KatalogAbrechnung.Monatlich));
            if (addon.EinrichtungEinmalig is { IstLeer: false } einrichtung && einrichtung.Zahl != 0)
                positionen.Add(Position($"addon.{addon.Schluessel}.einrichtung", u.T($"Einrichtung {addon.Name}", $"Setup {u.Text(addon.Name)}"),
                    addon.EinrichtungHinweis is { } einrichtungHinweis ? u.Text(einrichtungHinweis) : null, 1, "einmalig", einrichtung, KatalogAbrechnung.Einmalig, abhaengig: true));
        }

        foreach (var wahl in a.Pakete.Where(w => w.Anzahl > 0).DistinctBy(w => w.Schluessel.ToLowerInvariant()))
        {
            var paket = p.SanktionslistenPakete?.Pakete.FirstOrDefault(x => Gleich(x.Schluessel, wahl.Schluessel));
            if (paket is null)
                hinweise.Add($"Das Sanktionslisten-Paket „{wahl.Schluessel}“ steht nicht in der Preisliste.");
            else
                positionen.Add(Position($"paket.{paket.Schluessel}", u.T($"Sanktionslisten: {paket.Name}", $"Sanctions lists: {u.Text(paket.Name)}"),
                    paket.Listen.Count > 0 ? string.Join(", ", paket.Listen) : paket.Hinweis is { } paketHinweis ? u.Text(paketHinweis) : null,
                    wahl.Anzahl, "Monat", paket.PreisMonat, KatalogAbrechnung.Monatlich));
        }
    }

    private static void Worldcheck(PreislisteDaten p, KatalogAuswahl a, PreislisteStufe? stufe,
        List<KatalogPosition> positionen, List<string> hinweise, Uebersetzer u)
    {
        if (string.IsNullOrWhiteSpace(a.WorldcheckPaket))
        {
            if (a.Vorlage == VorlageWorldcheck)
                hinweise.Add("Bitte ein World-Check-Paket markieren.");
            return;
        }
        var paket = p.Worldcheck?.Pakete.FirstOrDefault(x => Gleich(x.Schluessel, a.WorldcheckPaket));
        if (paket is null)
        {
            hinweise.Add($"Das World-Check-Paket „{a.WorldcheckPaket}“ steht nicht in der Preisliste.");
            return;
        }
        if (stufe is not null && !VerfuegbarAb(p, p.Worldcheck!.VerfuegbarAb, stufe.Schluessel))
        {
            hinweise.Add($"World-Check gibt es erst ab {StufenName(p, p.Worldcheck.VerfuegbarAb!)}.");
            return;
        }
        var staffel = a.WorldcheckStammdaten is { } menge ? paket.Staffel.FirstOrDefault(s => s.Stammdaten == menge) : null;
        if (a.WorldcheckStammdaten is null)
            hinweise.Add("Bitte das Volumen für World-Check markieren.");
        else if (staffel is null)
            hinweise.Add($"World-Check {paket.Name} gibt es nicht mit {Zahl(a.WorldcheckStammdaten.Value)} Stammdaten.");
        else
            positionen.Add(Position($"worldcheck.{paket.Schluessel}.{staffel.Stammdaten}", $"World-Check {paket.Name}",
                Bis(u, u.Zahl(staffel.Stammdaten)), 1, "Monat", staffel.PreisMonat, KatalogAbrechnung.Monatlich));
    }

    private static KatalogPosition Position(string schluessel, string bezeichnung, string? zusatz, decimal menge, string einheit,
        PreisWert? preis, KatalogAbrechnung abrechnung, bool abhaengig = false) =>
        new(schluessel, bezeichnung, string.IsNullOrWhiteSpace(zusatz) ? null : zusatz, menge, einheit,
            preis?.Zahl, preis?.Zahl is null ? preis?.Text ?? "auf Anfrage" : null, abrechnung, abhaengig);

    private static string Bis(Uebersetzer u, string menge) => u.T($"bis {menge} Stammdaten", $"up to {menge} master data records");

    private static string StufenName(PreislisteDaten p, string schluessel) =>
        p.Stufen.FirstOrDefault(s => Gleich(s.Schluessel, schluessel))?.Name ?? schluessel;

    /// <summary>Tausenderpunkte wie in der Preisliste — unabhängig von der Sprache des Browsers.</summary>
    private static string Zahl(long zahl) => zahl.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("de-DE"));

    private static string Kennung(string name) => name.Trim().ToLowerInvariant().Replace(' ', '-');

    private static bool Gleich(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Was ein Angebot aus dem Katalog enthält — zurückgelesen aus den Schlüsseln seiner Positionen.
/// Danach umranden die Nachschaltseiten rot, was der Kunde angeboten bekommt (MP 15.12.2026).
/// </summary>
public record KatalogMarkierung(
    string? Stufe, long? Stammdaten, IReadOnlySet<string> Addons, IReadOnlySet<string> Pakete,
    string? WorldcheckPaket, long? WorldcheckStammdaten, int ZusatzBenutzer, bool BenutzerPauschale)
{
    public static KatalogMarkierung Aus(IEnumerable<(string? Schluessel, decimal Menge)> positionen)
    {
        string? stufe = null, wcPaket = null;
        long? stammdaten = null, wcStammdaten = null;
        var addons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pakete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var benutzer = 0;
        var pauschale = false;
        foreach (var (schluessel, menge) in positionen)
        {
            if (string.IsNullOrWhiteSpace(schluessel))
                continue;
            var teile = schluessel.Split('.');
            switch (teile[0])
            {
                case "saas" when teile.Length == 3 && long.TryParse(teile[2], out var volumen):
                    (stufe, stammdaten) = (teile[1], volumen);
                    break;
                case "worldcheck" when teile.Length == 3 && long.TryParse(teile[2], out var volumen):
                    (wcPaket, wcStammdaten) = (teile[1], volumen);
                    break;
                // „addon.x.einrichtung“ ist die abhängige Einrichtung, kein eigenes Add-on
                case "addon" when teile.Length == 2:
                    addons.Add(teile[1]);
                    break;
                case "paket" when teile.Length == 2:
                    pakete.Add(teile[1]);
                    break;
                case "benutzer" when teile.Length == 1:
                    benutzer = (int)Math.Clamp(menge, 0, 100_000);
                    break;
                case "benutzer":
                    pauschale = true;
                    break;
            }
        }
        return new KatalogMarkierung(stufe, stammdaten, addons, pakete, wcPaket, wcStammdaten, benutzer, pauschale);
    }
}
