namespace Rausoft.Erp.Web.Komponenten;

/// <summary>
/// Dokumente für die Rahmen des Ticketsystems (Mail ansehen, Antwort und Signatur schreiben).
/// Die Rahmen laufen ohne Skripte, und in ihnen wird nichts nachgeladen (keine Zählpixel, keine
/// fremden Schriften): nur eingebettete Bilder und eigene Formatierung.
/// </summary>
public static class TicketRahmen
{
    private const string Schutz =
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">";

    private const string Schrift =
        "body{font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222;background:#fff;margin:12px;overflow-wrap:anywhere}img{max-width:100%;height:auto}";

    /// <summary>Eine Mail zur Ansicht: Verweise sind dort nicht anklickbar.</summary>
    public static string Anzeige(string html) =>
        $"<!doctype html><html><head><meta charset=\"utf-8\">{Schutz}<style>{Schrift}a{{pointer-events:none}}table{{max-width:100%}}</style></head><body>{html}</body></html>";

    /// <summary>Ein Schreibfeld: derselbe Rahmen, aber der Inhalt lässt sich schreiben — formatiert, ohne HTML zu sehen.</summary>
    public static string Schreibfeld(string? html, int mindestHoehe = 150) =>
        $"<!doctype html><html><head><meta charset=\"utf-8\">{Schutz}<style>{Schrift}body{{min-height:{mindestHoehe}px;outline:0}}p{{margin:0 0 10px}}</style></head><body contenteditable=\"true\" spellcheck=\"true\" lang=\"de\">{html}</body></html>";
}
