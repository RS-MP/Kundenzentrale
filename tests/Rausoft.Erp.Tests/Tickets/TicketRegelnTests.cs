using Rausoft.Erp.Domain.Tickets;

namespace Rausoft.Erp.Tests.Tickets;

public class TicketRegelnTests
{
    // --- Ticketnummer und Betreff ------------------------------------------------------

    [Fact]
    public void Nummer_ist_fuenfstellig_und_waechst_darueber_hinaus()
    {
        Assert.Equal("T-00042", TicketRegeln.Nummer(42));
        Assert.Equal("T-123456", TicketRegeln.Nummer(123456));
    }

    [Theory]
    [InlineData("AW: Login geht nicht [T-00042]", 42)]
    [InlineData("Re: [t-7] Frage", 7)]
    [InlineData("WG: [ T-00123 ] noch etwas", 123)]
    public void NummerAusBetreff_findet_die_Marke(string betreff, int erwartet) =>
        Assert.Equal(erwartet, TicketRegeln.NummerAusBetreff(betreff));

    [Theory]
    [InlineData("Login geht nicht")]
    [InlineData("Rechnung T-00042")]          // ohne eckige Klammern keine Marke
    [InlineData("[T-0]")]
    [InlineData("[T-99999999999]")]           // passt in keine Zahl
    [InlineData(null)]
    public void NummerAusBetreff_ohne_Marke_ist_null(string? betreff) =>
        Assert.Null(TicketRegeln.NummerAusBetreff(betreff));

    [Theory]
    [InlineData("AW: Re: WG: Login geht nicht [T-00042]", "Login geht nicht")]
    [InlineData("  Antwort:   Frage zur   Rechnung ", "Frage zur Rechnung")]
    [InlineData("Re[2]: Fwd: Test", "Test")]
    [InlineData("Regelung ab Januar", "Regelung ab Januar")]   // „Re“ am Wortanfang ist kein Vorsatz
    [InlineData("", "(ohne Betreff)")]
    [InlineData(null, "(ohne Betreff)")]
    public void BetreffKern_ohne_Vorsaetze_und_Marke(string? betreff, string erwartet) =>
        Assert.Equal(erwartet, TicketRegeln.BetreffKern(betreff));

    [Fact]
    public void AntwortBetreff_traegt_die_Nummer_genau_einmal()
    {
        var betreff = TicketRegeln.AntwortBetreff("AW: Login geht nicht [T-00042]", 42);
        Assert.Equal("AW: Login geht nicht [T-00042]", betreff);
        Assert.Equal(42, TicketRegeln.NummerAusBetreff(betreff));
    }

    [Fact]
    public void AntwortBetreff_bleibt_in_der_Laenge_und_behaelt_die_Nummer()
    {
        var betreff = TicketRegeln.AntwortBetreff(new string('x', 2000), 7);
        Assert.True(betreff.Length <= TicketRegeln.MaxBetreff);
        Assert.EndsWith("[T-00007]", betreff);
    }

    [Fact]
    public void Nummer_im_Betreff_zaehlt_nur_fuer_Beteiligte()
    {
        string?[] imTicket = ["kunde@firma.de", "Zweiter@Firma.de", null];
        Assert.True(TicketRegeln.DarfUeberBetreff("KUNDE@firma.de", imTicket));
        Assert.True(TicketRegeln.DarfUeberBetreff("<zweiter@firma.de>", imTicket));
        Assert.False(TicketRegeln.DarfUeberBetreff("fremder@anderswo.de", imTicket));
        Assert.False(TicketRegeln.DarfUeberBetreff(null, imTicket));
        Assert.False(TicketRegeln.DarfUeberBetreff("kein-at", imTicket));
    }

    // --- Gesprächsfaden ----------------------------------------------------------------

    [Theory]
    [InlineData("<abc@mail.example>", "abc@mail.example")]
    [InlineData("  abc@mail.example ", "abc@mail.example")]
    public void Kennung_ohne_Klammern(string roh, string erwartet) =>
        Assert.Equal(erwartet, TicketRegeln.Kennung(roh));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<>")]
    [InlineData("<a b@x>")]
    public void Kennung_unbrauchbar_ist_null(string? roh) =>
        Assert.Null(TicketRegeln.Kennung(roh));

