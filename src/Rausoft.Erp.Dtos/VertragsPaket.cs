namespace Rausoft.Erp.Dtos;

/// <summary>
/// „Das bekommt der Kunde“ (MP 03.12.2026): Lizenzvertrag, AVV und World-Check-Datenvertrag mit
/// einem Klick — den Datenvertrag nur, wenn World-Check im Angebot steht. Je Vorlage legt Compliance
/// eine Regel fest; hier steht, welche Vorlagen daraus für ein Angebot schon angehakt sind. Die
/// Auswahl im Fenster bleibt änderbar. Reine Regel, ohne Oberfläche prüfbar.
/// </summary>
public static class VertragsPaket
{
    public const string Einzeln = "Einzeln", Immer = "Immer", BeiProdukt = "BeiProdukt", AnlageZu = "AnlageZu";

    public static readonly IReadOnlyList<(string Wert, string Text)> Regeln =
    [
        (Einzeln, "nur von Hand anhaken"),
        (Immer, "gehört immer dazu"),
        (BeiProdukt, "nur wenn im Angebot ein Produkt vorkommt mit …"),
        (AnlageZu, "ist Anlage zu …"),
    ];

    public const int MaxStichwort = 200;

    /// <summary>Nur Buchstaben und Ziffern, groß — „World-Check“, „World Check“ und „WorldCheck“ sind dasselbe.</summary>
    private static string Kern(string? text) =>
        new((text ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    public static List<string> Stichwoerter(string? stichwort) =>
        (stichwort ?? "").Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(s => Kern(s).Length >= 3).ToList();

    /// <summary>Die erste Angebotsposition, in deren Namen eines der Stichwörter vorkommt; <c>null</c> = keine.</summary>
    public static string? TrefferProdukt(string? stichwort, IEnumerable<string> produkte)
    {
        var kerne = Stichwoerter(stichwort).Select(Kern).ToList();
        return kerne.Count == 0 ? null : produkte.FirstOrDefault(p => kerne.Any(k => Kern(p).Contains(k, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Welche Vorlagen für ein Angebot mit diesen Positionen schon angehakt sind (Schlüssel:
    /// <see cref="VorlageAuswahl.VorlagenVersionId"/>). Eine Anlage folgt ihrer Hauptvorlage.
    /// </summary>
    public static HashSet<int> Vorbelegt(IReadOnlyCollection<VorlageAuswahl> vorlagen, IEnumerable<string> produkte)
    {
        var positionen = produkte.ToList();
        var gewaehlt = vorlagen
            .Where(v => v.Regel == Immer || (v.Regel == BeiProdukt && TrefferProdukt(v.ProduktStichwort, positionen) is not null))
            .ToList();
        var ids = gewaehlt.Select(v => v.VorlagenVersionId).ToHashSet();
        foreach (var anlage in Anlagen(vorlagen, gewaehlt.Select(v => v.VorlageId).ToHashSet()))
            ids.Add(anlage.VorlagenVersionId);
        return ids;
    }

    /// <summary>Anlagen der genannten Hauptvorlagen (Schlüssel: <see cref="VorlageAuswahl.VorlageId"/>).</summary>
    public static IEnumerable<VorlageAuswahl> Anlagen(IEnumerable<VorlageAuswahl> vorlagen, IReadOnlySet<int> hauptVorlageIds) =>
        vorlagen.Where(v => v.Regel == AnlageZu && v.AnlageZuVorlageId is { } haupt && hauptVorlageIds.Contains(haupt));

    /// <summary>Kurzer Text an der Zeile: warum die Vorlage (nicht) angehakt ist.</summary>
    public static string Grund(VorlageAuswahl vorlage, IReadOnlyCollection<VorlageAuswahl> vorlagen, IEnumerable<string> produkte) =>
        vorlage.Regel switch
        {
            Immer => "gehört immer dazu",
            BeiProdukt => TrefferProdukt(vorlage.ProduktStichwort, produkte) is { } treffer
                ? $"im Angebot: {treffer}"
                : $"nicht im Angebot ({string.Join(", ", Stichwoerter(vorlage.ProduktStichwort))})",
            AnlageZu => vorlagen.FirstOrDefault(h => h.VorlageId == vorlage.AnlageZuVorlageId) is { } haupt
                ? $"Anlage zu „{haupt.Name}“"
                : "Anlage",
            _ => "",
        };
}

/// <summary>Mehrere Vorlagen in einem Schritt erzeugen (Fenster „Verträge für den Kunden“).</summary>
/// <param name="AboId">Angebot bzw. Abo für die Angebotsnummer; leer = neuestes, 0 = ohne.</param>
/// <param name="AngebotsDatum">Angebotsdatum von Hand — hat Vorrang vor dem Datum aus Odoo; leer = Datum aus Odoo.</param>
public record VertragspaketAnlage(int KundeId, List<int> VorlagenVersionIds, int? AboId = null, int? AnsprechpartnerId = null,
    DateOnly? AngebotsDatum = null);

/// <summary>Was das Paket erzeugen würde — ohne etwas abzulegen.</summary>
public record VertragspaketVorschau(List<VorschauWert> Werte, List<string> Warnungen, List<VertragspaketTeil> Teile);

/// <param name="Art">Wohin das Dokument kommt, z. B. „eigene Vertragsakte“ oder „Anlage zu … (in dessen Vertragsakte)“.</param>
/// <param name="OffenePlatzhalter">Unbekannte Platzhalter, die im Dokument stehen blieben (nur Word-Vorlagen).</param>
/// <param name="Anhangname">Unter diesem Namen hängt das PDF an der Mail an den Kunden.</param>
public record VertragspaketTeil(int VorlagenVersionId, string Name, string Art, bool IstPdf, List<string> OffenePlatzhalter,
    string? Anhangname = null);

/// <summary>
/// Vorschau einer Datei im Vorlagen-Verzeichnis vor der Freigabe (MP 03.12.2026): das Dokument mit
/// erfundenen Beispielwerten gefüllt und die Liste, was dabei erkannt und ersetzt wurde.
/// </summary>
/// <param name="Erkannt">Platzhalter und Muster-Texte, die im Dokument vorkommen, mit dem eingesetzten Beispielwert.</param>
/// <param name="Unbekannt">„{{…}}“, die die Kundenzentrale nicht kennt — sie blieben im Vertrag stehen.</param>
/// <param name="NichtVerwendet">Bekannte Platzhalter, die in dieser Datei nicht vorkommen.</param>
/// <param name="PdfBase64">Das gefüllte Dokument als PDF; ein fertiges PDF unverändert.</param>
public record VorlagenDateiVorschau(
    string Dateiname, bool IstPdf, List<VorschauWert> Erkannt, List<string> Unbekannt, List<string> NichtVerwendet, string PdfBase64);

public record VorlagenDateiAnfrage(string Dateiname);

/// <summary>
/// Was der Angemeldete mit einem Vertrag tun darf, solange er Entwurf ist (MP 03.12.2026).
/// Die Sperre nennt den Grund, wenn es nicht geht — sie steht als Hinweis am gesperrten Knopf.
/// </summary>
/// <param name="Fassung">Höchste Fassung eines erzeugten Dokuments der Akte (1 = noch nie neu erzeugt).</param>
public record VertragEntwurfRechte(
    int VertragId, bool NeuErzeugen, string? NeuErzeugenSperre, bool Verwerfen, string? VerwerfenSperre, int Fassung);

/// <summary>Entwurf neu erzeugen: dieselben Dokumente noch einmal, als nächste Fassung in derselben Akte.</summary>
/// <param name="AboId">Angebot bzw. Abo für die Angebotsnummer; leer = neuestes, 0 = ohne.</param>
public record VertragNeuErzeugen(int? AboId = null, int? AnsprechpartnerId = null, DateOnly? AngebotsDatum = null);

/// <param name="Grund">Steht im Verlauf des Kunden.</param>
public record VertragVerwerfen(string Grund);

/// <param name="Hinweise">Was der Benutzer wissen muss, z. B. „wurde am … gesendet“ oder eine Datei, die sich nicht verschieben ließ.</param>
public record VertragVerworfen(string Vertragsnummer, List<string> Hinweise);

/// <param name="Vertraege">Je erzeugter Vertragsakte ein Eintrag; Anlagen liegen in der Akte ihres Hauptvertrags.</param>
/// <param name="Anlagen">Beigelegte Anlagen als Text, z. B. „AVV → V-2026-0042“.</param>
public record VertragspaketErgebnis(List<VorlagenErgebnis> Vertraege, List<string> Anlagen);
