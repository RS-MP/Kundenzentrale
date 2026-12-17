using Rausoft.Erp.Domain.Tickets;

namespace Rausoft.Erp.Tests.Tickets;

public class TicketWeiterleitungTests
{
    private static readonly string[] Eigene = ["support@idprove.de", "mp@rausoft.de"];

    private const string OutlookText =
        "Support Weiterleitung\n\nMit freundlichen Grüßen\nM. P.\nrausoft GmbH\n\n" +
        "Von: Erika Beispiel <Erika.Beispiel@firma.de>\n" +
        "Gesendet: Montag, 7. Dezember 2026 10:12\n" +
        "An: MP <mp@rausoft.de>; Kollege Zwei <zwei@firma.de>\n" +
        "Cc: Chef <chef@firma.de>; support@idprove.de\n" +
        "Betreff: Export schlägt fehl\n\n" +
        "Hallo Herr P.,\nder Export geht nicht.\n";

    [Fact]
    public void Outlook_Weiterleitung_liefert_Absender_Cc_und_Betreff()
    {
        var w = TicketWeiterleitung.Lesen("WG: Export schlägt fehl", OutlookText, null, Eigene);
        Assert.NotNull(w);
        Assert.Equal("erika.beispiel@firma.de", w.Absender);
        Assert.Equal("Erika Beispiel", w.AbsenderName);
        // Übrige Empfänger und Cc der ursprünglichen Mail — ohne den Weiterleitenden und das Support-Postfach
        Assert.Equal(["zwei@firma.de", "chef@firma.de"], w.Cc);
        Assert.Equal("Export schlägt fehl", w.Betreff);
        Assert.StartsWith("Von: Erika Beispiel", w.Text);
        Assert.DoesNotContain("Support Weiterleitung", w.Text);
    }

    [Theory]
    [InlineData("support weiterleitung")]
    [InlineData("SUPPORT-WEITERLEITUNG")]
    [InlineData("Supportweiterleitung bitte")]
    public void Marke_in_jeder_Schreibweise(string marke)
    {
        var text = OutlookText.Replace("Support Weiterleitung", marke);
        Assert.NotNull(TicketWeiterleitung.Lesen("WG: x", text, null, Eigene));
    }

    [Fact]
    public void Marke_im_Betreff_genuegt()
    {
        var text = OutlookText.Replace("Support Weiterleitung\n\n", "");
        Assert.NotNull(TicketWeiterleitung.Lesen("Support Weiterleitung: WG: Export", text, null, Eigene));
    }

    [Fact]
    public void Ohne_Marke_bleibt_es_die_Mail_des_Mitarbeiters()
    {
        var text = OutlookText.Replace("Support Weiterleitung", "Könnt ihr mal schauen?");
        Assert.Null(TicketWeiterleitung.Lesen("WG: Export schlägt fehl", text, null, Eigene));
    }

    [Fact]
    public void Marke_nur_in_der_urspruenglichen_Mail_zaehlt_nicht()
    {
        var text = OutlookText.Replace("Support Weiterleitung\n\n", "").Replace("der Export geht nicht.", "Betrifft eure Support Weiterleitung.");
        Assert.False(TicketWeiterleitung.HatMarke("WG: Export", text));
        Assert.Null(TicketWeiterleitung.Lesen("WG: Export", text, null, Eigene));
    }

    [Fact]
    public void Absender_nur_als_Name_ist_nicht_lesbar()
    {
        var text = OutlookText.Replace("Erika Beispiel <Erika.Beispiel@firma.de>", "Erika Beispiel");
        Assert.True(TicketWeiterleitung.HatMarke(null, text));
        Assert.Null(TicketWeiterleitung.Lesen(null, text, null, Eigene));
    }

    [Fact]
    public void Eigene_Adresse_als_Absender_ist_keine_Weiterleitung_eines_Kunden()
    {
        var text = OutlookText.Replace("Erika.Beispiel@firma.de", "mp@rausoft.de");
        Assert.Null(TicketWeiterleitung.Lesen(null, text, null, Eigene));
    }

    [Fact]
    public void Englischer_Kopf_und_mailto_Schreibweise()
    {
        var text = "Support Weiterleitung\n\n-----Original Message-----\n" +
                   "From: John Doe [mailto:john.doe@example.org]\nSent: Monday, December 7, 2026 10:12 AM\n" +
                   "To: mp@rausoft.de\nSubject: Login broken\n\nHi,\nplease help.";
        var w = TicketWeiterleitung.Lesen("FW: Login broken", text, null, Eigene);
        Assert.NotNull(w);
        Assert.Equal("john.doe@example.org", w.Absender);
        Assert.Equal("John Doe", w.AbsenderName);
        Assert.Empty(w.Cc);
        Assert.Equal("Login broken", w.Betreff);
    }

