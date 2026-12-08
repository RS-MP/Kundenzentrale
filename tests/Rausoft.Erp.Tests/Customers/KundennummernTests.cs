using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// Regeln der Kundennummern-Vergabe: was als vorläufig gilt, wann vergeben werden darf und
/// welche Startnummer sich eintragen lässt. Alle Nummern sind erfunden.
/// </summary>
public class KundennummernTests
{
    [Theory]
    [InlineData("61917", 61917, true)]    // Odoo-ID als Nummer
    [InlineData("O61917", 61917, true)]   // Odoo-ID kollidierte mit einer echten KundenNr
    [InlineData("o61917", 61917, true)]
    [InlineData("61917-2", 61917, true)]
    [InlineData("25771", 61917, false)]   // echte Nummer
    [InlineData("619170", 61917, false)]
    [InlineData("4711-61917", 61917, false)] // Dublette in Odoo: echte Nummer mit Anhang
    [InlineData("61917", null, false)]    // ohne Odoo-Kontakt gibt es keine vorläufige Nummer
    [InlineData("", 61917, false)]
    public void VorlaeufigIstNurDieAusDerOdooIdGebildeteNummer(string nummer, int? odooId, bool erwartet) =>
        Assert.Equal(erwartet, Kundennummern.IstVorlaeufig(nummer, odooId));

    [Theory]
    [InlineData("4711-61917", 61917, "4711")]  // Dublette in Odoo: Nummer mit angehängter Odoo-ID
    [InlineData("4711", 61917, null)]
    [InlineData("4711-61917", 5, null)]        // Anhang gehört nicht zu diesem Odoo-Kontakt
    [InlineData("61917-61917", 61917, null)]   // vorläufige Nummer, keine echte mit Anhang
    [InlineData("-61917", 61917, null)]
    [InlineData("4711-61917", null, null)]
    [InlineData(null, 61917, null)]
    public void DublettenBasis_IstDieNummerOhneDieAngehaengteOdooId(string? nummer, int? odooId, string? erwartet) =>
        Assert.Equal(erwartet, Kundennummern.DublettenBasis(nummer, odooId));

    [Fact]
    public void MitAnhang_UndDublettenBasis_GehoerenZusammen()
    {
        var nummer = Kundennummern.MitAnhang("4711", 61917);

        Assert.Equal("4711-61917", nummer);
        Assert.Equal("4711", Kundennummern.DublettenBasis(nummer, 61917));
        Assert.False(Kundennummern.IstVorlaeufig(nummer, 61917));
    }

    [Fact]
    public void AuslieferungsstandGiltAlsNichtEingerichtet()
    {
        Assert.False(Kundennummern.Eingerichtet(null));
        Assert.False(Kundennummern.Eingerichtet(new Nummernkreis { Schluessel = "Kunde", Praefix = "K", Format = "D5", NaechsterWert = 1 }));
        // Zurückgesetzter Nummernkreis (Produktiv-Reset): Präfix leer, aber wieder bei 1
        Assert.False(Kundennummern.Eingerichtet(new Nummernkreis { Schluessel = "Kunde", Praefix = "", Format = "D", NaechsterWert = 1 }));
        Assert.True(Kundennummern.Eingerichtet(new Nummernkreis { Schluessel = "Kunde", Praefix = "", Format = "D", NaechsterWert = 30001 }));
    }

    [Fact]
    public void NummernHabenKeinPraefixUndKeineFuehrendenNullen()
    {
        var kreis = new Nummernkreis { Schluessel = Kundennummern.Kreis, Praefix = "", Format = Kundennummern.Format, NaechsterWert = 30001 };

        Assert.Equal("30001", kreis.Formatieren(kreis.NaechsterWert));
        Assert.Equal("7", kreis.Formatieren(7));
    }

    [Fact]
    public void HoechsteVergebeneZaehltVorlaeufigeUndNichtNumerischeNicht()
    {
        var kunden = new (string, int?)[]
        {
            ("30000", 501),
            ("29998", 502),
            ("61917", 61917),     // vorläufig — höher, zählt aber nicht
            ("O700", 700),
            ("4711-88", 88),      // nicht rein numerisch
            ("ALT-12", null),
        };

        Assert.Equal(30000, Kundennummern.HoechsteVergebene(kunden));
        Assert.Equal(0, Kundennummern.HoechsteVergebene([]));
    }

    [Theory]
    [InlineData(30001, 30000, null, true)]
    [InlineData(30000, 30000, null, false)]  // schon vergeben
    [InlineData(1, 0, null, false)]          // 1 hieße „nicht eingerichtet“
    [InlineData(30050, 30000, 30010, true)]  // vorstellen geht
    [InlineData(30005, 30000, 30010, false)] // zurückstellen nicht
    [InlineData(100_000_000, 30000, null, false)]
    public void StartnummerMussUeberAllemLiegenWasVergebenIst(int naechste, int hoechste, int? bisher, bool erlaubt) =>
        Assert.Equal(erlaubt, Kundennummern.StartFehler(naechste, hoechste, bisher) is null);

    [Fact]
    public void BelegteNummerUndEigeneOdooIdWerdenUebersprungen()
    {
        Assert.True(Kundennummern.Verwendbar("30001", belegt: false, eigeneOdooId: 61917));
        Assert.False(Kundennummern.Verwendbar("30001", belegt: true, eigeneOdooId: 61917));
        // Wäre von der vorläufigen Nummer nicht zu unterscheiden
        Assert.False(Kundennummern.Verwendbar("30001", belegt: false, eigeneOdooId: 30001));
    }
}
