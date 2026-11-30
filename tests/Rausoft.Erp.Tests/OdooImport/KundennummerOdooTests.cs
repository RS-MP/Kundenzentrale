using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

/// <summary>
/// Kundennummer am Odoo-Kontakt eintragen — gegen ein nachgestelltes Odoo mit erfundenen
/// Daten. Entscheidend: Geschrieben wird nur in ein leeres Feld und nur an den richtigen Kontakt.
/// </summary>
public class KundennummerOdooTests
{
    private const int Partner = 4100;

    private static NachgestelltesOdoo Odoo(string feldTyp = "char", object? nummer = null, string name = "Beispiel Logistik GmbH")
    {
        var odoo = new NachgestelltesOdoo();
        odoo.Schema["res.partner"][Kundennummern.OdooFeld] = new(feldTyp);
        odoo.Neu("res.partner", Partner, new() { ["name"] = name, ["is_company"] = true, [Kundennummern.OdooFeld] = nummer });
        return odoo;
    }

    [Fact]
    public async Task LeeresFeldWirdBeschrieben()
    {
        var odoo = Odoo();

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: false);

        Assert.Equal(KundennummerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        Assert.Equal("30001", odoo.Satz("res.partner", Partner)[Kundennummern.OdooFeld]);
        Assert.Equal(1, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task ZahlfeldBekommtEineZahl()
    {
        var odoo = Odoo(feldTyp: "integer");

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: false);

        Assert.Equal(KundennummerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        Assert.Equal(30001, odoo.Satz("res.partner", Partner)[Kundennummern.OdooFeld]);
        Assert.Equal("30001", (await KundennummerOdoo.LesenAsync(odoo, Partner)).Nummer);
    }

    [Fact]
    public async Task VorhandeneNummerWirdNieUeberschrieben()
    {
        var odoo = Odoo(nummer: "29990");

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: false);

        Assert.Equal(KundennummerSchreibAusgang.AndereNummer, ergebnis.Ausgang);
        Assert.Equal("29990", ergebnis.VorhandeneNummer);
        Assert.Equal("29990", odoo.Satz("res.partner", Partner)[Kundennummern.OdooFeld]);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task GleicheNummerIstErledigtOhneZuSchreiben()
    {
        var odoo = Odoo(nummer: "30001");

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: false);

        Assert.Equal(KundennummerSchreibAusgang.SchonEingetragen, ergebnis.Ausgang);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task UnbekannterKontaktWirdGemeldet()
    {
        var odoo = Odoo();

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, 99999, "30001", "Beispiel Logistik GmbH", namePruefen: false);

        Assert.Equal(KundennummerSchreibAusgang.KontaktFehlt, ergebnis.Ausgang);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task TestdatenbankMitAnderemKontaktUnterDerNummerBleibtUnberuehrt()
    {
        // Die Testdatenbank ist eine ältere Kopie: Unter derselben Nummer steht dort eine andere Firma
        var odoo = Odoo(name: "Ganz Andere Firma AG");

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: true);

        Assert.Equal(KundennummerSchreibAusgang.AndererKontakt, ergebnis.Ausgang);
        Assert.Null(odoo.Satz("res.partner", Partner)[Kundennummern.OdooFeld]);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task NamensvergleichIstUnempfindlichGegenGrossschreibungUndLeerzeichen()
    {
        var odoo = Odoo(name: "Beispiel  Logistik gmbh ");

        var ergebnis = await KundennummerOdoo.EintragenAsync(odoo, Partner, "30001", "Beispiel Logistik GmbH", namePruefen: true);

        Assert.Equal(KundennummerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
    }

    [Fact]
    public async Task FehlendesOderGesperrtesFeldWirdGemeldet()
    {
        var ohneFeld = new NachgestelltesOdoo();
        ohneFeld.Neu("res.partner", Partner, new() { ["name"] = "Beispiel Logistik GmbH" });
        var gesperrt = Odoo();
        gesperrt.Schema["res.partner"][Kundennummern.OdooFeld] = new("char", NurLesen: true);

        Assert.Equal(KundennummerSchreibAusgang.FeldFehlt,
            (await KundennummerOdoo.EintragenAsync(ohneFeld, Partner, "30001", "Beispiel Logistik GmbH", false)).Ausgang);
        Assert.Equal(KundennummerSchreibAusgang.FeldFehlt,
            (await KundennummerOdoo.EintragenAsync(gesperrt, Partner, "30001", "Beispiel Logistik GmbH", false)).Ausgang);
        Assert.Equal(0, gesperrt.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task LesenLiefertLeerFuerKontaktOhneNummer()
    {
        var odoo = Odoo();

        var stand = await KundennummerOdoo.LesenAsync(odoo, Partner);

        Assert.True(stand.Gefunden);
        Assert.Equal("Beispiel Logistik GmbH", stand.Name);
        Assert.Null(stand.Nummer);
        Assert.False((await KundennummerOdoo.LesenAsync(odoo, 99999)).Gefunden);
    }
}