    [Fact]
    public void Kopf_aus_HTML_gelesenem_Text_mit_Sternen()
    {
        // So sieht der Kopf aus, wenn ein Programm die fett gesetzten Feldnamen als *Von:* in den Text schreibt
        var text = "Support Weiterleitung\n\n*Von:* Erika <erika@firma.de>\n*Gesendet:* heute\n*An:* mp@rausoft.de\n*Betreff:* Frage\n\nText";
        var w = TicketWeiterleitung.Lesen(null, text, null, Eigene);
        Assert.NotNull(w);
        Assert.Equal("erika@firma.de", w.Absender);
        Assert.Equal("Frage", w.Betreff);
    }

    [Fact]
    public void Html_beginnt_am_Kopf_der_urspruenglichen_Mail_und_behaelt_die_Formatvorlagen()
    {
        var html = "<html><head><style>p.MsoNormal{margin:0}</style></head><body>" +
                   "<p class=\"MsoNormal\">Support Weiterleitung</p><p>Gruß MP, rausoft</p>" +
                   "<div style=\"border-top:solid #E1E1E1 1pt\"><p class=\"MsoNormal\"><b>Von:</b> Erika Beispiel &lt;erika.beispiel@firma.de&gt;<br>" +
                   "<b>Gesendet:</b> Montag<br><b>An:</b> MP<br><b>Betreff:</b> Export</p></div><p>Hallo, der Export geht nicht.</p></body></html>";
        var w = TicketWeiterleitung.Lesen(null, TicketRegeln.TextAusHtml(html), html, Eigene);
        Assert.NotNull(w);
        Assert.Equal("erika.beispiel@firma.de", w.Absender);
        Assert.StartsWith("<style>p.MsoNormal{margin:0}</style><b>Von:</b>", w.Html);
        Assert.DoesNotContain("Support Weiterleitung", w.Html);
        Assert.DoesNotContain("Gruß MP", w.Html);
        Assert.Contains("der Export geht nicht", w.Html);
    }

    [Fact]
    public void CcText_ohne_eigene_ohne_Doppelte()
    {
        Assert.Equal("a@x.de; b@y.de",
            TicketWeiterleitung.CcText(["A@x.de", "support@idprove.de", "b@y.de", "a@x.de", "kein", null], ["support@idprove.de", null]));
        Assert.Null(TicketWeiterleitung.CcText(["support@idprove.de"], ["support@idprove.de"]));
        Assert.Equal(["a@x.de", "b@y.de"], TicketWeiterleitung.CcListe("a@x.de; b@y.de"));
        Assert.Empty(TicketWeiterleitung.CcListe(null));
    }

    // --- Antwort als Vorlage -------------------------------------------------------------

    [Fact]
    public void AlsVorlage_ersetzt_Anrede_und_Signatur()
    {
        var signatur = TicketRegeln.Signatur("Max Muster", "ID.prove Support<br>Tel. 0123");
        var antwort = TicketRegeln.LeereAntwort("Sehr geehrte Frau Beispiel", signatur).Replace("<p><br></p>", "<p>bitte das Passwort neu setzen.</p>");
        var vorlage = TicketRegeln.AlsVorlage(antwort, "Max Muster", "ID.prove Support<br>Tel. 0123");
        Assert.StartsWith("<p>{{Briefanrede}},</p>", vorlage);
        Assert.Contains("bitte das Passwort neu setzen.", vorlage);
        Assert.EndsWith("<p>{{Mitarbeiter.Signatur}}</p>", vorlage);
        Assert.DoesNotContain("Max Muster", vorlage);
    }

    [Fact]
    public void AlsVorlage_findet_die_Signatur_auch_nach_dem_Umschreiben_durch_den_Browser()
    {
        var antwort = "<p>Hallo Herr Beispiel,</p><p>Text</p><p>Max Muster<br />ID.prove Support<BR>Tel. 0123</p>";
        var vorlage = TicketRegeln.AlsVorlage(antwort, "Max Muster", "ID.prove Support<br>Tel. 0123");
        Assert.Equal("<p>{{Briefanrede}},</p><p>Text</p><p>{{Mitarbeiter.Signatur}}</p>", vorlage);
    }

    [Fact]
    public void AlsVorlage_laesst_stehen_was_sie_nicht_erkennt()
    {
        var antwort = "<p>Kurze Rückmeldung: erledigt.</p><p>Gruß, Sehr geehrte Frau X, steht mitten im Text</p>";
        Assert.Equal(antwort, TicketRegeln.AlsVorlage(antwort, "Max Muster", null));
        Assert.Equal("", TicketRegeln.AlsVorlage(null, null, null));
    }
}
