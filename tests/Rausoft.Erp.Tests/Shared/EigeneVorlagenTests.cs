using System.Text.Json;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.Shared;

/// <summary>
/// „Nur eigene Vorlagen“ und „Floskeln werden Variablen“ (MP 02.12.2026): welche Odoo-Vorlage
/// Textbaustein wird, und wie Anrede, Schluss und Handmarken beim Umsetzen behandelt werden.
/// Die Vorlagen sind den eigenen Odoo-Vorlagen im Aufbau nachgebildet, die Texte erfunden.
/// </summary>
public class EigeneVorlagenTests
{
    // --- Regel „eigene Vorlage“ --------------------------------------------------------------

    private const int OdooBot = 901;
    private const int Mensch = 17;

    [Theory]
    [InlineData(null, Mensch, VorlagenHerkunft.Eigen, true)]                 // bei uns angelegt, keine Kennung
    [InlineData("__export__", Mensch, VorlagenHerkunft.Eigen, true)]         // angelegt, später exportiert
    [InlineData("studio_customization", OdooBot, VorlagenHerkunft.Eigen, true)]
    [InlineData("sale", Mensch, VorlagenHerkunft.Angepasst, true)]           // „Verkauf: Angebot senden“, umgeschrieben
    [InlineData("calendar", OdooBot, VorlagenHerkunft.System, false)]        // nie angefasst
    [InlineData("auth_totp_mail", OdooBot, VorlagenHerkunft.System, false)]
    public void NurWasWirAngelegtOderGeaendertHabenBleibt(string? modul, int geaendertVon, VorlagenHerkunft erwartet, bool bleibt)
    {
        var urteil = VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(true, modul, geaendertVon, "Erika Beispiel", OdooBot));