    [Fact]
    public void Kennung_zu_lang_ist_null() =>
        Assert.Null(TicketRegeln.Kennung(new string('a', TicketRegeln.MaxKennung + 1)));

    [Fact]
    public void Bezuege_neueste_zuerst_ohne_Doppelte()
    {
        var bezuege = TicketRegeln.Bezuege("<c@x>", ["<a@x>", "<b@x>", "<c@x>"]);
        Assert.Equal(["c@x", "b@x", "a@x"], bezuege);
    }

    [Fact]
    public void Bezuege_vertragen_mehrere_Kennungen_in_einem_Wert_und_nichts()
    {
        Assert.Equal(["a@x", "b@x"], TicketRegeln.Bezuege("<a@x> <b@x>", null));
        Assert.Empty(TicketRegeln.Bezuege(null, null));
    }

    [Fact]
    public void ErsatzKennung_ist_fuer_dieselbe_Mail_dieselbe()
    {
        var datum = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(1));
        var a = TicketRegeln.ErsatzKennung("Kunde@Firma.de", datum, "Frage");
        Assert.Equal(a, TicketRegeln.ErsatzKennung("kunde@firma.de ", datum, " Frage"));
        Assert.NotEqual(a, TicketRegeln.ErsatzKennung("kunde@firma.de", datum, "Andere Frage"));
        Assert.NotNull(TicketRegeln.Kennung(a));
    }

    [Fact]
    public void NeueKennung_unter_der_Domaene_der_Support_Adresse()
    {
        var kennung = TicketRegeln.NeueKennung(Guid.Parse("11111111-2222-3333-4444-555555555555"), "Support@IDprove.de");
        Assert.Equal("kz-11111111222233334444555555555555@idprove.de", kennung);
        Assert.NotNull(TicketRegeln.Kennung(kennung));
    }

    // --- Automatische Mails ------------------------------------------------------------

    private static Func<string, string?> Kopf(params (string Name, string Wert)[] zeilen) =>
        name => zeilen.FirstOrDefault(z => z.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Wert;

    [Fact]
    public void Gewoehnliche_Mail_ist_nicht_automatisch() =>
        Assert.Equal(TicketAutomatik.Nein, TicketRegeln.Automatik(Kopf(), "kunde@firma.de", "support@idprove.de"));

    [Fact]
    public void Eigene_Adresse_laeuft_nicht_im_Kreis() =>
        Assert.Equal(TicketAutomatik.Eigene, TicketRegeln.Automatik(Kopf(), "Support@IDprove.de", "support@idprove.de"));

    [Theory]
    [InlineData("Auto-Submitted", "auto-replied")]
    [InlineData("Auto-Submitted", "auto-replied; owner-email=\"x@y.de\"")]
    [InlineData("X-Autoreply", "yes")]
    [InlineData("Precedence", "auto_reply")]
    public void Abwesenheitsnotiz_wird_erkannt(string name, string wert) =>
        Assert.Equal(TicketAutomatik.Abwesenheit, TicketRegeln.Automatik(Kopf((name, wert)), "kunde@firma.de", "support@idprove.de"));

    [Fact]
    public void Exchange_Abwesenheit_wird_erkannt() =>
        Assert.Equal(TicketAutomatik.Abwesenheit, TicketRegeln.Automatik(
            Kopf(("Auto-Submitted", "auto-generated"), ("X-Auto-Response-Suppress", "All")), "kunde@firma.de", "support@idprove.de"));

    [Theory]
    [InlineData("Auto-Submitted", "auto-generated")]     // Benachrichtigung eines anderen Systems: lieber ein Ticket zu viel
    [InlineData("Auto-Submitted", "no")]
    [InlineData("Precedence", "bulk")]
    [InlineData("X-Auto-Response-Suppress", "All")]      // setzt Outlook auch an gewöhnliche Mails
    public void Rundschreiben_und_Systemmails_werden_Tickets(string name, string wert) =>
        Assert.Equal(TicketAutomatik.Nein, TicketRegeln.Automatik(Kopf((name, wert)), "kunde@firma.de", "support@idprove.de"));

    [Fact]
    public void Unzustellbarkeit_wird_erkannt()
    {
        Assert.Equal(TicketAutomatik.Unzustellbar, TicketRegeln.Automatik(Kopf(), "MAILER-DAEMON@mx.example", "support@idprove.de"));
        Assert.Equal(TicketAutomatik.Unzustellbar, TicketRegeln.Automatik(Kopf(), "postmaster@firma.de", "support@idprove.de"));
        Assert.Equal(TicketAutomatik.Unzustellbar, TicketRegeln.Automatik(Kopf(), "x@firma.de", "support@idprove.de", "delivery-status"));
        Assert.Equal(TicketAutomatik.Unzustellbar, TicketRegeln.Automatik(Kopf(("X-Failed-Recipients", "a@b.de")), "x@firma.de", "support@idprove.de"));
        Assert.Equal(TicketAutomatik.Unzustellbar, TicketRegeln.Automatik(Kopf(("Return-Path", "<>")), "x@firma.de", "support@idprove.de"));
    }

    // --- Status ------------------------------------------------------------------------

    [Theory]
    [InlineData(TicketStatus.Erledigt, true, TicketStatus.InArbeit)]
    [InlineData(TicketStatus.Erledigt, false, TicketStatus.Neu)]
    [InlineData(TicketStatus.WartetAufKunde, true, TicketStatus.InArbeit)]
    [InlineData(TicketStatus.WartetAufKunde, false, TicketStatus.Neu)]
    [InlineData(TicketStatus.InArbeit, true, TicketStatus.InArbeit)]
    [InlineData(TicketStatus.Neu, false, TicketStatus.Neu)]
    public void Antwort_des_Kunden_oeffnet_das_Ticket_wieder(TicketStatus bisher, bool zustaendig, TicketStatus erwartet) =>
        Assert.Equal(erwartet, TicketRegeln.NachEingang(bisher, zustaendig));

    [Fact]
    public void Statuswechsel_kurz_hintereinander_hinterlassen_nur_den_letzten()
    {
        var eben = TimeSpan.FromSeconds(20);
        Assert.True(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Ereignis, "Status: In Arbeit", dieselbePerson: true, eben));
        // jemand anderes, zu lange her, etwas anderes dazwischen: Der alte Vermerk bleibt
        Assert.False(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Ereignis, "Status: In Arbeit", dieselbePerson: false, eben));
        Assert.False(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Ereignis, "Status: In Arbeit", true, TimeSpan.FromSeconds(61)));
        Assert.False(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Ereignis, "Übernommen", true, eben));
        Assert.False(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Notiz, "Status: In Arbeit", true, eben));
        Assert.False(TicketRegeln.StatusVermerkErsetzen(TicketNachrichtArt.Eingehend, null, true, eben));
    }

    [Fact]
    public void Status_Schluessel_gehen_hin_und_zurueck()
    {
        foreach (var status in Enum.GetValues<TicketStatus>())
            Assert.Equal(status, TicketRegeln.StatusAus(TicketRegeln.StatusSchluessel(status)));
        Assert.Null(TicketRegeln.StatusAus("irgendwas"));
        Assert.Null(TicketRegeln.StatusAus(null));
    }

    // --- Anhänge -----------------------------------------------------------------------

    [Fact]
    public void Anhang_gewoehnlich_wird_uebernommen() =>
        Assert.Null(TicketRegeln.AnhangAusschluss("bildschirm.png", 200_000, 0, 0));

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("makro.docm")]
    [InlineData("seite.html")]
    [InlineData("bild.svg")]
    public void Anhang_gesperrte_Dateiart_bleibt_draussen(string name) =>
        Assert.NotNull(TicketRegeln.AnhangAusschluss(name, 1000, 0, 0));

    [Fact]
    public void Anhang_Grenzen()
    {
        Assert.NotNull(TicketRegeln.AnhangAusschluss("leer.pdf", 0, 0, 0));
        Assert.NotNull(TicketRegeln.AnhangAusschluss("gross.pdf", TicketRegeln.MaxAnhangBytes + 1, 0, 0));
        Assert.NotNull(TicketRegeln.AnhangAusschluss("noch.pdf", 5_000_000, TicketRegeln.MaxAnhaengeBytes - 1_000_000, 3));
        Assert.NotNull(TicketRegeln.AnhangAusschluss("viele.pdf", 1000, 0, TicketRegeln.MaxAnhaenge));
    }

    [Fact]
    public void BildTyp_nur_Pixelbilder()
    {
        Assert.Equal("image/png", TicketRegeln.BildTyp("Foto.PNG"));
        Assert.Equal("image/jpeg", TicketRegeln.BildTyp("a.jpeg"));
        Assert.Null(TicketRegeln.BildTyp("bild.svg"));
        Assert.Null(TicketRegeln.BildTyp("ohne-endung"));
    }

    [Fact]
    public void BilderEinbetten_ersetzt_nur_bekannte_Bilder()
    {
        var html = "<p><img src=\"cid:bild1@x\" alt=\"a\"><img src='cid:fremd@x'><img src=\"https://tracker.example/p.gif\"></p>";
        var neu = TicketRegeln.BilderEinbetten(html, cid => cid == "bild1@x" ? "data:image/png;base64,AAAA" : null);
        Assert.Contains("src=\"data:image/png;base64,AAAA\"", neu);
        Assert.Contains("src='cid:fremd@x'", neu);
        Assert.Contains("https://tracker.example/p.gif", neu);
    }

    // --- Antwort -----------------------------------------------------------------------

    [Fact]
    public void Signatur_Name_des_Mitarbeiters_dann_Support_Angaben()
    {
        var signatur = TicketRegeln.Signatur("Max <Muster>", "ID.prove Support<br>Tel. 123");
        Assert.StartsWith("Max &lt;Muster&gt;<br>", signatur);
        Assert.EndsWith("ID.prove Support<br>Tel. 123", signatur);
        Assert.Equal("Max Muster", TicketRegeln.Signatur(" Max Muster ", null));
    }

    [Fact]
    public void SignaturAufraeumen_behaelt_das_Aussehen_und_wirft_den_Ballast_weg()
    {
        var odoo = "<p class=\"o_default\" data-oe-id=\"7\" style=\"margin:0\"><span class=\"x\">ID.prove</span> <span data-a=\"1\" style=\"color:#06c\">Support</span></p>\n" +
                   "   <p><span></span></p><p id=\"z\"><a class=\"btn\" href=\"https://idprove.de\">idprove.de</a><img src=\"/web/image/1\" class=\"logo\"><o:p></o:p></p>";
        var sauber = TicketRegeln.SignaturAufraeumen(odoo);
        // Aus Absätzen werden Zeilen: Die Signatur steht unter dem Namen des Mitarbeiters im selben Absatz
        Assert.Equal("ID.prove <span style=\"color:#06c\">Support</span><br>\n<a href=\"https://idprove.de\">idprove.de</a>", sauber);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<p><br></p>")]
    [InlineData("<div class=\"a\"><span> </span><img src=\"x.png\"></div>")]
    public void SignaturAufraeumen_ohne_Text_ist_leer(string? html) =>
        Assert.Equal("", TicketRegeln.SignaturAufraeumen(html));

    [Fact]
    public void SignaturAufraeumen_laesst_schlichten_Text_wie_er_ist() =>
        Assert.Equal("ID.prove Support<br>Tel. 0123 <b>456</b>", TicketRegeln.SignaturAufraeumen("ID.prove Support<br>Tel. 0123 <b>456</b>"));

    [Fact]
    public void LeereAntwort_hat_Anrede_Gruss_und_Signatur()
    {
        var html = TicketRegeln.LeereAntwort("Sehr geehrte Frau Beispiel", "Max Muster");
        var text = TicketRegeln.TextAusHtml(html);
        Assert.StartsWith("Sehr geehrte Frau Beispiel,", text);
        Assert.Contains("Mit freundlichen Grüßen", text);
        Assert.EndsWith("Max Muster", text);
    }

    [Fact]
    public void TextAusHtml_behaelt_Absaetze_und_wirft_Unsichtbares_weg()
    {
        var text = TicketRegeln.TextAusHtml(
            "<style>p{color:red}</style><p>Hallo&nbsp;Frau M&uuml;ller,</p>\r\n<p>erste Zeile<br>zweite   Zeile</p><div>Gru&szlig;</div>");
        Assert.Equal("Hallo Frau Müller,\n\nerste Zeile\nzweite Zeile\n\nGruß", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<p><br></p>")]
    [InlineData("<div>&nbsp; </div>")]
    [InlineData(null)]
    public void TextAusHtml_leere_Antwort_ist_leer(string? html) =>
        Assert.Equal("", TicketRegeln.TextAusHtml(html));

    [Fact]
    public void Zitat_nennt_Absender_und_Zeit_und_entschaerft_reinen_Text()
    {
        var zitat = TicketRegeln.Zitat(new DateTime(2026, 12, 9, 14, 5, 0), "Erika <Chefin>", "erika@firma.de", null, "Zeile 1\n<script>x</script>");
        Assert.Contains("Am 09.12.2026 um 14:05 schrieb Erika &lt;Chefin&gt; &lt;erika@firma.de&gt;:", zitat);
        Assert.Contains("Zeile 1<br>&lt;script&gt;", zitat);
        Assert.Contains("<blockquote", zitat);
    }

    [Fact]
    public void UmleitungsVermerk_nennt_den_eigentlichen_Empfaenger()
    {
        Assert.Contains("Testsystem", TicketRegeln.UmleitungsVermerk("kunde@firma.de", testsystem: true));
        Assert.Contains("Probebetrieb", TicketRegeln.UmleitungsVermerk("kunde@firma.de", testsystem: false));
        Assert.Contains("kunde@firma.de", TicketRegeln.UmleitungsVermerk("kunde@firma.de", true));
    }

    // --- Postfach ----------------------------------------------------------------------

    [Theory]
    [InlineData(993, true)]
    [InlineData(465, true)]
    [InlineData(587, false)]
    [InlineData(143, false)]
    public void Verschluesselung_nach_Port(int port, bool sofort) =>
        Assert.Equal(sofort, TicketRegeln.TlsSofort(port));

    [Fact]
    public void Postfach_vollstaendig_oder_ganz_leer_ist_in_Ordnung()
    {
        Assert.Null(TicketRegeln.PostfachFehler("imap.ionos.de", 993, "smtp.ionos.de", 587, "test-support@idprove.de", "test-support@idprove.de"));
        Assert.Null(TicketRegeln.PostfachFehler("", 993, "", 587, "", ""));
    }

    [Fact]
    public void Postfach_unvollstaendig_oder_falsch_wird_abgelehnt()
    {
        Assert.NotNull(TicketRegeln.PostfachFehler("imap.ionos.de", 993, "", 587, "u", "a@b.de"));
        Assert.NotNull(TicketRegeln.PostfachFehler("imap ionos de", 993, "smtp.ionos.de", 587, "u", "a@b.de"));
        Assert.NotNull(TicketRegeln.PostfachFehler("imap.ionos.de", 0, "smtp.ionos.de", 587, "u", "a@b.de"));
        Assert.NotNull(TicketRegeln.PostfachFehler("imap.ionos.de", 993, "smtp.ionos.de", 70000, "u", "a@b.de"));
        Assert.NotNull(TicketRegeln.PostfachFehler("imap.ionos.de", 993, "smtp.ionos.de", 587, "", "a@b.de"));
        Assert.NotNull(TicketRegeln.PostfachFehler("imap.ionos.de", 993, "smtp.ionos.de", 587, "u", "keine-adresse"));
    }

    [Theory]
    [InlineData("Ja", true)]
    [InlineData(" ja ", true)]
    [InlineData("Nein", false)]
    [InlineData("true", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Nur_ein_ausdrueckliches_Ja_gilt(string? wert, bool erwartet) =>
        Assert.Equal(erwartet, TicketRegeln.Ja(wert));
}
