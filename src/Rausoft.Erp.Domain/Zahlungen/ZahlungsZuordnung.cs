namespace Rausoft.Erp.Domain.Zahlungen;

/// <summary>Offene Ausgangsrechnung aus Odoo — Grundlage der Zuordnung und der Liste offener Posten.</summary>
public sealed record OffeneRechnung(
    string Nummer, string? Kunde, int? FirmaId, DateOnly? Datum, DateOnly? Faellig,
    decimal Betrag, decimal Offen, string Waehrung, string? Zahlungsreferenz);

/// <summary>Ausgangsrechnung, die in Odoo schon bezahlt ist — z. B. weil die Zahlung dort von Hand gebucht wurde.</summary>
/// <param name="Id">Nummer des Belegs in der gelesenen Odoo-Datenbank — nur für die Nachfrage nach den Zahlungen, wird nicht gespeichert.</param>
public sealed record BezahlteRechnung(
    int Id, string Nummer, string? Kunde, int? FirmaId, decimal Betrag, string Waehrung, string? Zahlungsreferenz);

/// <summary>Eine Zahlung (oder Verrechnung), die in Odoo an einer Rechnung steht.</summary>
public sealed record OdooZahlung(decimal Betrag, DateOnly Tag);

/// <param name="Erledigt">Der Eingang ist genau die Zahlung, die in Odoo schon an der Rechnung steht.</param>
/// <param name="Grund">Text für den Hinweis am Eingang.</param>
public sealed record BezahltErgebnis(bool Erledigt, string Grund, OdooZahlung? Zahlung);

public enum ZuordnungsArt
{
    /// <summary>Nichts passt.</summary>
    Keine = 0,
    /// <summary>Genau eine Rechnungsnummer im Verwendungszweck, offener Betrag exakt — wird ohne Rückfrage gebucht.</summary>
    Eindeutig = 1,
    /// <summary>Rechnungsnummer gefunden, der Betrag weicht ab (Teilzahlung, Skonto, Überzahlung).</summary>
    BetragWeichtAb = 2,
    /// <summary>Mehrere Rechnungsnummern im Verwendungszweck (Sammelüberweisung).</summary>
    Mehrere = 3,
    /// <summary>Keine Rechnungsnummer, aber genau eine offene Rechnung mit diesem Betrag.</summary>
    NurBetrag = 4,
}

public sealed record Zuordnung(ZuordnungsArt Art, IReadOnlyList<OffeneRechnung> Rechnungen, string Grund);

/// <summary>
/// Ordnet einen Zahlungseingang den offenen Rechnungen zu (Entscheidung MP 26.11.2026):
/// automatisch gebucht wird nur der eindeutige Fall — Rechnungsnummer im Verwendungszweck,
/// Betrag stimmt exakt mit dem offenen Betrag überein, Währung Euro. Alles andere ist ein
/// Vorschlag für die Klärungsliste; die Entscheidung trifft ein Mensch.
/// </summary>
public static class ZahlungsZuordnung
{
    /// <summary>Kürzere Nummern (z. B. „12") stünden zufällig in jedem Verwendungszweck.</summary>
    private const int MinNummerLaenge = 5;

