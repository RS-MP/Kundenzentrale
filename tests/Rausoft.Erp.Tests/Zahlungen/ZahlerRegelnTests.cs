using Rausoft.Erp.Domain.Zahlungen;

namespace Rausoft.Erp.Tests.Zahlungen;

/// <summary>
/// „Diesen Zahler immer ausblenden“ — für Zahler, die nie eine Rechnung bezahlen (Krankenkasse,
/// Finanzamt). Die Regel darf keinen Kunden treffen. Erfundene Namen.
/// </summary>
public class ZahlerRegelnTests
{
    [Theory]
    [InlineData("Musterkasse Nord", "MUSTERKASSE NORD")]
    [InlineData("Musterkasse  Nord", "musterkasse-nord")]
    [InlineData("Musterkasse Nord e.V.", "MUSTERKASSE NORD E V")]
    public void DerselbeZahlerInAndererSchreibweiseDerBank(string a, string b) =>
        Assert.Equal(ZahlerRegeln.Schluessel(a), ZahlerRegeln.Schluessel(b));

    [Fact]
    public void VerschiedeneZahlerBleibenVerschieden() =>
        Assert.NotEqual(ZahlerRegeln.Schluessel("Musterkasse Nord"), ZahlerRegeln.Schluessel("Musterkasse Süd"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" - ")]
    [InlineData("AB")]
    public void OhneNamenGibtEsKeineRegel(string? zahler) =>
        Assert.Contains("keinen Zahler", ZahlerRegeln.AnlegenFehler(zahler, 0));

    [Fact]
    public void EinKundeWirdNiePauschalAusgeblendet()
    {
        // Wer schon eine Rechnung bezahlt hat, ist ein Kunde — seine Eingänge dürfen nicht verschwinden
        var fehler = ZahlerRegeln.AnlegenFehler("Muster GmbH", 2);

        Assert.Contains("das ist ein Kunde", fehler);
        Assert.Null(ZahlerRegeln.AnlegenFehler("Musterkasse Nord", 0));
    }
}
