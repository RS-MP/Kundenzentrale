using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Subscriptions;

/// <summary>Erfundene Beträge, keine echten Preise. Abo vom 11.12.2026, jährlich: 11.12.2026–10.12.2027.</summary>
public class AbrechnungTests
{
    private static DateOnly D(int jahr, int monat, int tag) => new(jahr, monat, tag);

    private static readonly DateOnly Beginn = D(2026, 12, 11);
    private static readonly DateOnly Verlaengerung = D(2027, 12, 11);

    private static Abrechnung.AboStand Abo(DateOnly? abgerechnetBis = null, DateOnly? naechste = null, int intervall = 12,
        AboVerlaengerung art = AboVerlaengerung.Automatisch, string? folge = null, DateOnly? ende = null) =>
        new(Beginn, naechste ?? Verlaengerung, intervall, abgerechnetBis, ende, art, folge, AngebotPreisangabe.JeMonat);

    private static Abrechnung.PositionStand Pos(int id, decimal preis, DateOnly? ab = null, DateOnly? bis = null, DateOnly? abgerechnet = null,
        decimal menge = 1) => new(id, menge, preis, ab, bis, abgerechnet);

    [Fact]
    public void Erste_Rechnung_berechnet_den_ersten_Zeitraum_im_Voraus()
    {
        var e = Abrechnung.Berechnen(Abo(), [Pos(1, 100m), Pos(2, 10m, menge: 3)], Beginn);

        Assert.Equal(D(2027, 12, 10), e.AbgerechnetBis);
        Assert.False(e.NeuerZeitraum);
        Assert.Collection(e.Zeilen,
            z => { Assert.Equal((Beginn, D(2027, 12, 10), 12, 1200m), (z.Von, z.Bis, z.Monate, z.Betrag)); Assert.Equal(RechnungZeile.Laufend, z.Art); },
            z => Assert.Equal(360m, z.Betrag));
    }

    [Fact]
    public void Vor_dem_Beginn_und_nach_der_ersten_Rechnung_ist_nichts_zu_berechnen()
    {
        Assert.Empty(Abrechnung.Berechnen(Abo(), [Pos(1, 100m)], Beginn.AddDays(-1)).Zeilen);

        var danach = Abrechnung.Berechnen(Abo(D(2027, 12, 10)), [Pos(1, 100m, abgerechnet: D(2027, 12, 10))], D(2027, 6, 1));
        Assert.Empty(danach.Zeilen);
        Assert.Equal(D(2027, 12, 10), danach.AbgerechnetBis);
    }

    [Fact]
    public void An_der_Verlaengerung_wird_der_naechste_Zeitraum_berechnet()
    {
        var e = Abrechnung.Berechnen(Abo(D(2027, 12, 10)), [Pos(1, 100m, abgerechnet: D(2027, 12, 10))], Verlaengerung);

        Assert.True(e.NeuerZeitraum);
        Assert.Equal(D(2028, 12, 10), e.AbgerechnetBis);
        var z = Assert.Single(e.Zeilen);
        Assert.Equal((Verlaengerung, D(2028, 12, 10), 12, 1200m), (z.Von, z.Bis, z.Monate, z.Betrag));
    }

    [Fact]
    public void Sechs_Monate_Laufzeit_berechnet_sechs_Monate()
    {
        var abo = new Abrechnung.AboStand(Beginn, D(2027, 6, 11), 6, null, null, AboVerlaengerung.Automatisch, null, AngebotPreisangabe.JeMonat);
        var z = Assert.Single(Abrechnung.Berechnen(abo, [Pos(1, 100m)], Beginn).Zeilen);
        Assert.Equal((6, 600m, D(2027, 6, 10)), (z.Monate, z.Betrag, z.Bis));
    }

    [Fact]
    public void Erweiterung_wird_fuer_die_restlichen_Abo_Monate_nachberechnet()
    {
        // Im Abo-Monat 11.10.–10.11. bestellt: gilt ab 11.10., zwei Abo-Monate bis zur Verlängerung
        var e = Abrechnung.Berechnen(Abo(D(2027, 12, 10)),
            [Pos(1, 100m, abgerechnet: D(2027, 12, 10)), Pos(2, 40m, ab: D(2027, 10, 11))], D(2027, 10, 25));

        Assert.False(e.NeuerZeitraum);
        var z = Assert.Single(e.Zeilen);
        Assert.Equal((2, D(2027, 10, 11), D(2027, 12, 10), 2, 80m), (z.PositionId, z.Von, z.Bis, z.Monate, z.Betrag));
        Assert.Equal(D(2027, 12, 10), z.NeuAbgerechnetBis);
    }

