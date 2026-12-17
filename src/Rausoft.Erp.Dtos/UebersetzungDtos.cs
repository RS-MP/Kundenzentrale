using System.Security.Cryptography;
using System.Text;

namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Englische Übersetzung der Preisliste (ANFORDERUNGEN.md, „Übersetzung der
// Preisliste“, MP 15.12.2026): Das Wiki führt je deutschem Kundentext die
// englische Fassung. Sie hängt am Text, nicht an der Preislisten-Version —
// was sich in einer neuen Version nicht ändert, bleibt übersetzt. Übersetzt
// wird außerhalb (Export für ein LLM, Rückspielen) oder von Hand im Wiki.
// ---------------------------------------------------------------------------

/// <summary>Ein Kundentext der Preisliste mit seiner englischen Fassung (leer = noch nicht übersetzt).</summary>
public record UebersetzungEintrag(string Abschnitt, string Deutsch, string? Englisch);

public record UebersetzungAnsicht(List<UebersetzungEintrag> Texte, int Fehlend, bool DarfBearbeiten, int? PreislistenVersion);

public record UebersetzungSpeichern(string Deutsch, string? Englisch);

/// <summary>Ein Text in der Austauschdatei.</summary>
public record UebersetzungDateiText(string De, string? En);

/// <summary>Die Austauschdatei für Export und Rückspielen. <see cref="Anleitung"/> richtet sich an das übersetzende LLM.</summary>
public record UebersetzungDatei(string Format, string Anleitung, List<UebersetzungDateiText> Texte)
{
    public const string FormatName = "rausoft.preisliste.uebersetzung/1";

    public const string AnleitungText =
        "Translate every \"de\" text into British English and write the result into \"en\" of the same entry. " +
        "Return this JSON file unchanged otherwise: do not alter, reorder, add or remove entries and never change \"de\". " +
        "Context: customer-facing price list and quotation pages of ID.prove, a cloud software for sanctions list screening. " +
        "Keep product and tier names (ID.prove, STARTER, PROFESSIONAL, ENTERPRISE, World-Check, Sanctions Only, Full File), " +
        "list codes (e.g. SECO, OFSI), numbers, prices and the euro sign as they are; write thousands with a comma (5,000). " +
        "Use: Stammdaten = master data records, Mandant = tenant, Einrichtung = setup, Benutzer = user, " +
        "Sanktionslistenprüfung = sanctions screening, zzgl. MwSt. = excluding VAT. Keep the tone factual, no marketing additions.";
}

public record UebersetzungImportErgebnis(int Uebernommen, int Unveraendert, int Unbekannt, int Leer);

/// <summary>Welche Texte der Preisliste ein Kunde zu sehen bekommt — nur diese werden übersetzt.</summary>
public static class PreislisteTexte
{
    /// <summary>Kennung eines Texts: an ihr hängt die Übersetzung (der Text selbst ist für einen Index zu lang).</summary>
    public static string Schluessel(string deutsch) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normal(deutsch))));

    /// <summary>Zeilenenden und Ränder vereinheitlicht — sonst träfe ein zurückgespielter Text seinen Eintrag nicht.</summary>
    public static string Normal(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    /// <summary>
    /// Alle Kundentexte in der Reihenfolge der Seiten, jeder einmal. Internes (interne Merkmale,
    /// interne Add-ons, interne Hinweise) und Preise bleiben draußen.
    /// </summary>
    public static List<(string Abschnitt, string Text)> Sammeln(PreislisteDaten p)
    {
        var texte = new List<(string, string)>();
        var gesehen = new HashSet<string>();
        void Dazu(string abschnitt, string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;
            var normal = Normal(text);
            if (gesehen.Add(normal))
                texte.Add((abschnitt, normal));
        }

        Dazu("Allgemein", p.Konditionen);
        foreach (var stufe in p.Stufen)
        {
            Dazu($"Stufe {stufe.Name}", stufe.VolumenHinweis);
            Dazu($"Stufe {stufe.Name}", stufe.SetupHinweis);
            foreach (var merkmal in stufe.Merkmale.Where(m => !Intern(m.Sichtbarkeit)))
                Dazu($"Stufe {stufe.Name}", merkmal.Text);
        }
        foreach (var volumen in p.Volumenstufen)
            // Reine Zahlen („5.000“) setzt das Angebot selbst in die englische Schreibweise
            if (volumen.Label is { } label && label.Any(char.IsLetter))
                Dazu("Volumen", label);
        foreach (var addon in p.Addons.Where(a => !Intern(a.Sichtbarkeit)))
        {
            Dazu("Add-ons", addon.Name);
            Dazu("Add-ons", addon.Beschreibung);
            Dazu("Add-ons", addon.VerfuegbarkeitHinweis);
            Dazu("Add-ons", addon.EinrichtungHinweis);
        }
        foreach (var paket in p.SanktionslistenPakete?.Pakete ?? [])
        {
            Dazu("Sanktionslisten-Pakete", paket.Name);
            Dazu("Sanktionslisten-Pakete", paket.Hinweis);
        }
        Dazu("Benutzer", p.BenutzerStaffel?.Hinweis);
        foreach (var pauschale in p.BenutzerStaffel?.Pauschalen ?? [])
            Dazu("Benutzer", pauschale.Name);
        foreach (var eintrag in p.Sicherheit ?? [])
        {
            Dazu("Sicherheit", eintrag.Thema);
            Dazu("Sicherheit", eintrag.TextExtern);
        }
        Dazu("Sicherheit", p.Onprem is { } onprem && !Intern(onprem.Sichtbarkeit) ? onprem.Text : null);
        foreach (var grund in p.WarumIdprove ?? [])
        {
            Dazu("Warum ID.prove", grund.Titel);
            Dazu("Warum ID.prove", grund.Text);
        }
        // Preise, die als Wort dastehen („auf Anfrage“) — Zahlen brauchen keine Übersetzung
        foreach (var preis in p.Stufen.Select(s => s.SetupEinmalig)
                     .Concat(p.Volumenstufen.SelectMany(v => v.Preise.Values))
                     .Concat(p.Addons.Where(a => !Intern(a.Sichtbarkeit)).SelectMany(a => new[] { a.PreisMonat, a.EinrichtungEinmalig }))
                     .Concat((p.SanktionslistenPakete?.Pakete ?? []).Select(x => x.PreisMonat))
                     .Concat((p.BenutzerStaffel?.Stufen ?? []).Select(x => x.PreisProBenutzerMonat))
                     .Concat((p.BenutzerStaffel?.Pauschalen ?? []).Select(x => x.PreisMonat))
                     .Concat((p.Worldcheck?.Pakete ?? []).SelectMany(x => x.Staffel.Select(st => st.PreisMonat))))
            Dazu("Preisangaben", preis?.Text);
        return texte;
    }

    private static bool Intern(string? sichtbarkeit) => string.Equals(sichtbarkeit, "intern", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Schlägt die englische Fassung eines Preislisten-Texts nach; ohne Übersetzung bleibt der deutsche Text stehen.</summary>
public class Uebersetzer(IReadOnlyDictionary<string, string>? englischNachSchluessel)
{
    /// <summary>Deutsch: gibt jeden Text unverändert zurück.</summary>
    public static readonly Uebersetzer Deutsch = new(null);

    public bool Englisch => englischNachSchluessel is not null;

    public string Text(string deutsch) =>
        englischNachSchluessel is not null && englischNachSchluessel.TryGetValue(PreislisteTexte.Schluessel(deutsch), out var englisch)
            ? englisch : deutsch;

    /// <summary>Fester Text des Programms in der Sprache des Angebots.</summary>
    public string T(string deutsch, string englisch) => Englisch ? englisch : deutsch;

    /// <summary>Ganze Zahl mit Tausendertrennung: 5.000 bzw. 5,000.</summary>
    public string Zahl(long zahl) => zahl.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo(Englisch ? "en-GB" : "de-DE"));

    /// <summary>Preis aus der Preisliste: „1.290 €“ bzw. „1,290 €“, Text („auf Anfrage“) übersetzt.</summary>
    public string Preis(PreisWert preis, int nachkommastellen = -1)
    {
        if (preis.Zahl is not { } zahl)
            return preis.Text is { } text ? Text(text) : "—";
        var kultur = System.Globalization.CultureInfo.GetCultureInfo(Englisch ? "en-GB" : "de-DE");
        var stellen = nachkommastellen >= 0 ? nachkommastellen : zahl == Math.Floor(zahl) ? 0 : 2;
        return zahl.ToString("N" + stellen, kultur) + " €";
    }
}
