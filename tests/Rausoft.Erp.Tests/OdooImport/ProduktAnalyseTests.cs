using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

public class ProduktAnalyseTests
{
    [Theory]
    [InlineData(2, 1, 9, ProduktLage.Laufend)]
    [InlineData(0, 1, 9, ProduktLage.NurAngebot)]
    [InlineData(0, 0, 9, ProduktLage.NurFrueher)]
    [InlineData(0, 0, 0, ProduktLage.NieVerwendet)]
    public void Lage_richtet_sich_nach_der_staerksten_Verwendung(int laufend, int angebote, int gesamt, ProduktLage erwartet)
    {
        Assert.Equal(erwartet, ProduktAnalyse.Einordnen(laufend, angebote, gesamt));
    }

    [Theory]
    [InlineData("sale", "3_progress", true)]
    [InlineData("sale", "6_churn", false)]
    [InlineData("sale", null, false)]
    [InlineData("draft", "3_progress", false)]
    public void Laufendes_Abo_ist_bestaetigt_und_in_Bearbeitung(string status, string? aboStatus, bool erwartet)
    {
        Assert.Equal(erwartet, ProduktAnalyse.IstLaufendesAbo(status, aboStatus));
    }

    [Theory]
    [InlineData("[A-1] Lizenz", "Lizenz")]
    [InlineData("Lizenz", "Lizenz")]
    [InlineData("[ohne Ende", "[ohne Ende")]
    public void Artikelnummer_vor_dem_Namen_zaehlt_nicht(string anzeigename, string erwartet)
    {
        Assert.Equal(erwartet, ProduktAnalyse.OhneNummer(anzeigename));
    }

    /// <summary>Erfundener Produktstamm: ein Produkt mit Auswahl im laufenden Abo, eines nur früher, eine Leiche.</summary>
    [Fact]
    public async Task Bericht_ordnet_Produkte_nach_Verwendung_und_nennt_keine_Preise()
    {
        var odoo = new NachgestelltesOdoo();
        odoo.Schema["product.template"] = new()
        {
            ["name"] = new("char"), ["active"] = new("boolean"), ["sale_ok"] = new("boolean"),
            ["recurring_invoice"] = new("boolean"), ["list_price"] = new("float"),
        };
        odoo.Schema["product.product"] = new()
        {
            ["name"] = new("char"), ["active"] = new("boolean"), ["product_tmpl_id"] = new("many2one", "product.template"),
        };
        odoo.Schema["product.attribute"] = new() { ["name"] = new("char") };
        odoo.Schema["product.attribute.value"] = new() { ["name"] = new("char") };
        odoo.Schema["product.template.attribute.line"] = new()
        {
            ["product_tmpl_id"] = new("many2one", "product.template"), ["attribute_id"] = new("many2one", "product.attribute"),
            ["value_ids"] = new("many2many", "product.attribute.value"),
        };
        odoo.Schema["sale.order"] = new()
        {
            ["name"] = new("char"), ["state"] = new("char"), ["subscription_state"] = new("char"), ["date_order"] = new("char"),
        };
        odoo.Schema["sale.order.line"] = new()
        {
            ["name"] = new("char"), ["order_id"] = new("many2one", "sale.order"),
            ["product_id"] = new("many2one", "product.product"), ["product_uom_qty"] = new("integer"),
            ["display_type"] = new("char"),
        };

        odoo.Neu("product.template", 1, new() { ["name"] = "Prüfpaket", ["active"] = true, ["sale_ok"] = true, ["recurring_invoice"] = true, ["list_price"] = 4711 });
        odoo.Neu("product.template", 2, new() { ["name"] = "Altlizenz", ["active"] = true, ["sale_ok"] = true });
        odoo.Neu("product.template", 3, new() { ["name"] = "Karteileiche", ["active"] = false, ["sale_ok"] = true });
        odoo.Neu("product.product", 11, new() { ["name"] = "Prüfpaket (Klein)", ["active"] = true, ["product_tmpl_id"] = 1 });
        odoo.Neu("product.product", 12, new() { ["name"] = "Prüfpaket (Groß)", ["active"] = true, ["product_tmpl_id"] = 1 });
        odoo.Neu("product.product", 21, new() { ["name"] = "Altlizenz", ["active"] = true, ["product_tmpl_id"] = 2 });
        odoo.Neu("product.product", 31, new() { ["name"] = "Karteileiche", ["active"] = false, ["product_tmpl_id"] = 3 });
        odoo.Neu("product.attribute", 1, new() { ["name"] = "Umfang" });
        odoo.Neu("product.attribute.value", 1, new() { ["name"] = "Klein" });
        odoo.Neu("product.attribute.value", 2, new() { ["name"] = "Groß" });
        odoo.Neu("product.template.attribute.line", 1, new() { ["product_tmpl_id"] = 1, ["attribute_id"] = 1, ["value_ids"] = new[] { 1, 2 } });
        odoo.Neu("sale.order", 100, new() { ["name"] = "S00100", ["state"] = "sale", ["subscription_state"] = "3_progress", ["date_order"] = "2026-05-03 10:00:00" });
        odoo.Neu("sale.order", 101, new() { ["name"] = "S00101", ["state"] = "cancel", ["date_order"] = "2021-02-01 10:00:00" });
        odoo.Neu("sale.order.line", 1, new() { ["name"] = "Prüfpaket (Klein)", ["order_id"] = 100, ["product_id"] = 11, ["product_uom_qty"] = 1 });
        odoo.Neu("sale.order.line", 2, new() { ["name"] = "Sonderabsprache", ["order_id"] = 101, ["product_id"] = 21, ["product_uom_qty"] = 3 });
        var ausgabe = new StringWriter();

        await new ProduktAnalyse(odoo, ausgabe).AusfuehrenAsync();

        var bericht = ausgabe.ToString();
        Assert.Contains("Produkte: 3 (davon archiviert 1)", bericht);
        Assert.Contains("== In laufenden Abos: 1 ==", bericht);
        Assert.Contains("Auswahl „Umfang“: Klein | Groß", bericht);
        Assert.Contains("· Prüfpaket (Groß): nie verwendet", bericht);
        Assert.Contains("== Nur in früheren Aufträgen: 1 ==", bericht);
        Assert.Contains("zuletzt 2021-02-01", bericht);
        Assert.Contains("1× mit eigenem Text statt Produktnamen", bericht);
        Assert.Contains("== In keinem Auftrag — Kandidaten für Produktleichen: 1 ==", bericht);
        Assert.Contains("ARCHIVIERT", bericht);
        // Preislisten fehlen in diesem Odoo — der Bericht läuft trotzdem durch
        Assert.Contains("Preisregeln (Preislisten): nicht lesbar", bericht);
        Assert.DoesNotContain("4711", bericht);
        Assert.DoesNotContain(odoo.Aufrufe, a => a.EndsWith(".create") || a.EndsWith(".write"));
    }
}
