using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Füllt Word-Vorlagen (.docx) mit Kundendaten. Unterstützt zwei Mechanismen:
/// {{Platzhalter}} für neue Vorlagen und die Muster-Texte der bestehenden
/// Lizenzbedingungen-Vorlage ("Muster GmbH", "xxxxx" …). Ersetzt wird je
/// Absatz über Textlauf-Grenzen hinweg (Word zerteilt Texte intern beliebig).
/// PDF-Export folgt mit Telerik Document Processing (Stufe 1b).
/// </summary>
public static class VorlagenDienst
{
    /// <summary>
    /// Ersetzt die Schlüssel in Fließtext, Kopf- und Fußzeilen.
    /// Schlüssel werden in absteigender Länge ersetzt (längere zuerst),
    /// damit sich überlappende Muster nicht gegenseitig zerstören.
    /// Liefert alle danach noch offenen {{Platzhalter}} zurück.
    /// </summary>
    public static List<string> Fuellen(Stream dokument, IReadOnlyDictionary<string, string> werte)
    {
        using var doc = WordprocessingDocument.Open(dokument, true);
        var sortiert = werte.OrderByDescending(w => w.Key.Length).ToList();

        var wurzeln = new List<OpenXmlPartRootElement?>
        {
            doc.MainDocumentPart?.Document,
        };
        if (doc.MainDocumentPart is not null)
        {
            wurzeln.AddRange(doc.MainDocumentPart.HeaderParts.Select(p => (OpenXmlPartRootElement?)p.Header));
            wurzeln.AddRange(doc.MainDocumentPart.FooterParts.Select(p => (OpenXmlPartRootElement?)p.Footer));
        }

        var offen = new HashSet<string>();
        foreach (var wurzel in wurzeln.Where(w => w is not null))
        {
            foreach (var absatz in wurzel!.Descendants<Paragraph>())
                ErsetzeImAbsatz(absatz, sortiert, offen);
            wurzel.Save();
        }
        return offen.OrderBy(o => o).ToList();
    }

    /// <summary>
    /// Alle {{Platzhalter}} einer Vorlage (Fließtext, Kopf-/Fußzeilen) — für die
    /// Prüfung vor der Freigabe. Liest nur, verändert nichts.
    /// </summary>
    public static List<string> Platzhalter(Stream dokument)
    {
        using var doc = WordprocessingDocument.Open(dokument, false);
        var wurzeln = new List<OpenXmlElement?> { doc.MainDocumentPart?.Document };
        if (doc.MainDocumentPart is not null)
        {
            wurzeln.AddRange(doc.MainDocumentPart.HeaderParts.Select(p => (OpenXmlElement?)p.Header));
            wurzeln.AddRange(doc.MainDocumentPart.FooterParts.Select(p => (OpenXmlElement?)p.Footer));
        }

        var gefunden = new HashSet<string>();
        foreach (var absatz in wurzeln.Where(w => w is not null).SelectMany(w => w!.Descendants<Paragraph>()))
        {
            // Absatztext über Textlauf-Grenzen hinweg (Word zerteilt Platzhalter intern)
            var text = string.Concat(absatz.Descendants<Text>().Select(t => t.Text));
            foreach (System.Text.RegularExpressions.Match treffer in
                     System.Text.RegularExpressions.Regex.Matches(text, @"\{\{[^}]{1,60}\}\}"))
                gefunden.Add(treffer.Value);
        }
        return gefunden.OrderBy(p => p).ToList();
    }

    /// <summary>
    /// Welche der Schlüssel (Platzhalter und Muster-Texte) im Dokument vorkommen — für die Vorschau
    /// vor der Freigabe: „Das wird ersetzt“. Liest nur, verändert nichts.
    /// </summary>
    public static List<string> Vorkommen(Stream dokument, IEnumerable<string> schluessel)
    {
        using var doc = WordprocessingDocument.Open(dokument, false);
        var wurzeln = new List<OpenXmlElement?> { doc.MainDocumentPart?.Document };
        if (doc.MainDocumentPart is not null)
        {
            wurzeln.AddRange(doc.MainDocumentPart.HeaderParts.Select(p => (OpenXmlElement?)p.Header));
            wurzeln.AddRange(doc.MainDocumentPart.FooterParts.Select(p => (OpenXmlElement?)p.Footer));
        }
        // Längere Schlüssel zuerst und aus dem Text nehmen — wie beim Füllen: „57319 Bad Musterburg“
        // zählt dann nicht zusätzlich als „57319“ und „Bad Musterburg“
        var sortiert = schluessel.OrderByDescending(s => s.Length).ToList();
        var gefunden = new HashSet<string>();
        foreach (var absatz in wurzeln.Where(w => w is not null).SelectMany(w => w!.Descendants<Paragraph>()))
        {
            var text = string.Concat(absatz.Descendants<Text>().Select(t => t.Text));
            foreach (var s in sortiert)
            {
                if (!text.Contains(s, StringComparison.Ordinal))
                    continue;
                gefunden.Add(s);
                text = text.Replace(s, " ", StringComparison.Ordinal);
            }
        }
        return sortiert.Where(gefunden.Contains).ToList();
    }

    private static void ErsetzeImAbsatz(
        Paragraph absatz, List<KeyValuePair<string, string>> werte, HashSet<string> offen)
    {
        var texte = absatz.Descendants<Text>().ToList();
        if (texte.Count == 0)
            return;

        var gesamt = string.Concat(texte.Select(t => t.Text));
        var neu = gesamt;
        foreach (var (schluessel, wert) in werte)
            neu = neu.Replace(schluessel, wert, StringComparison.Ordinal);

        foreach (System.Text.RegularExpressions.Match rest in
                 System.Text.RegularExpressions.Regex.Matches(neu, @"\{\{[^}]{1,60}\}\}"))
            offen.Add(rest.Value);

        if (neu == gesamt)
            return;

        // Gesamten Absatztext in den ersten Textlauf legen; die Zeichenformatierung
        // des ersten Laufs gilt dann für den ganzen Absatz (nur bei Treffer-Absätzen).
        texte[0].Text = neu;
        texte[0].Space = SpaceProcessingModeValues.Preserve;
        foreach (var text in texte.Skip(1))
            text.Text = string.Empty;
    }
}
