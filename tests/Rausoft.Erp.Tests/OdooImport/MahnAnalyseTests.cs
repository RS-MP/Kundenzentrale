using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

public class MahnAnalyseTests
{
    [Theory]
    [InlineData("followup_status", "Follow-up Status", true)]
    [InlineData("x_studio_stufe", "Mahnstufe", true)]
    [InlineData("last_followup_date", "Letzte Zahlungserinnerung", true)]
    [InlineData("email", "E-Mail", false)]
    [InlineData("invoice_date_due", "Fälligkeit", false)]
    public void Mahnfelder_werden_am_Namen_oder_an_der_Bezeichnung_erkannt(string name, string bezeichnung, bool erwartet)
    {
        Assert.Equal(erwartet, MahnAnalyse.IstMahnFeld(name, bezeichnung));
    }

    /// <summary>
    /// Das Werkzeug läuft gegen ein Odoo, dessen Felder niemand vorher kennt: fehlende Modelle,
    /// nicht zählbare Felder und fehlende Rechte dürfen den Bericht nicht abbrechen.
    /// </summary>
    [Fact]
    public async Task Bericht_laeuft_durch_auch_wenn_Modelle_fehlen_und_nichts_zaehlbar_ist()
    {
        var odoo = new NachgestelltesOdoo();
        odoo.Schema["res.partner"]["x_studio_mahnstufe"] = new("char");
        var ausgabe = new StringWriter();

        await new MahnAnalyse(odoo, ausgabe).AusfuehrenAsync();

        var bericht = ausgabe.ToString();
        Assert.Contains("res.partner: 1 Mahnfeld(er)", bericht);
        Assert.Contains("x_studio_mahnstufe", bericht);
        Assert.Contains("gefüllt bei: nicht zählbar", bericht);
        Assert.Contains("account.move: nicht lesbar", bericht);
        Assert.Contains("Ergebnis: Mahnfelder vorhanden", bericht);
        // nur gelesen
        Assert.DoesNotContain(odoo.Aufrufe, a => a.EndsWith(".create") || a.EndsWith(".write"));
    }

    [Fact]
    public async Task Ohne_Mahnfeld_sagt_der_Bericht_das_deutlich()
    {
        var ausgabe = new StringWriter();

        await new MahnAnalyse(new NachgestelltesOdoo(), ausgabe).AusfuehrenAsync();

        Assert.Contains("res.partner: kein Mahnfeld", ausgabe.ToString());
        Assert.Contains("Ergebnis: Kein Mahnfeld gefunden", ausgabe.ToString());
    }
}