        Assert.Equal(erwartet, urteil.Herkunft);
        Assert.Equal(bleibt, urteil.Bleibt);
        Assert.NotEmpty(urteil.Grund);
    }

    [Fact]
    public void ImZweifelBleibtDieVorlage()
    {
        // Odoo gibt die Herkunft nicht heraus, der Systembenutzer ist nicht zu finden, oder die letzte Änderung fehlt
        Assert.True(VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(false, null, null, null, null)).Bleibt);
        Assert.Equal(VorlagenHerkunft.Unbekannt, VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(true, "sale", Mensch, "x", null)).Herkunft);
        Assert.Equal(VorlagenHerkunft.Unbekannt, VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(true, "sale", null, null, OdooBot)).Herkunft);
    }

    [Fact]
    public void BegruendungNenntModulUndWerZuletztGeaendertHat()
    {
        Assert.Equal("Odoo-Vorlage (Modul sale), zuletzt geändert von Erika Beispiel",
            VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(true, "sale", Mensch, "Erika Beispiel", OdooBot)).Grund);
        Assert.Equal("Odoo-Vorlage (Modul calendar), unverändert",
            VorlagenHerkunftRegel.Bestimmen(new OdooVorlagenHerkunft(true, "calendar", OdooBot, "OdooBot", OdooBot)).Grund);
    }

    [Fact]
    public void EinAusgeliefertesModulZaehltVorDerExportKennung()
    {
        Assert.Equal("sale", VorlagenHerkunftRegel.MassgeblichesModul(["__export__", "sale"]));
        Assert.Null(VorlagenHerkunftRegel.MassgeblichesModul(["__export__", null, " "]));
        Assert.Null(VorlagenHerkunftRegel.MassgeblichesModul([]));
    }

    // --- Odoo-Leser ----------------------------------------------------------------------------

    private sealed class Attrappe(Func<string, object[], object?> antwort) : IOdooAufruf
    {
        public Task<JsonElement> AusfuehrenAsync(string modell, string methode, object[] args, Dictionary<string, object>? kwargs = null) =>
            Task.FromResult(JsonSerializer.SerializeToElement(antwort(modell, args)));
    }

    private static Dictionary<string, object> Vorlage(int id, string name, int geaendertVon, string geaendertVonName) => new()
    {
        ["id"] = id, ["name"] = name, ["subject"] = "Betreff", ["body_html"] = "<p>Text</p>", ["model"] = "sale.order",
        ["write_date"] = "2026-11-20 10:00:00", ["write_uid"] = new object[] { geaendertVon, geaendertVonName }, ["attachment_ids"] = Array.Empty<int>(),
    };

    [Fact]
    public async Task HerkunftKommtAusKennungUndLetzterAenderung()
    {
        var odoo = new Attrappe((modell, args) => modell switch
        {
            "mail.template" => new object[]
            {
                Vorlage(1, "Eigene Vorlage", Mensch, "Erika Beispiel"),
                Vorlage(2, "Verkauf: Angebot senden", Mensch, "Erika Beispiel"),
                Vorlage(3, "Termineinladung", OdooBot, "OdooBot"),
            },
            // Der Systembenutzer wird über seine Kennung base.user_root gesucht, nicht über eine feste Nummer
            "ir.model.data" when JsonSerializer.Serialize(args).Contains("user_root") => new object[]
            {
                new Dictionary<string, object> { ["id"] = 5, ["res_id"] = OdooBot },
            },
            "ir.model.data" => new object[]
            {
                new Dictionary<string, object> { ["id"] = 10, ["module"] = "sale", ["name"] = "email_template_edi_sale", ["res_id"] = 2 },
                new Dictionary<string, object> { ["id"] = 11, ["module"] = "calendar", ["name"] = "calendar_template_meeting_invitation", ["res_id"] = 3 },
            },
            _ => throw new InvalidOperationException(modell),
        });

        var gelesen = await MailVorlagenLeser.LadenAsync(odoo);

        Assert.True(gelesen.HerkunftLesbar);
        Assert.Equal([VorlagenHerkunft.Eigen, VorlagenHerkunft.Angepasst, VorlagenHerkunft.System],
            gelesen.Vorlagen.Select(v => VorlagenHerkunftRegel.Bestimmen(v.Herkunft).Herkunft));
    }

    [Fact]
    public async Task OhneLeserechtAufDieKennungenBleibtAllesStehen()
    {
        var odoo = new Attrappe((modell, _) => modell == "mail.template"
            ? new object[] { Vorlage(3, "Termineinladung", OdooBot, "OdooBot") }
            : throw new OdooFehlerException("odoo.exceptions.AccessError", "geheim"));

        var gelesen = await MailVorlagenLeser.LadenAsync(odoo);

        Assert.False(gelesen.HerkunftLesbar);
        Assert.True(VorlagenHerkunftRegel.Bestimmen(Assert.Single(gelesen.Vorlagen).Herkunft).Bleibt);
    }

    // --- Anrede ------------------------------------------------------------------------------

    private const string Schluss = """
        <p style="margin:0;">Mit freundlichen Grüßen</p>
        <t t-if="user.signature"><t t-out="user.signature"/></t>
        <t t-else=""><p style="margin:0;"><t t-out="user.name"/></p></t>
        """;

    [Fact]
    public void AnredeZweigeWerdenZurBriefanredeOhneNacharbeit()
    {
        var html = """
            <div style="margin:0">
            <t t-set="empfaenger" t-value="object.partner_id"/>
            <t t-set="anrede_id" t-value="empfaenger.x_studio_anrede.id"/>
            <t t-set="nachname" t-value="empfaenger.x_studio_nachname"/>
            <p style="margin:0 0 14px 0;">
            <t t-if="not empfaenger.is_company and anrede_id == 1">Sehr geehrter Herr <t t-out="nachname"/>,</t>
            <t t-elif="not empfaenger.is_company and anrede_id == 2">Sehr geehrte Frau <t t-out="nachname"/>,</t>
            <t t-else="">Sehr geehrte Damen und Herren,</t>
            </p>
            <p>vielen Dank für Ihr Interesse an unserer Checkliste.</p>
            """ + Schluss + "</div>";

        var v = OdooMailvorlage.Umsetzen("Ihre Checkliste", html);

        Assert.Contains("<p style=\"margin:0 0 14px 0;\">\n{{Briefanrede}},\n</p>", v.Html);
        Assert.DoesNotContain("Sehr geehrte", v.Html);
        Assert.DoesNotContain("Odoo:", v.Html);
        // Odoos „Signatur, sonst Name“: Die Signatur bleibt, der Name darunter entfällt
        Assert.Contains("{{Mitarbeiter.Signatur}}", v.Html);
        Assert.DoesNotContain("{{Mitarbeiter.Name}}", v.Html);
        Assert.Empty(v.Hinweise);
    }

    [Fact]
    public void VerschachtelteZweigeMitGutenTagUndHalloWerdenEineBriefanrede()
    {
        var html = """
            <t t-set="firma" t-value="object.partner_id.commercial_partner_id"/>
            <t t-if="firma.x_studio_hauptansprechpartner"><t t-set="empfaenger" t-value="firma.x_studio_hauptansprechpartner"/></t>
            <t t-else=""><t t-set="empfaenger" t-value="object.partner_id"/></t>
            <t t-if="empfaenger.x_studio_anrede"><t t-set="titel" t-value="empfaenger.x_studio_anrede.name"/></t>
            <p>
                <t t-if="empfaenger.is_company">
                    Sehr geehrte Damen und Herren,
                </t>
                <t t-else="">
                    <t t-if="titel == 'Herr'">
                        Sehr geehrter Herr <t t-out="empfaenger.name"/>,
                    </t>
                    <t t-elif="titel == 'Frau'">
                        Sehr geehrte Frau <t t-out="empfaenger.name"/>,
                    </t>
                    <t t-elif="empfaenger.name">
                        Guten Tag <t t-out="empfaenger.name"/>,
                    </t>
                    <t t-else="">
                        Hallo <t t-out="empfaenger.name or 'Madam/Sir'"/>,
                    </t>
                </t>
            </p>
            <p>Ihr Ticket wurde geschlossen.</p>
            """;

        var v = OdooMailvorlage.Umsetzen("Ticket", html);

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(v.Html, "Briefanrede"));
        Assert.Contains("{{Briefanrede}},", v.Html);
        Assert.DoesNotContain("Sehr geehrte", v.Html);
        Assert.DoesNotContain("Guten Tag", v.Html);
        Assert.DoesNotContain("Hallo", v.Html);
        Assert.Empty(v.Hinweise);
    }

    [Fact]
    public void FestGetippteAnredeWirdZurBriefanredeSamtHervorhebung()
    {
        var v = OdooMailvorlage.Umsetzen("Zugang",
            "<p><span style=\"background-color:#FFF3CD;\">Sehr geehrte Frau / sehr geehrter Herr [Nachname]</span>,</p><p>Ihr Zugang ist eingerichtet.</p>");

        Assert.Equal("<p>{{Briefanrede}},</p><p>Ihr Zugang ist eingerichtet.</p>", v.Html);
        Assert.Empty(v.Hinweise);
    }

    [Theory]
    [InlineData("<p>Sehr geehrte Damen und Herren,</p><p>anbei die Gutschrift.</p>")]   // bewusst so geschrieben
    [InlineData("<p>Hallo zusammen,</p>")]
    public void EineEinzelneAnredeBleibtWieGeschrieben(string html) =>
        Assert.Equal(html, OdooMailvorlage.Umsetzen("x", html).Html);

    // --- Schluss, Handmarken, eigene Hilfsvariablen ---------------------------------------------

    [Fact]
    public void NameAmAbsatzMitBedingungEntfaelltEbenfalls()
    {
        var v = OdooMailvorlage.Umsetzen("x",
            "<p>Gruß</p>\n<t t-if=\"not is_html_empty(user.signature)\"><t t-out=\"user.signature\"/></t>\n<p t-else=\"\" style=\"margin:0\"><t t-out=\"user.name\"/></p>");

        Assert.Equal("<p>Gruß</p>\n{{Mitarbeiter.Signatur}}", v.Html);
        Assert.Empty(v.Hinweise);
    }

    [Fact]
    public void FesterTextNachDerSignaturBleibtUndWirdGemeldet()
    {
        var v = OdooMailvorlage.Umsetzen("x",
            "<t t-if=\"not is_html_empty(object.invoice_user_id.signature)\"><t t-out=\"object.invoice_user_id.signature\"/></t>" +
            "<t t-else=\"\"><p>Muster GmbH – Buchhaltung</p></t>");

        Assert.Equal("{{Mitarbeiter.Signatur}}<p>Muster GmbH – Buchhaltung</p>", v.Html);
        Assert.Equal(["Bedingung entfernt — der Abschnitt steht jetzt immer im Text: sonst"], v.Hinweise);
    }

    [Fact]
    public void NameOhneVorangehendeSignaturBleibt()
    {
        var v = OdooMailvorlage.Umsetzen("x", "<t t-if=\"object.user_id\"><p>Text</p></t><t t-else=\"\"><t t-out=\"user.name\"/></t>");

        Assert.Contains("{{Mitarbeiter.Name}}", v.Html);
    }

    [Fact]
    public void HandmarkenWerdenOffenePlatzhalterUndDieMailAdresseDesEmpfaengersBekannt()
    {
        var html = """
            <t t-set="empfaenger" t-value="object.partner_id"/>
            <table><tr><td>Benutzername:</td><td><t t-out="empfaenger.email or ''"/></td></tr>
            <tr><td>Passwort:</td><td><span style="background:#FFF3CD">[Keeper-Einmal-Link einfügen]</span></td></tr></table>
            <p>Liste [1] und <a href="https://example.org/?a[Wert]=1">Verweis</a></p>
            """;

        var v = OdooMailvorlage.Umsetzen("x", html);

        Assert.Contains("<td>{{Kunde.Email}}</td>", v.Html);
        Assert.Contains(">{{Keeper-Einmal-Link einfügen}}</span>", v.Html);
        // Was keine Marke ist, bleibt: Zahlen in Klammern und alles innerhalb von Tags
        Assert.Contains("Liste [1]", v.Html);
        Assert.Contains("a[Wert]=1", v.Html);
        Assert.Empty(v.Hinweise);
        // Als offener Platzhalter hält die Marke das Senden auf
        Assert.Contains("Keeper-Einmal-Link einfügen", MailRegeln.Offene(v.Html));
    }

    [Fact]
    public void HilfsvariableBleibtGemeldetSolangeSichEtwasAufSieBezieht()
    {
        var html = """
            <t t-set="zahlungsziel" t-value="object.invoice_date_due"/>
            <t t-set="unbenutzt" t-value="1"/>
            <p>Bitte zahlen Sie bis <t t-out="format_date(zahlungsziel)"/>.</p>
            """;

        var v = OdooMailvorlage.Umsetzen("x", html);

        Assert.Contains("{{Odoo: format_date(zahlungsziel)}}", v.Html);
        Assert.Equal(2, v.Hinweise.Count);
        Assert.Contains(v.Hinweise, h => h == "Odoo-Anweisung entfernt: zahlungsziel");
        Assert.Contains(v.Hinweise, h => h.StartsWith("Unbekannter Platzhalter") && h.Contains("zahlungsziel"));
    }

    [Fact]
    public void BedingungOhneSichtbarenInhaltBrauchtKeinenHinweisMitInhaltSchon()
    {
        var v = OdooMailvorlage.Umsetzen("x",
            "<t t-if=\"object.team_id\"><t t-set=\"team\" t-value=\"object.team_id.name\"/></t>" +
            "<div t-if=\"object.access_token\"><a href=\"#\">Ticket schließen</a></div>");

        Assert.Equal("<div><a href=\"#\">Ticket schließen</a></div>", v.Html);
        Assert.Equal(["Bedingung entfernt — der Abschnitt steht jetzt immer im Text: object.access_token"], v.Hinweise);
    }
}
