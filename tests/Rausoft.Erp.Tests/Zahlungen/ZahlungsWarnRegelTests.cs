using Rausoft.Erp.Domain.Zahlungen;

namespace Rausoft.Erp.Tests.Zahlungen;

/// <summary>
/// Zahlungswarnung der Kundenakte (Entscheidung MP 03.12.2026): frühestens nach 30 Tagen
/// Verzug oder wenn gemahnt wurde. Entscheidend ist, was NICHT passieren darf — die Akte warnt
/// nicht bei einer Rechnung, die erst seit ein paar Tagen fällig ist. Erfundene Daten.
/// </summary>
public class ZahlungsWarnRegelTests
{
    private static readonly DateOnly Heute = new(2026, 12, 3);

    private static OffeneRechnung Rechnung(string nummer, int? firma, DateOnly? faellig, decimal offen = 100m) =>
        new(nummer, "Muster GmbH", firma, null, faellig, 100m, offen, "EUR", null);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(29, false)]
    [InlineData(30, true)]
    [InlineData(90, true)]
    public void GewarntWirdErstAb30TagenVerzug(int tageUeber, bool erwartet) =>
        Assert.Equal(erwartet, ZahlungsWarnRegel.Warnen(Heute.AddDays(-tageUeber), null, Heute));

    [Fact]
    public void NochNichtFaelligOderOhneFaelligkeitWarntNicht()
    {
        Assert.False(ZahlungsWarnRegel.Warnen(Heute.AddDays(14), null, Heute));
        Assert.False(ZahlungsWarnRegel.Warnen(null, null, Heute));
    }

    [Fact]
    public void EineMahnungWarntAuchVorDen30Tagen() =>
        Assert.True(ZahlungsWarnRegel.Warnen(Heute.AddDays(-10), Heute.AddDays(-2), Heute));

    [Fact]
    public void JeFirmaZaehltNurWasUeberDerFaelligkeitLiegtUndNenntDieAelteste()
    {
        var lagen = ZahlungsWarnRegel.JeFirma(
        [
            Rechnung("RE/2026/0002", 7, Heute.AddDays(-12)),
            Rechnung("RE/2026/0001", 7, Heute.AddDays(-40)),
            Rechnung("RE/2026/0003", 7, Heute.AddDays(5)),      // noch nicht fällig
            Rechnung("RE/2026/0004", 8, Heute),                  // heute fällig: noch kein Verzug
            Rechnung("RE/2026/0005", null, Heute.AddDays(-60)), // keine Firma
            Rechnung("RE/2026/0006", 9, Heute.AddDays(-60), offen: 0m),
        ], Heute);

        var lage = Assert.Single(lagen);
        Assert.Equal(7, lage.FirmaId);
        Assert.Equal(2, lage.Rechnungen);
        Assert.Equal("RE/2026/0001", lage.AeltesteRechnung);
        Assert.Equal(Heute.AddDays(-40), lage.AeltesteFaellig);
        Assert.Null(lage.GemahntAm);
    }

    [Fact]
    public void GemahnteRechnungZaehltAuchOhneVerzug()
    {
        var lagen = ZahlungsWarnRegel.JeFirma([Rechnung("RE/2026/0010", 3, Heute.AddDays(4))], Heute,
            new Dictionary<string, DateOnly> { ["RE/2026/0010"] = Heute.AddDays(-1) });

        Assert.Equal(Heute.AddDays(-1), Assert.Single(lagen).GemahntAm);
    }

    [Fact]
    public void AussetzungGiltBisEinschliesslichIhresLetztenTages()
    {
        Assert.True(ZahlungsWarnRegel.AussetzungGilt(null, Heute));
        Assert.True(ZahlungsWarnRegel.AussetzungGilt(Heute, Heute));
        Assert.False(ZahlungsWarnRegel.AussetzungGilt(Heute.AddDays(-1), Heute));
    }
}