    public static Zuordnung Pruefen(string verwendungszweck, string? zahler, decimal betrag, string waehrung,
        IReadOnlyCollection<OffeneRechnung> offen)
    {
        if (!string.Equals(waehrung, "EUR", StringComparison.OrdinalIgnoreCase))
            return new(ZuordnungsArt.Keine, [], $"Eingang in {waehrung} — Fremdwährung wird nicht automatisch zugeordnet.");

        var zweck = Zerlegen(verwendungszweck);
        var funde = offen
            .Select(r => (Rechnung: r, Fund: Besser(Fund(zweck, r.Nummer), Fund(zweck, r.Zahlungsreferenz))))
            .Where(f => f.Fund != NummernFund.Keiner)
            .OrderBy(f => f.Rechnung.Nummer, StringComparer.Ordinal).ToList();
        // Steht eine Nummer vollständig da, zählt nur sie: „RE/2026/00123“ meint nicht auch „XY/2026/00123“
        var ohneVorsatz = funde.Count > 0 && funde.All(f => f.Fund == NummernFund.OhneVorsatz);
        var genannt = funde.Where(f => ohneVorsatz || f.Fund == NummernFund.Voll).Select(f => f.Rechnung).ToList();

        if (genannt.Count == 1)
        {
            var r = genannt[0];
            var wie = ohneVorsatz ? " (dort ohne den Vorsatz der Nummer)" : "";
            if (!string.Equals(r.Waehrung, "EUR", StringComparison.OrdinalIgnoreCase))
                return new(ZuordnungsArt.BetragWeichtAb, genannt, $"Rechnung {r.Nummer} lautet auf {r.Waehrung}.");
            return r.Offen == betrag
                ? new(ZuordnungsArt.Eindeutig, genannt, $"Rechnung {r.Nummer} im Verwendungszweck{wie}, Betrag stimmt.")
                : new(ZuordnungsArt.BetragWeichtAb, genannt,
                    $"Rechnung {r.Nummer} im Verwendungszweck{wie}, offen sind aber {r.Offen:N2} € — Teilzahlung, Skonto oder Überzahlung?");
        }
        if (genannt.Count > 1)
            return new(ZuordnungsArt.Mehrere, genannt,
                $"Mehrere Rechnungen im Verwendungszweck ({string.Join(", ", genannt.Select(r => r.Nummer))}), zusammen offen " +
                $"{genannt.Sum(r => r.Offen):N2} € — Sammelüberweisung bitte von Hand in Odoo buchen.");

        var gleicherBetrag = offen.Where(r => r.Offen == betrag && string.Equals(r.Waehrung, "EUR", StringComparison.OrdinalIgnoreCase)).ToList();
        if (gleicherBetrag.Count == 1)
        {
            var r = gleicherBetrag[0];
            return new(ZuordnungsArt.NurBetrag, gleicherBetrag, NameAehnlich(zahler, r.Kunde)
                ? $"Keine Rechnungsnummer im Verwendungszweck; Betrag und Zahler passen zu Rechnung {r.Nummer}."
                : $"Keine Rechnungsnummer im Verwendungszweck; nur der Betrag passt zu Rechnung {r.Nummer} ({r.Kunde}).");
        }
        return new(ZuordnungsArt.Keine, [], gleicherBetrag.Count > 1
            ? $"Keine Rechnungsnummer im Verwendungszweck; {gleicherBetrag.Count} offene Rechnungen haben diesen Betrag."
            : "Keine offene Rechnung passt zu Verwendungszweck oder Betrag.");
    }

    // --- Rechnung in Odoo schon bezahlt ------------------------------------------------------
    //
    // MP 27.11.2026: „In der Liste gibt es auch Rechnungen, die in Odoo bereits bezahlt markiert
    // sind. Können wir das nicht auch gleich auslesen?“ — bisher bucht er jede Zahlung von Hand
    // in Odoo; kommt danach der Kontoauszug, ist die Rechnung nicht mehr offen und der Eingang
    // läge für immer in der Klärung. Übernommen wird er als erledigt aber nur, wenn die Zahlung
    // in Odoo wirklich dieser Eingang ist: gleicher Betrag, Tag nahe am Buchungstag, und jede
    // Zahlung in Odoo deckt nur einen Eingang. Sonst wäre eine doppelt bezahlte Rechnung unsichtbar.

    /// <summary>Die Zahlung in Odoo darf höchstens so viele Tage vor dem Buchungstag der Bank liegen (Wertstellung) …</summary>
    public const int ZahlungVorTage = 2;

    /// <summary>… und höchstens so viele danach (von Hand wird oft erst Tage später gebucht).</summary>
    public const int ZahlungNachTage = 30;

    /// <summary>Bezahlte Rechnungen, deren Nummer im Verwendungszweck steht — die volle Nummer schlägt die ohne Vorsatz.</summary>
    public static List<BezahlteRechnung> BezahlteGenannt(string verwendungszweck, IReadOnlyCollection<BezahlteRechnung> bezahlte)
    {
        var zweck = Zerlegen(verwendungszweck);
        var funde = bezahlte
            .Select(r => (Rechnung: r, Fund: Besser(Fund(zweck, r.Nummer), Fund(zweck, r.Zahlungsreferenz))))
            .Where(f => f.Fund != NummernFund.Keiner).ToList();
        var nurOhneVorsatz = funde.All(f => f.Fund == NummernFund.OhneVorsatz);
        return funde.Where(f => nurOhneVorsatz || f.Fund == NummernFund.Voll).Select(f => f.Rechnung)
            .OrderBy(r => r.Nummer, StringComparer.Ordinal).ToList();
    }

