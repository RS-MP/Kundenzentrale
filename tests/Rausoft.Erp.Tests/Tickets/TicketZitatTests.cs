using Rausoft.Erp.Domain.Tickets;

namespace Rausoft.Erp.Tests.Tickets;

public class TicketZitatTests
{
    [Fact]
    public void Outlook_klassisch_Trennlinie_mit_Kopf()
    {
        var html = "<html><head><style>p.MsoNormal{margin:0}</style></head><body><p class=\"MsoNormal\">Danke, jetzt geht es.</p>" +
                   "<div style=\"border:none;border-top:solid #E1E1E1 1.0pt;padding:3.0pt 0cm 0cm 0cm\"><p class=\"MsoNormal\"><b>Von:</b> Support &lt;support@idprove.de&gt;<br>" +
                   "<b>Gesendet:</b> Montag<br><b>An:</b> Erika<br><b>Betreff:</b> AW: Export</p></div><p class=\"MsoNormal\">Bitte leeren Sie den Zwischenspeicher.</p></body></html>";
        var (neu, zitat) = TicketZitat.Teilen(html);
        Assert.Contains("Danke, jetzt geht es.", neu);
        Assert.DoesNotContain("Zwischenspeicher", neu);
        Assert.NotNull(zitat);
        Assert.StartsWith("<style>p.MsoNormal{margin:0}</style><div style=\"border:none;border-top:solid", zitat);
        Assert.Contains("Bitte leeren Sie den Zwischenspeicher.", zitat);
    }

    [Theory]
    [InlineData("<div id=\"divRplyFwdMsg\" dir=\"ltr\"><b>Von:</b> x</div><div>alt</div>")]
    [InlineData("<div id=\"appendonsend\"></div><hr><div>alt</div>")]
    [InlineData("<div class=\"gmail_quote gmail_quote_container\"><div class=\"gmail_attr\">Am Mo. schrieb X:</div><blockquote>alt</blockquote></div>")]
    [InlineData("<blockquote type=\"cite\">alt</blockquote>")]
    [InlineData("<div class=\"moz-cite-prefix\">Am 09.12.2026 um 14:05 schrieb X:</div><blockquote type=\"cite\">alt</blockquote>")]
    [InlineData("<p>-----Ursprüngliche Nachricht-----</p><p>Von: X</p><p>alt</p>")]
    [InlineData("<hr style=\"width:98%\"><div><b>From:</b> X<br><b>Sent:</b> Monday</div><div>alt</div>")]
    public void Gaengige_Mailprogramme(string zitatHtml)
    {
        var (neu, zitat) = TicketZitat.Teilen("<div>Neue Antwort des Kunden.</div>" + zitatHtml);
        Assert.Equal("<div>Neue Antwort des Kunden.</div>", neu);
        Assert.NotNull(zitat);
        Assert.Contains("alt", zitat);
    }

    [Fact]
    public void Kopf_ohne_Trennlinie_wird_am_Element_geschnitten()
    {
        var html = "<p>Neu.</p><p><b>Von:</b> Support &lt;s@x.de&gt;<br><b>Gesendet:</b> heute<br><b>Betreff:</b> AW</p><p>Alt.</p>";
        var (neu, zitat) = TicketZitat.Teilen(html);
        Assert.Equal("<p>Neu.</p><p>", neu);
        Assert.StartsWith("<b>Von:</b> Support", zitat);
    }

    [Fact]
    public void Schrieb_Zeile_vor_eingeruecktem_Zitat()
    {
        var html = "<p>Passt, danke.</p><p>Am 09.12.2026 um 14:05 schrieb ID.prove Support &lt;support@idprove.de&gt;:</p>" +
                   "<blockquote style=\"margin:0 0 0 8px\"><p>Frühere Antwort.</p></blockquote>";
        var (neu, zitat) = TicketZitat.Teilen(html);
        Assert.Equal("<p>Passt, danke.</p>", neu);
        Assert.StartsWith("<p>Am 09.12.2026 um 14:05 schrieb", zitat);
    }

    [Fact]
    public void Ohne_Zitat_bleibt_die_Mail_ganz()
    {
        var html = "<p>Hallo,</p><p>von mir aus gern: am Montag um 10.</p><blockquote>Ein hervorgehobener Satz, kein Zitat einer Mail.</blockquote>";
        Assert.Equal((html, null), TicketZitat.Teilen(html));
        Assert.Equal(("", null), TicketZitat.Teilen(null));
    }

    [Fact]
    public void Weitergeleitete_Mail_ist_selbst_der_Inhalt()
    {
        // Über dem Kopf steht nichts Lesbares — dann gibt es kein „Zitat“, die Mail bleibt ganz
        var html = "<style>p{margin:0}</style><b>Von:</b> Erika &lt;e@x.de&gt;<br><b>Gesendet:</b> Montag<br><b>Betreff:</b> Export<p>Hallo, der Export geht nicht.</p>";
        Assert.Equal((html, null), TicketZitat.Teilen(html));
    }

    [Fact]
    public void Text_mit_Zitatzeichen_und_Schrieb_Zeile()
    {
        var text = "Danke, das hat geholfen.\n\nAm 09.12.2026 um 14:05 schrieb Support <s@x.de>:\n> Bitte leeren Sie den Zwischenspeicher.\n> Gruß";
        var (neu, zitat) = TicketZitat.TeilenText(text);
        Assert.Equal("Danke, das hat geholfen.", neu);
        Assert.StartsWith("Am 09.12.2026 um 14:05 schrieb", zitat);
    }

    [Fact]
    public void Text_mit_Outlook_Kopf()
    {
        var text = "Neu.\r\n\r\nVon: Support <s@x.de>\r\nGesendet: Montag\r\nBetreff: AW\r\n\r\nAlt.";
        var (neu, zitat) = TicketZitat.TeilenText(text);
        Assert.Equal("Neu.", neu);
        Assert.StartsWith("Von: Support", zitat);
    }

    [Fact]
    public void Text_ohne_Zitat_und_nur_Zitat_bleiben_ganz()
    {
        Assert.Equal(("Nur ein Satz.", null), TicketZitat.TeilenText("Nur ein Satz."));
        Assert.Equal(("> nur zitiert", null), TicketZitat.TeilenText("> nur zitiert"));
        Assert.Equal(("", null), TicketZitat.TeilenText(null));
    }

    [Theory]
    [InlineData("Sehr geehrte Damen und Herren,\n\nder Export bricht nach 200 Datensätzen ab.\nViele Grüße", "der Export bricht nach 200 Datensätzen ab. Viele Grüße")]
    [InlineData("Hallo Herr Hilfreich,\nkurze Frage zum Zugang.", "kurze Frage zum Zugang.")]
    [InlineData("Guten Morgen,", "Guten Morgen,")]                    // nur eine Zeile: Sie bleibt
    [InlineData("Halloween-Aktion: Bitte Zugang sperren.", "Halloween-Aktion: Bitte Zugang sperren.")]
    [InlineData("", "")]
    public void Vorschau_ohne_Anrede(string text, string erwartet) =>
        Assert.Equal(erwartet, TicketZitat.Vorschau(text));

    [Fact]
    public void Vorschau_wird_gekuerzt()
    {
        var vorschau = TicketZitat.Vorschau(new string('a', 500), 50);
        Assert.Equal(50, vorschau.Length);
        Assert.EndsWith("…", vorschau);
    }
}
