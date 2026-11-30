namespace Rausoft.Erp.Dtos;

// ---------------------------------------------------------------------------
// Zahlungseingänge aus Kontoauszügen (ANFORDERUNGEN.md, „Kontoauszüge").
// Status als Text: "klaerung" · "zugeordnet" · "gebucht" · "ignoriert" · "unklar"
// ---------------------------------------------------------------------------

public record ZahlungenUebersicht(
    List<UmsatzEintrag> Klaerung,
    List<UmsatzEintrag> Zugeordnet,
    List<UmsatzEintrag> Gebucht,
    List<UmsatzEintrag> Ignoriert,
    ZahlungenStand Stand);

/// <param name="SchreibZiel">"Aus", "Test" oder "Produktiv" — wohin Zahlungen in Odoo gebucht werden.</param>
/// <param name="SchreibSperre">Warum gerade nicht gebucht wird; leer = es wird gebucht.</param>
/// <param name="ImmerAusgeblendet">Zahler, deren Eingänge beim Einlesen gleich ausgeblendet werden (z. B. Krankenkasse).</param>
public record ZahlungenStand(
    bool OrdnerEingerichtet, int WartendeDateien, string? LetzterLauf, string SchreibZiel, string? SchreibSperre,
    bool AutomatischBuchen, List<ZahlerRegelEintrag>? ImmerAusgeblendet = null);

public record ZahlerRegelEintrag(int Id, string Name, DateTime ErstelltAm);

/// <param name="Rechnung">Zugeordnete Rechnung; in der Klärung der Vorschlag.</param>
/// <param name="GebuchtZiel">"Test" oder "Produktiv", wenn gebucht.</param>
public record UmsatzEintrag(
    int Id, DateOnly Buchungstag, string? Zahler, string Verwendungszweck, decimal Betrag, string Waehrung,
    string Status, string? Hinweis, string? Rechnung, string? RechnungKunde, int? KundeId, bool Automatisch,
    DateTime? GebuchtAm, string? GebuchtZiel, string Datei, bool NichtSelbstGebucht = false);

public record OffenePostenListe(List<OffenerPosten> Posten, decimal SummeOffen, decimal SummeUeberfaellig, string? Hinweis);

/// <param name="TageUeberfaellig">Tage seit der Fälligkeit; leer = noch nicht fällig.</param>
public record OffenerPosten(
    string Nummer, string? Kunde, int? KundeId, DateOnly? Datum, DateOnly? Faellig, int? TageUeberfaellig,
    decimal Betrag, decimal Offen, string Waehrung);

public record UmsatzZuordnen(string Rechnung);

public record UmsatzIgnorieren(string? Grund);

/// <param name="SchonBezahlt">Eingänge, deren Rechnung in Odoo schon bezahlt war — als erledigt übernommen, ohne in Odoo zu schreiben.</param>
/// <param name="Ausgeblendet">Neue Eingänge von Zahlern mit der Regel „Immer ausblenden“ — in <paramref name="NeueEingaenge"/> enthalten.</param>
public record ZahlungsLauf(
    int Dateien, int NeueEingaenge, int Doppelt, int Abgaenge, int Vorgemerkt, int Gebucht, int Klaerung, List<string> Meldungen,
    int SchonBezahlt = 0, int Ausgeblendet = 0);

public record ZahlungenZugang(bool Darf);

/// <summary>
/// Suche in der Liste der offenen Rechnungen beim Zuordnen eines Zahlungseingangs (MP 27.11.2026:
/// „nach Rechnungsnummer oder Namen sortieren oder suchen“). Reine Regel, ohne Oberfläche prüfbar.
/// </summary>
public static class ZahlungsSuche
{
    private static string Kern(string? text) =>
        new((text ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Beträge vergleichen sich ohne Tausenderpunkt, Leerzeichen und Währungszeichen: „1136,45“ findet „1.136,45 €“.</summary>
    private static string BetragKern(string? text) =>
        new((text ?? "").Where(c => char.IsDigit(c) || c == ',').ToArray());

    /// <summary>
    /// Jedes Wort der Eingabe muss vorkommen — in der Rechnungsnummer (auch nur ein Stück: „898“
    /// findet „RE/2026/00898“, Schrägstriche und Leerzeichen sind egal), im Namen des Kunden oder im Betrag.
    /// </summary>
    public static bool Passt(string? suche, string nummer, string? kunde, string? betragText)
    {
        var worte = (suche ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return worte.All(wort =>
        {
            var kern = Kern(wort);
            if ((kunde ?? "").Contains(wort, StringComparison.CurrentCultureIgnoreCase))
                return true;
            if (kern.Length > 0 && (Kern(nummer).Contains(kern, StringComparison.Ordinal) || Kern(kunde).Contains(kern, StringComparison.Ordinal)))
                return true;
            var betrag = BetragKern(wort);
            return betrag.Any(char.IsDigit) && BetragKern(betragText).Contains(betrag, StringComparison.Ordinal);
        });
    }

    /// <summary>Ein gemeinsames Namenswort mit mindestens vier Zeichen — für den Vorschlag „Name wie der Zahler zuerst“.</summary>
    public static bool NameAehnlich(string? zahler, string? kunde)
    {
        static HashSet<string> Worte(string? text) => (text ?? "")
            .Split([' ', ',', '.', '-', '/', '&', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.ToUpperInvariant())
            .Where(w => w.Length >= 4 && w is not ("GMBH" or "MBH" or "GESELLSCHAFT" or "UND"))
            .ToHashSet();
        var a = Worte(zahler);
        return a.Count > 0 && a.Overlaps(Worte(kunde));
    }
}