    /// <param name="zahlungen">Was in Odoo an der Rechnung steht; leer, wenn es sich nicht lesen ließ.</param>
    /// <param name="schonUebernommen">Eingänge mit diesem Betrag, die dieser Rechnung schon als gebucht zugeordnet sind.</param>
    public static BezahltErgebnis BezahltPruefen(
        decimal betrag, DateOnly buchungstag, string waehrung, BezahlteRechnung rechnung,
        IReadOnlyCollection<OdooZahlung> zahlungen, int schonUebernommen)
    {
        var de = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        string Geld(decimal b) => b.ToString("N2", de) + " €";
        var bezahlt = $"Rechnung {rechnung.Nummer} ist in Odoo schon bezahlt";

        if (!string.Equals(waehrung, "EUR", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(rechnung.Waehrung, "EUR", StringComparison.OrdinalIgnoreCase))
            return new(false, $"{bezahlt}; Eingang oder Rechnung lauten nicht auf Euro — bitte in Odoo prüfen.", null);
        if (zahlungen.Count == 0)
            return new(false, $"{bezahlt}; die Zahlung dazu ließ sich nicht lesen — bitte in Odoo prüfen, ob sie dieser Eingang ist.", null);

        var gleicherBetrag = zahlungen.Where(z => z.Betrag == betrag).OrderBy(z => z.Tag).ToList();
        if (gleicherBetrag.Count == 0)
            return new(false, $"{bezahlt}, aber nicht mit {Geld(betrag)} (dort: {string.Join(", ", zahlungen.OrderBy(z => z.Tag).Take(4).Select(z => $"{Geld(z.Betrag)} am {z.Tag:dd.MM.yyyy}"))}) — bitte prüfen.", null);

        var nah = gleicherBetrag
            .Where(z => z.Tag >= buchungstag.AddDays(-ZahlungVorTage) && z.Tag <= buchungstag.AddDays(ZahlungNachTage)).ToList();
        if (nah.Count > schonUebernommen)
            return new(true, $"In Odoo schon bezahlt: Zahlung über {Geld(betrag)} vom {nah[schonUebernommen].Tag:dd.MM.yyyy} an Rechnung {rechnung.Nummer}. " +
                             "Die Kundenzentrale hat nichts gebucht.", nah[schonUebernommen]);
        return nah.Count > 0
            ? new(false, $"{bezahlt} — die Zahlung über {Geld(betrag)} vom {nah[0].Tag:dd.MM.yyyy} gehört aber schon zu einem anderen Eingang. Doppelt bezahlt?", null)
            : new(false, $"{bezahlt} — mit {Geld(betrag)} am {gleicherBetrag[0].Tag:dd.MM.yyyy}. Das liegt nicht bei diesem Eingang vom {buchungstag:dd.MM.yyyy}. Doppelt bezahlt?", null);
    }

    /// <summary>Nur Buchstaben und Ziffern, groß — Banken brechen den Verwendungszweck um und streuen Leerzeichen ein.</summary>
    public static string Kern(string? text) =>
        new((text ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    // --- Rechnungsnummer im Verwendungszweck finden -----------------------------------------
    //
    // MP 27.11.2026, nach dem ersten echten Kontoauszug: „Unsere Rechnungsnummern fangen meist
    // mit RE an, dann die Jahreszahl, z. B. 2026, und dann eine fünfstellige Nummer, z. B. 00874.“
    // Was Kunden und Banken daraus machen (Formen aus seinen Beispielen, hier mit erfundenen Nummern):
    //   SVWZ+RE/2026/00123 1338,75             Betrag gleich dahinter
    //   SVWZ+Nr. RE/2026/00123/4.11.2026/      Datum gleich dahinter
    //   SVWZ+0001007556RE/2026/001239.11.2026  vorn und hinten ohne Abstand angeklebt
    //   SVWZ+2026/00123                        ohne „RE“
    //   Kd 80737 / Bel RE2026/00123            ohne Schrägstrich
    // Gesucht wird deshalb auf den Buchstaben und Ziffern allein; was dazwischen stand, entscheidet
    // nur an den Rändern mit, ob die Fundstelle die ganze Nummer ist.

    /// <summary>Ab so vielen Ziffern am Ende gilt eine Nummer als vollständig — was dann noch an Ziffern folgt, ist Betrag oder Datum.</summary>
    private const int VolleStellen = 5;

    /// <summary>Ohne Vorsatz („2026/00123“ statt „RE/2026/00123“) müssen mindestens Jahr und vier Ziffern übrig bleiben.</summary>
    private const int MinOhneVorsatz = 8;

    public enum NummernFund
    {
        Keiner = 0,
        /// <summary>Jahr und Nummer stehen da, der Buchstaben-Vorsatz fehlt.</summary>
        OhneVorsatz = 1,
        Voll = 2,
    }

    /// <summary>Was zwischen zwei Zeichen des Kerns im Verwendungszweck stand.</summary>
    private enum Luecke : byte
    {
        Keine = 0,
        /// <summary>Nur Leerraum — kann auch ein Umbruch der Bank mitten in der Nummer sein.</summary>
        Leer = 1,
        /// <summary>Ein Trennzeichen (Schrägstrich, Punkt, Komma, Plus …).</summary>
        Trenner = 2,
    }

    private sealed record Zerlegt(string Kern, Luecke[] Davor);

    private static Zerlegt Zerlegen(string? text)
    {
        var kern = new System.Text.StringBuilder();
        var davor = new List<Luecke>();
        var luecke = Luecke.Keine;
        foreach (var c in text ?? "")
        {
            if (char.IsLetterOrDigit(c))
            {
                kern.Append(char.ToUpperInvariant(c));
                davor.Add(luecke);
                luecke = Luecke.Keine;
            }
            else if (!char.IsWhiteSpace(c))
                luecke = Luecke.Trenner;
            else if (luecke == Luecke.Keine)
                luecke = Luecke.Leer;
        }
        return new(kern.ToString(), [.. davor]);
    }

    private static NummernFund Besser(NummernFund a, NummernFund b) => a > b ? a : b;

    /// <summary>Steht die Nummer als Ganzes im Verwendungszweck?</summary>
    public static bool Enthaelt(string? verwendungszweck, string? nummer) => Fund(verwendungszweck, nummer) != NummernFund.Keiner;

    public static NummernFund Fund(string? verwendungszweck, string? nummer) => Fund(Zerlegen(verwendungszweck), nummer);

    private static NummernFund Fund(Zerlegt zweck, string? nummer)
    {
        var gruppen = (nummer ?? "").ToUpperInvariant()
            .Split(nummer?.Where(c => !char.IsLetterOrDigit(c)).Distinct().ToArray() ?? [], StringSplitOptions.RemoveEmptyEntries);
        var n = string.Concat(gruppen);
        if (n.Length < MinNummerLaenge || !n.Any(char.IsDigit))
            return NummernFund.Keiner;
        // Die Ziffern der letzten Gruppe, wie die Nummer geschrieben ist: bei „RE/2026/0012“ vier, nicht „20260012“
        var endZiffern = gruppen[^1].Reverse().TakeWhile(char.IsDigit).Count();
        if (Suchen(zweck, n, endZiffern, grenzen: null))
            return NummernFund.Voll;

        // Ohne den Buchstaben-Vorsatz: nur, wenn danach ausschließlich Ziffern kommen und genug davon
        var vorsatz = n.TakeWhile(char.IsLetter).Count();
        var rest = n[vorsatz..];
        if (vorsatz == 0 || rest.Length < MinOhneVorsatz || !rest.All(char.IsDigit))
            return NummernFund.Keiner;
        // Stellen im Rest, an denen in der Nummer selbst ein Trennzeichen steht (zwischen Jahr und laufender Nummer)
        var grenzen = new List<int>();
        var stelle = -vorsatz;
        foreach (var g in gruppen.SkipLast(1))
        {
            stelle += g.Length;
            if (stelle > 0)
                grenzen.Add(stelle);
        }
        return Suchen(zweck, rest, endZiffern, grenzen) ? NummernFund.OhneVorsatz : NummernFund.Keiner;
    }

    /// <param name="endZiffern">Länge der Ziffernfolge am Ende der Nummer.</param>
    /// <param name="grenzen">Gesetzt = Suche ohne Vorsatz; die Stellen der Trennzeichen in der Nummer.</param>
    private static bool Suchen(Zerlegt zweck, string n, int endZiffern, List<int>? grenzen)
    {
        var (kern, davor) = (zweck.Kern, zweck.Davor);
        for (var i = kern.IndexOf(n, StringComparison.Ordinal); i >= 0; i = kern.IndexOf(n, i + 1, StringComparison.Ordinal))
        {
            // Davor: Klebt eine Ziffer an der ersten Ziffer, ist es eine andere, längere Nummer („12026/0012“).
            // Ohne Vorsatz strenger — „25.11.2026 14280,00“ ist ein Datum mit Betrag und keine Rechnung 2026/14280.
            if (char.IsDigit(n[0]) && i > 0 && char.IsDigit(kern[i - 1])
                && (davor[i] == Luecke.Keine || (grenzen is not null && davor[i] != Luecke.Leer)))
                continue;
            // Dahinter: Hat die Nummer ihre volle Länge, gehört eine folgende Ziffer zu Betrag oder Datum.
            // Eine kürzere („RE/2026/0012“) darf nicht der Anfang einer längeren sein („RE/2026/00123“).
            var ende = i + n.Length;
            if (ende < kern.Length && char.IsDigit(kern[ende]) && endZiffern < VolleStellen && davor[ende] != Luecke.Trenner)
                continue;
            // Ohne Vorsatz muss zwischen Jahr und Nummer stehen, was in der Nummer steht — ein bloßes
            // Leerzeichen dort heißt eher „Jahr, dann Betrag“.
            if (grenzen is not null && grenzen.Any(g => davor[i + g] == Luecke.Leer))
                continue;
            return true;
        }
        return false;
    }

    /// <summary>Ein gemeinsames Namenswort mit mindestens vier Zeichen („Muster GmbH" ↔ „MUSTER GMBH &amp; CO KG").</summary>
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
