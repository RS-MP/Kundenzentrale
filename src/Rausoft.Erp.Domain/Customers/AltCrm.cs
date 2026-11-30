using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rausoft.Erp.Domain.Customers;

/// <summary>
/// Was beim Anlegen im alten CRM geschrieben wird — dieselben Angaben wie in dessen Maske
/// „Interessent erfassen“.
/// </summary>
public record AltCrmAnlage(
    string Firma, string Strasse, string Plz, string Ort, string? LandAlpha2, string? UStIdNr,
    string ApAnrede, string? ApTitel, string? ApVorname, string? ApName, string? ApAbteilung,
    string? ApTelefon, string? ApEmail);

/// <summary>
/// Regeln für „das alte CRM bleibt der Zähler“ (Entscheidung MP 30.11.2026): Solange das alte
/// CRM wegen der Lizenzverwaltung für ID.prove 2.9x weiterläuft, entsteht die Kundennummer dort —
/// die Kundenzentrale sucht erst nach einem vorhandenen Eintrag, legt sonst den Kunden mit
/// Hauptansprechpartner an und nimmt dessen Nummer. Nur das Anlegen; spätere Änderungen werden
/// nicht nachgezogen. Der eigene Nummernkreis (<see cref="Kundennummern"/>) übernimmt erst,
/// wenn das alte CRM abgeschaltet ist.
/// </summary>
public static partial class AltCrm
{
    /// <summary>Eintrag „keine Anrede“ in der Auswahlliste des alten CRM.</summary>
    public const string AnredeOhne = "----";

