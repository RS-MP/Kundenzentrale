using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Contracts;

/// <summary>
/// Unterschriebenen Vertrag direkt aus einer E-Mail ablegen (MP 27.11.2026: „Wir bekommen die
/// Verträge per E-Mail zurück, meist als Anhang“). Ein Schritt statt zwei: Die Datei aus dem
/// Anhang wird als neue Version am Bestandteil abgelegt und „Unterzeichnet am“ gesetzt — genau
/// die beiden Dinge, die <see cref="VertragsUnterschrift"/> verlangt. Der Mensch wählt Anhang,
/// Vertrag und Tag; ob auf dem PDF wirklich eine Unterschrift steht, prüft die Kundenzentrale
/// nicht. Sie weist nur zurück, was erkennbar nicht die unterschriebene Fassung sein kann.
/// Reine Regeln, ohne Datenbank prüfbar.
/// </summary>
public static class UnterschriebeneFassung
{
    public const int MaxBytes = 15 * 1024 * 1024;

    private static readonly byte[] PdfKennung = "%PDF-"u8.ToArray();

    /// <summary>Darf an diesem Bestandteil aus dem Add-in abgelegt werden? Sonst der Grund.</summary>
    public static string? BestandteilFehler(Vertragsbestandteil b) =>
        b.Vertraulich
            ? "Vertrauliche Bestandteile liegen in der vertraulichen Ablage — bitte in der Vertragsakte ablegen."
            : !VertragsUnterschrift.Vertragstext(b.Typ)
                ? "An Bestellung, Installationsprotokoll und Kündigung hängt keine Unterschrift des Vertrags — bitte den Vertrag selbst wählen."
                : null;

    /// <summary>Nur PDF, und zwar dem Inhalt nach — der Name allein ist kein Beleg.</summary>
    public static string? DateiFehler(string? dateiname, byte[] inhalt)
    {
        if (inhalt.Length == 0)
            return "Der Anhang ist leer.";
        if (inhalt.Length > MaxBytes)
            return $"Der Anhang ist größer als {MaxBytes / 1024 / 1024} MB — bitte in der Vertragsakte ablegen.";
        if (!string.Equals(Path.GetExtension(dateiname ?? ""), ".pdf", StringComparison.OrdinalIgnoreCase)
            || !inhalt.AsSpan().StartsWith(PdfKennung))
            return "Abgelegt wird nur ein PDF. Fotos oder Word-Dateien bitte erst als PDF speichern.";
        return null;
    }

    /// <summary>Der Tag der Unterschrift liegt nicht in der Zukunft und nicht vor dem Vertrag selbst.</summary>
    public static string? DatumFehler(DateOnly unterzeichnetAm, DateOnly heute, DateOnly? erzeugtAm)
    {
        if (unterzeichnetAm > heute)
            return "Der Tag der Unterschrift liegt in der Zukunft.";
        if (erzeugtAm is { } erzeugt && unterzeichnetAm < erzeugt)
            return $"Der Vertrag wurde erst am {erzeugt:dd.MM.yyyy} erzeugt — die Unterschrift kann nicht davor liegen.";
        return null;
    }

    /// <summary>
    /// Ist die Datei schon bekannt? Dieselbe Prüfsumme wie der erzeugte Entwurf heißt: Der Kunde
    /// hat unsere Fassung unverändert zurückgeschickt, also nicht unterschrieben.
    /// </summary>
    public static string? DoppeltFehler(string sha256, IEnumerable<Vertragsdokument> vorhandene)
    {
        var gleich = vorhandene.FirstOrDefault(d => string.Equals(d.Sha256, sha256, StringComparison.OrdinalIgnoreCase));
        if (gleich is null)
            return null;
        return gleich.VorlagenVersionId is not null
            ? "Dieser Anhang ist unverändert die Fassung, die wir verschickt haben — also nicht die unterschriebene."
            : $"Diese Datei ist schon als Version {gleich.Version} abgelegt.";
    }

    /// <summary>Name der abgelegten Datei: wie der Entwurf, mit dem Zusatz „-unterschrieben“; <paramref name="lauf"/> ab 2 zählt hoch.</summary>
    public static string Dateiname(string? entwurfsName, string kundennummer, int lauf = 1)
    {
        var basis = Dateinamen.Sicher(Path.GetFileNameWithoutExtension(entwurfsName ?? ""), maxLaenge: 120,
            ersatz: Dateinamen.Sicher(kundennummer, maxLaenge: 60, ersatz: "vertrag"));
        return lauf <= 1 ? $"{basis}-unterschrieben.pdf" : $"{basis}-unterschrieben-{lauf}.pdf";
    }