    [Fact]
    public void Wechsel_schreibt_die_abgeloeste_Position_gut_und_berechnet_die_neue()
    {
        // Volumenwechsel ab 11.10.: alte Position endet am 10.10., war aber bis 10.12. berechnet
        var e = Abrechnung.Berechnen(Abo(D(2027, 12, 10)),
            [Pos(1, 100m, bis: D(2027, 10, 10), abgerechnet: D(2027, 12, 10)), Pos(2, 150m, ab: D(2027, 10, 11))], D(2027, 10, 25));

        Assert.Collection(e.Zeilen,
            gutschrift =>
            {
                Assert.Equal(RechnungZeile.Gutschrift, gutschrift.Art);
                Assert.Equal((D(2027, 10, 11), D(2027, 12, 10), 2, -200m), (gutschrift.Von, gutschrift.Bis, gutschrift.Monate, gutschrift.Betrag));
                Assert.Equal(D(2027, 10, 10), gutschrift.NeuAbgerechnetBis);
            },
            neu => Assert.Equal((2, 300m), (neu.Monate, neu.Betrag)));
        // Unterm Strich die Differenz für zwei Monate
        Assert.Equal(100m, e.Zeilen.Sum(z => z.Betrag));
    }

    [Fact]
    public void Im_neuen_Zeitraum_laeuft_die_Erweiterung_mit_und_die_abgeloeste_Position_nicht()
    {
        var e = Abrechnung.Berechnen(Abo(D(2027, 12, 10)),
            [Pos(1, 100m, bis: D(2027, 10, 10), abgerechnet: D(2027, 10, 10)), Pos(2, 150m, ab: D(2027, 10, 11), abgerechnet: D(2027, 12, 10))],
            Verlaengerung);

        var z = Assert.Single(e.Zeilen);
        Assert.Equal((2, 12, 1800m), (z.PositionId, z.Monate, z.Betrag));
    }

    [Fact]
    public void Befristete_Position_wird_nur_bis_zu_ihrem_Ende_berechnet()
    {
        // Abzug über 18 Monate: im ersten Jahr 12, im zweiten 6
        var bis = Beginn.AddMonths(18).AddDays(-1);
        var erste = Assert.Single(Abrechnung.Berechnen(Abo(), [Pos(1, -30m, bis: bis)], Beginn).Zeilen);
        Assert.Equal((12, -360m), (erste.Monate, erste.Betrag));

        var zweite = Assert.Single(Abrechnung.Berechnen(Abo(D(2027, 12, 10)), [Pos(1, -30m, bis: bis, abgerechnet: D(2027, 12, 10))], Verlaengerung).Zeilen);
        Assert.Equal((6, -180m, bis), (zweite.Monate, zweite.Betrag, zweite.Bis));
    }

    [Fact]
    public void Abo_mit_Ablaufdatum_ohne_Bestellung_wird_zurueckgehalten()
    {
        var ohne = Abrechnung.Berechnen(Abo(D(2027, 12, 10), art: AboVerlaengerung.NurMitBestellung),
            [Pos(1, 100m, abgerechnet: D(2027, 12, 10))], Verlaengerung.AddDays(5));
        Assert.Empty(ohne.Zeilen);
        Assert.False(ohne.NeuerZeitraum);
        Assert.Contains("Bestellung", ohne.Zurueckgehalten);

        var mit = Abrechnung.Berechnen(Abo(D(2027, 12, 10), art: AboVerlaengerung.NurMitBestellung, folge: "PO-2028"),
            [Pos(1, 100m, abgerechnet: D(2027, 12, 10))], Verlaengerung.AddDays(5));
        Assert.True(mit.NeuerZeitraum);
        Assert.Null(mit.Zurueckgehalten);
    }

    [Fact]
    public void Gekuendigtes_Abo_bekommt_keinen_neuen_Zeitraum()
    {
        var e = Abrechnung.Berechnen(Abo(D(2027, 12, 10), ende: D(2027, 12, 10)), [Pos(1, 100m, abgerechnet: D(2027, 12, 10))], Verlaengerung.AddDays(3));
        Assert.Empty(e.Zeilen);
        Assert.False(e.NeuerZeitraum);
        Assert.Null(e.Zurueckgehalten);
    }

    [Fact]
    public void Position_ohne_Preis_fehlt_und_wird_gezaehlt()
    {
        var e = Abrechnung.Berechnen(Abo(), [Pos(1, 100m), new Abrechnung.PositionStand(2, 1, null, null, null, null)], Beginn);
        Assert.Single(e.Zeilen);
        Assert.Equal(1, e.OhnePreis);
    }

    [Fact]
    public void Vor_der_ersten_Rechnung_abgeloeste_Position_wird_gar_nicht_berechnet()
    {
        // Wechsel gleich im ersten Abo-Monat, bevor der erste Lauf lief
        var e = Abrechnung.Berechnen(Abo(), [Pos(1, 100m, bis: Beginn.AddDays(-1)), Pos(2, 150m, ab: Beginn)], Beginn.AddDays(3));
        var z = Assert.Single(e.Zeilen);
        Assert.Equal((2, 1800m), (z.PositionId, z.Betrag));
    }
}
