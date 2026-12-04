namespace Rausoft.Erp.Domain.Contracts;

/// <summary>
/// Was mit einem erzeugten Vertrag geht, solange er Entwurf ist (Entscheidungen MP 03.12.2026):
/// „Neu erzeugen“ — dasselbe Dokument noch einmal, als nächste Fassung in derselben Akte und mit
/// derselben Vertragsnummer — und „Verwerfen“, wenn der Vertrag ganz weg soll. Beides endet mit
/// der Unterschrift: Ab dann ist die Akte ein Beleg. Reine Regeln, ohne Datenbank prüfbar.
/// </summary>
public static class VertragsEntwurf
{
    public const int MaxGrund = 300;

    /// <param name="Unterschrieben">An einem Bestandteil ist die Unterschrift erfasst (oder die unterschriebene Fassung abgelegt).</param>
    /// <param name="DokumenteAusVorlage">Dokumente, die die Kundenzentrale aus einer Vorlage erzeugt hat.</param>
    /// <param name="DokumenteGesamt">Alle Dokumente der Akte, auch von Hand registrierte aus der Ablage.</param>
    /// <param name="IstErsteller">Der Angemeldete hat ein Dokument dieser Akte erzeugt.</param>
    public sealed record Lage(
        VertragsStatus Status, bool Unterschrieben, int DokumenteAusVorlage, int DokumenteGesamt,
        bool IstErsteller, bool IstAdmin);

    private static string? Grundsperre(Lage l, string tun) =>
        l.Status != VertragsStatus.Entwurf
            ? $"Nur ein Entwurf lässt sich {tun} — dieser Vertrag ist {StatusText(l.Status)}."
        : l.Unterschrieben
            ? $"Am Vertrag ist schon eine Unterschrift erfasst — er lässt sich nicht mehr {tun}."
        : null;

    /// <summary>Warum sich der Vertrag nicht neu erzeugen lässt; <c>null</c> = es geht.</summary>
    public static string? NeuErzeugenSperre(Lage l) =>
        Grundsperre(l, "neu erzeugen")
        ?? (l.DokumenteAusVorlage == 0 ? "Der Vertrag wurde nicht aus einer Vorlage erzeugt — es gibt nichts neu zu erzeugen." : null);

    /// <summary>
    /// Warum sich der Vertrag nicht verwerfen lässt; <c>null</c> = es geht. Verworfen wird nur, was
    /// die Kundenzentrale selbst erzeugt hat — sonst wanderten Dateien aus dem Kunden Archiv nach
    /// „Verworfen“. Verwerfen darf, wer den Entwurf erstellt hat, oder ein Admin.
    /// </summary>
    public static string? VerwerfenSperre(Lage l) =>
        Grundsperre(l, "verwerfen")
        ?? (l.DokumenteGesamt == 0 || l.DokumenteAusVorlage != l.DokumenteGesamt
            ? "Verwerfen lässt sich nur ein Vertrag, den die Kundenzentrale vollständig aus Vorlagen erzeugt hat. Für alles andere gibt es das Löschen durch einen Admin."
        : !l.IstErsteller && !l.IstAdmin
            ? "Verwerfen darf, wer den Entwurf erstellt hat, oder ein Admin."
        : null);

    /// <summary>
    /// Beim Neu-Erzeugen bleibt ein fertiges PDF (z. B. der AVV), dessen Vorlage sich nicht geändert
    /// hat, wie es ist: Die neue Fassung wäre Byte für Byte dieselbe Datei — nur ein Duplikat in der
    /// Akte (MP 03.12.2026, „zu unübersichtlich“). Word-Vorlagen werden immer neu gefüllt.
    /// </summary>
    public static bool BleibtWieEsIst(bool istPdf, int bisherVorlagenVersionId, int gueltigeVorlagenVersionId) =>
        istPdf && bisherVorlagenVersionId == gueltigeVorlagenVersionId;

    private static string StatusText(VertragsStatus status) => status switch
    {
        VertragsStatus.Aktiv => "aktiv",
        VertragsStatus.Gekuendigt => "gekündigt",
        VertragsStatus.Beendet => "beendet",
        _ => "ein Entwurf",
    };

    /// <summary>
    /// Wohin die Datei eines verworfenen Entwurfs wandert: Unterordner „Verworfen“ neben der Datei,
    /// die Vertragsnummer vorn am Namen — so bleibt sie auffindbar und stößt mit nichts zusammen.
    /// </summary>
    public static string VerworfenPfad(string dateipfad, string vertragsnummer) =>
        Path.Combine(Path.GetDirectoryName(dateipfad) ?? "", "Verworfen", $"{vertragsnummer}_{Path.GetFileName(dateipfad)}");
}
