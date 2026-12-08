using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// Odoo-Import: eigener Kunde oder Unterkontakt, und wer eine in Odoo doppelt vergebene
/// Kundennummer ohne Anhang bekommt. Alle Namen und Nummern sind erfunden.
/// </summary>
public class OdooKundenRegelnTests
{
    [Theory]
    [InlineData(null, "4711", null, false)]     // eigenständige Firma
    [InlineData(null, null, null, false)]       // eigenständig, noch ohne Nummer
    [InlineData(9001, "4711", "4711", true)]    // Rechnungsadresse mit der Nummer des Kunden
    [InlineData(9001, " 4711 ", "4711", true)]
    [InlineData(9001, null, "4711", true)]      // Unterkontakt ohne Nummer
    [InlineData(9001, "", "4711", true)]
    [InlineData(9001, null, null, true)]
    [InlineData(9001, "4712", "4711", false)]   // Tochterfirma mit eigener Nummer
    [InlineData(9001, "4712", null, false)]     // eigene Nummer, Firma darüber hat keine
    public void UnterkontaktIstWasUnterEinerFirmaHaengtUndKeineEigeneNummerFuehrt(
        int? elternId, string? kundenNr, string? kundenNrEltern, bool erwartet) =>
        Assert.Equal(erwartet, OdooKundenRegeln.IstUnterkontakt(elternId, kundenNr, kundenNrEltern));

    [Fact]
    public void Inhaber_AktiveFirmaGehtVorArchivierter()
    {
        // Die archivierte Firma trägt die Nummer schon — trotzdem bekommt sie die aktive
        var inhaber = OdooKundenRegeln.Inhaber(
        [
            new OdooNummernTraeger(11, Aktiv: false, HaeltNummer: true),
            new OdooNummernTraeger(5870, Aktiv: true, HaeltNummer: false),
        ]);

        Assert.Equal(5870, inhaber);
    }

    [Fact]
    public void Inhaber_BeiZweiAktivenBleibtEsBeiDem_DerDieNummerSchonTraegt()
    {
        var inhaber = OdooKundenRegeln.Inhaber(
        [
            new OdooNummernTraeger(100, Aktiv: true, HaeltNummer: false),
            new OdooNummernTraeger(200, Aktiv: true, HaeltNummer: true),
        ]);

        Assert.Equal(200, inhaber);
    }

    [Fact]
    public void Inhaber_OhneVorbesitzGewinntDerAeltereOdooKontakt()
    {
        var traeger = new[]
        {
            new OdooNummernTraeger(300, Aktiv: true, HaeltNummer: false),
            new OdooNummernTraeger(200, Aktiv: true, HaeltNummer: false),
        };

        Assert.Equal(200, OdooKundenRegeln.Inhaber(traeger));
    }

    [Fact]
    public void Inhaber_SindAlleArchiviert_BleibtEsBeimBisherigen()
    {
        var inhaber = OdooKundenRegeln.Inhaber(
        [
            new OdooNummernTraeger(100, Aktiv: false, HaeltNummer: false),
            new OdooNummernTraeger(200, Aktiv: false, HaeltNummer: true),
        ]);

        Assert.Equal(200, inhaber);
    }

    [Fact]
    public void Inhaber_EineFirmaAllein_IstDerInhaber() =>
        Assert.Equal(7, OdooKundenRegeln.Inhaber([new OdooNummernTraeger(7, Aktiv: false, HaeltNummer: false)]));

    [Fact]
    public void Notiz_NenntArtUndKunden_UndWirdWiedererkannt()
    {
        var notiz = OdooKundenRegeln.NotizText("invoice", "4711", "Beispiel GmbH", new DateOnly(2026, 12, 8));

        Assert.Equal("Kein eigener Kunde: in Odoo Rechnungsadresse von 4711 Beispiel GmbH. " +
                     "Vom Odoo-Import am 08.12.2026 ins Archiv gelegt.", notiz);
        Assert.True(OdooKundenRegeln.IstAufgeraeumt(new DateTime(2026, 12, 8), notiz));
        // Wieder aus dem Archiv geholt: gilt nicht mehr als aufgeräumt — der Import lässt ihn dann in Ruhe
        Assert.False(OdooKundenRegeln.IstAufgeraeumt(null, notiz));
        Assert.False(OdooKundenRegeln.IstAufgeraeumt(new DateTime(2026, 12, 8), "Einmalkauf 2024"));
        Assert.False(OdooKundenRegeln.IstAufgeraeumt(new DateTime(2026, 12, 8), null));
    }

    [Theory]
    [InlineData("invoice", "Rechnungsadresse")]
    [InlineData("delivery", "Lieferadresse")]
    [InlineData("contact", "Ansprechpartner")]
    [InlineData("other", "weitere Adresse")]
    [InlineData(null, "weitere Adresse")]
    public void ArtText_NenntDieAdressartAufDeutsch(string? typ, string erwartet) =>
        Assert.Equal(erwartet, OdooKundenRegeln.ArtText(typ));

    [Fact]
    public void DoppeltHinweis_NenntDieAndereFirma_UndDassDerAnhangKeineNummerIst()
    {
        var (kurz, lang) = OdooKundenRegeln.DoppeltHinweis("4711", "Beispiel Alt GmbH", andereInaktiv: true);

        Assert.Equal("in Odoo doppelt vergeben (auch bei Beispiel Alt GmbH, dort archiviert)", kurz);
        Assert.Contains("keine zweite Kundennummer", lang);
        Assert.Contains("4711", lang);

        Assert.Equal("in Odoo doppelt vergeben (auch bei Beispiel Neu GmbH)",
            OdooKundenRegeln.DoppeltHinweis("4711", "Beispiel Neu GmbH", andereInaktiv: false).Kurz);
        Assert.Equal("in Odoo doppelt vergeben", OdooKundenRegeln.DoppeltHinweis("4711", null, false).Kurz);
    }
}