    // --- Verträge von vor der Kundenzentrale (MP 27.11.2026) -------------------------------
    // „Wir haben auch Kunden, die vor dem System einen Vertrag bekommen haben — die möchte ich
    // auch ablegen. Das System wird im laufenden Betrieb eingeführt.“ Für sie gibt es keinen
    // Entwurf, an den die unterschriebene Fassung gehört: Sie wird als neues Dokument abgelegt,
    // in einer vorhandenen Vertragsakte des Kunden oder in einer neuen.

    public const int TitelMaxLaenge = 200;

    /// <summary>Wohin die Datei soll — genau eines der drei.</summary>
    public enum Ziel
    {
        /// <summary>Neue Version an einem vorhandenen Bestandteil (der Entwurf kam aus der Kundenzentrale).</summary>
        Bestandteil,
        /// <summary>Neues Dokument in einer vorhandenen Vertragsakte des Kunden.</summary>
        NeuesDokument,
        /// <summary>Neue Vertragsakte mit diesem Dokument.</summary>
        NeueAkte,
    }

    /// <summary>Liest das Ziel aus der Anfrage; nichts oder mehreres zugleich ist ein Fehler.</summary>
    public static (Ziel? Ziel, string? Fehler) ZielAus(int? bestandteilId, int? vertragId, bool neueAkte)
    {
        var angaben = (bestandteilId is not null ? 1 : 0) + (vertragId is not null ? 1 : 0) + (neueAkte ? 1 : 0);
        if (angaben != 1)
            return (null, "Bitte genau einen Vertrag wählen — oder eine neue Vertragsakte.");
        return (bestandteilId is not null ? Ziel.Bestandteil : vertragId is not null ? Ziel.NeuesDokument : Ziel.NeueAkte, null);
    }

    /// <summary>Titel eines neuen Dokuments: einzeilig, ohne Steuerzeichen.</summary>
    public static string TitelSauber(string? titel) =>
        string.Join(' ', new string((titel ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Dokumentart und Titel eines neuen Dokuments; <paramref name="typ"/> fehlt, wenn die Art unbekannt ist.</summary>
    public static string? NeuesDokumentFehler(BestandteilTyp? typ, string? titel)
    {
        if (typ is not { } art)
            return "Bitte die Dokumentart wählen.";
        if (!VertragsUnterschrift.Vertragstext(art))
            return "Bestellung, Installationsprotokoll und Kündigung sind kein unterschriebener Vertrag — bitte in der Vertragsakte ablegen.";
        var sauber = TitelSauber(titel);
        if (sauber.Length == 0)
            return "Bitte einen Titel für das Dokument angeben.";
        return sauber.Length > TitelMaxLaenge ? $"Der Titel ist länger als {TitelMaxLaenge} Zeichen." : null;
    }

    /// <summary>
    /// Liegt genau diese Datei beim Kunden schon in einer Vertragsakte? Gilt für neue Dokumente:
    /// Dort gibt es keinen einzelnen Bestandteil zum Vergleichen, also zählt der ganze Kunde —
    /// sonst entstünde dasselbe PDF doppelt (z. B. neben dem Bestandsimport), oder unsere
    /// unveränderte Fassung gälte über den Umweg „neues Dokument“ als unterschrieben.
    /// </summary>
    public static string? BeimKundenBekanntFehler(IEnumerable<(string Vertragsnummer, bool AusVorlage)> gleiche)
    {
        var liste = gleiche.ToList();
        if (liste.Count == 0)
            return null;
        var entwurf = liste.FirstOrDefault(g => g.AusVorlage);
        return entwurf.Vertragsnummer is not null
            ? $"Dieser Anhang ist unverändert die Fassung, die wir verschickt haben (Vertrag {entwurf.Vertragsnummer}) — also nicht die unterschriebene."
            : $"Diese Datei ist bei diesem Kunden schon abgelegt (Vertrag {liste[0].Vertragsnummer}).";
    }

    /// <summary>Name der Datei eines neuen Dokuments: Kundennummer vorn (wie in der Ablage üblich), dann der Titel.</summary>
    public static string DateinameNeu(string kundennummer, string titel, int lauf = 1)
    {
        var nummer = Dateinamen.Sicher(kundennummer, maxLaenge: 60, ersatz: "vertrag");
        var basis = Dateinamen.Sicher($"{nummer}-{TitelSauber(titel)}", maxLaenge: 120, ersatz: nummer);
        return lauf <= 1 ? $"{basis}-unterschrieben.pdf" : $"{basis}-unterschrieben-{lauf}.pdf";
    }

    /// <summary>Angaben aus der Mail für den Verlauf: einzeilig, ohne Steuerzeichen, begrenzt.</summary>
    public static string Kurz(string? text, int max)
    {
        var sauber = new string((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return sauber.Length > max ? sauber[..max] + "…" : sauber;
    }
}