    /// <summary>Rechtsformen, an denen der Suchname endet („Muster GmbH & Co. KG“ → „Muster“).</summary>
    private static readonly HashSet<string> Rechtsformen = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmbh", "ggmbh", "mbh", "ag", "kg", "kgaa", "ohg", "gbr", "eg", "ev", "ek", "ug", "se",
        "ltd", "limited", "inc", "plc",
    };

    private static readonly HashSet<string> Bindewoerter = new(StringComparer.OrdinalIgnoreCase) { "&", "+", "und", "co" };

    /// <summary>
    /// Anmeldename, wie ihn das alte CRM in <c>Mitarbeiter.Login</c> führt: das Windows-Konto
    /// ohne Domäne („RS\mp“ → „mp“).
    /// </summary>
    public static string? Login(string? windowsKonto)
    {
        if (string.IsNullOrWhiteSpace(windowsKonto))
            return null;
        var konto = windowsKonto.Trim();
        var schraeg = konto.LastIndexOf('\\');
        if (schraeg >= 0)
            konto = konto[(schraeg + 1)..];
        var at = konto.IndexOf('@');
        if (at > 0)
            konto = konto[..at];
        return konto.Length == 0 ? null : konto;
    }

    /// <summary>
    /// Firmenname für die Suche im alten CRM: der Teil vor der Rechtsform, weil Schreibweisen wie
    /// „GmbH & Co. KG“ in beiden Systemen selten gleich sind. Bleiben weniger als drei Zeichen,
    /// gilt der ganze Name.
    /// </summary>
    public static string? Suchname(string? firmenname)
    {
        if (string.IsNullOrWhiteSpace(firmenname))
            return null;
        var ganz = Leerzeichen().Replace(firmenname.Trim(), " ");
        // „e. V.“ / „e.K.“ / „e. G.“ als ein Wort behandeln
        var woerter = EingetragenKuerzel().Replace(ganz, "e$1").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var ende = Array.FindIndex(woerter, w => Rechtsformen.Contains(w.Trim('.', ',', '(', ')').Replace(".", "")));
        if (ende <= 0)
            return ganz;
        while (ende > 0 && Bindewoerter.Contains(woerter[ende - 1].Trim('.', ',')))
            ende--;
        var kern = string.Join(' ', woerter[..ende]).Trim(' ', ',', '-');
        return kern.Length >= 3 ? kern : ganz;
    }

    /// <summary>
    /// Der Hauptansprechpartner fürs alte CRM: der als solcher gekennzeichnete; sonst der einzige
    /// aktive. Bei mehreren ohne Kennzeichen lieber keiner (das alte CRM führt dann „Zentrale“).
    /// </summary>
    public static Ansprechpartner? Hauptansprechpartner(IEnumerable<Ansprechpartner> alle)
    {
        var aktive = alle.Where(a => a.Aktiv).OrderBy(a => a.Id).ToList();
        return aktive.FirstOrDefault(a => a.Rollen.HasFlag(AnsprechpartnerRolle.Hauptansprechpartner))
               ?? (aktive.Count == 1 ? aktive[0] : null);
    }

    /// <summary>Anschrift fürs alte CRM: Hauptsitz vor Rechnungsanschrift vor sonstigen.</summary>
    public static Adresse? Hauptadresse(IEnumerable<Adresse> alle) =>
        alle.Where(a => a.Aktiv).OrderBy(a => a.Typ).ThenBy(a => a.Id).FirstOrDefault();

    /// <summary>
    /// Stellt die Angaben für das alte CRM zusammen. Dessen Maske verlangt Firma, Straße, PLZ und
    /// Ort — fehlt davon etwas, gibt es keine Anlage und <paramref name="sperre"/> sagt, warum.
    /// </summary>
    public static AltCrmAnlage? Anlage(Kunde kunde, out string? sperre)
    {
        var adresse = Hauptadresse(kunde.Adressen);
        var fehlt = new List<string>();
        if (string.IsNullOrWhiteSpace(kunde.Firmenname)) fehlt.Add("Firmenname");
        if (string.IsNullOrWhiteSpace(adresse?.Strasse)) fehlt.Add("Straße");
        if (string.IsNullOrWhiteSpace(adresse?.Plz)) fehlt.Add("PLZ");
        if (string.IsNullOrWhiteSpace(adresse?.Ort)) fehlt.Add("Ort");
        if (fehlt.Count > 0)
        {
            sperre = $"Zum Anlegen im alten CRM fehlt am Kunden: {string.Join(", ", fehlt)}. " +
                     "Bitte die Anschrift ergänzen (in Odoo, sie kommt mit dem nächsten Abgleich) und dann noch einmal vergeben.";
            return null;
        }

        sperre = null;
        var ap = Hauptansprechpartner(kunde.Ansprechpartner);
        return new AltCrmAnlage(
            kunde.Firmenname.Trim(), adresse!.Strasse.Trim(), adresse.Plz.Trim(), adresse.Ort.Trim(),
            Leer(adresse.Land)?.ToUpperInvariant(), Leer(kunde.UStIdNr),
            ap?.Anrede switch { Anrede.Herr => "Herr", Anrede.Frau => "Frau", _ => AnredeOhne },
            Leer(ap?.Titel), Leer(ap?.Vorname), Leer(ap?.Nachname), Leer(ap?.Position),
            Leer(ap?.TelefonFestnetz) ?? Leer(ap?.TelefonMobil), Leer(ap?.Email));
    }

    /// <summary>Vermerk am neuen Eintrag, damit im alten CRM erkennbar ist, woher er kommt.</summary>
    public static string Bemerkung(DateTime heute, string? mitarbeiter, int? odooId)
    {
        var text = $"Aus der Kundenzentrale angelegt am {heute.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}";
        if (!string.IsNullOrWhiteSpace(mitarbeiter))
            text += $" von {mitarbeiter.Trim()}";
        text += ".";
        if (odooId is { } id)
            text += $" Odoo-Kontakt {id.ToString(CultureInfo.InvariantCulture)}.";
        return text;
    }

    /// <summary>
    /// Was das alte CRM kürzt, weil seine Felder kürzer sind (Hinweise für die Vorschau).
    /// </summary>
    public static List<string> Kuerzungen(AltCrmAnlage anlage, int firmaZeichen, int strasseZeichen, int ortZeichen)
    {
        var hinweise = new List<string>();
        if (firmaZeichen > 0 && anlage.Firma.Length > firmaZeichen)
            hinweise.Add($"Der Firmenname wird im alten CRM auf {firmaZeichen} Zeichen gekürzt: „{anlage.Firma[..firmaZeichen].TrimEnd()}“.");
        if (strasseZeichen > 0 && anlage.Strasse.Length > strasseZeichen)
            hinweise.Add($"Die Straße wird im alten CRM auf {strasseZeichen} Zeichen gekürzt.");
        if (ortZeichen > 0 && anlage.Ort.Length > ortZeichen)
            hinweise.Add($"Der Ort wird im alten CRM auf {ortZeichen} Zeichen gekürzt.");
        return hinweise;
    }

    /// <summary>
    /// Prüft die Verbindungsangabe (<c>AltCrm:Verbindung</c>). <c>null</c> = in Ordnung.
    /// - Nur Windows-Anmeldung: Ein Benutzername oder Kennwort in der Konfiguration wird abgelehnt.
    /// - Ein Testsystem schreibt nur in eine Kopie (Datenbankname enthält „Test“), das
    ///   Produktivsystem nie in eine Kopie — sonst kämen Nummern aus dem falschen Zähler.
    /// </summary>
    public static string? VerbindungsSperre(string? verbindung, bool testsystem, bool entwicklung)
    {
        if (string.IsNullOrWhiteSpace(verbindung))
            return "Die Verbindung zum alten CRM ist nicht eingetragen (AltCrm:Verbindung).";
        DbConnectionStringBuilder teile;
        try
        {
            teile = new DbConnectionStringBuilder { ConnectionString = verbindung };
        }
        catch (ArgumentException)
        {
            return "Die Verbindung zum alten CRM (AltCrm:Verbindung) ist nicht lesbar.";
        }

        if (new[] { "Password", "Pwd", "User ID", "UID", "User" }.Any(teile.ContainsKey))
            return "Die Verbindung zum alten CRM darf weder Benutzername noch Kennwort enthalten — nur Windows-Anmeldung (Trusted_Connection=True).";
        var windows = Wert(teile, "Integrated Security") ?? Wert(teile, "Trusted_Connection");
        if (windows is null || !(windows.Equals("true", StringComparison.OrdinalIgnoreCase)
                                 || windows.Equals("yes", StringComparison.OrdinalIgnoreCase)
                                 || windows.Equals("sspi", StringComparison.OrdinalIgnoreCase)))
            return "Die Verbindung zum alten CRM braucht die Windows-Anmeldung (Trusted_Connection=True).";

        var datenbank = Wert(teile, "Initial Catalog") ?? Wert(teile, "Database");
        if (string.IsNullOrWhiteSpace(datenbank))
            return "In der Verbindung zum alten CRM fehlt die Datenbank (Database=…).";
        var kopie = datenbank.Contains("Test", StringComparison.OrdinalIgnoreCase)
                    || datenbank.Contains("Nachbau", StringComparison.OrdinalIgnoreCase);
        if (testsystem && !kopie)
            return $"Ein Testsystem schreibt nie in die echte CRM-Datenbank — eingetragen ist „{datenbank}“. Bitte eine Kopie eintragen, deren Name „Test“ enthält (z. B. CRM_Test).";
        if (!testsystem && !entwicklung && kopie)
            return $"Das Produktivsystem darf seine Kundennummern nicht aus einer Kopie holen — eingetragen ist „{datenbank}“.";
        return null;
    }

    /// <summary>Datenbankname aus der Verbindungsangabe (für die Anzeige); <c>null</c>, wenn nicht lesbar.</summary>
    public static string? Datenbank(string? verbindung)
    {
        if (string.IsNullOrWhiteSpace(verbindung))
            return null;
        try
        {
            var teile = new DbConnectionStringBuilder { ConnectionString = verbindung };
            return Wert(teile, "Initial Catalog") ?? Wert(teile, "Database");
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? Wert(DbConnectionStringBuilder teile, string schluessel) =>
        teile.TryGetValue(schluessel, out var wert) ? wert?.ToString()?.Trim() : null;

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Leerzeichen();

    [GeneratedRegex(@"\be\.\s*([VKG])\.?(?=\s|$)", RegexOptions.IgnoreCase)]
    private static partial Regex EingetragenKuerzel();
}
