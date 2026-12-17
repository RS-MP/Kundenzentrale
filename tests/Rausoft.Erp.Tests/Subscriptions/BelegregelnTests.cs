using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Subscriptions;

/// <summary>Erfundene Beträge, keine echten Preise.</summary>
public class BelegregelnTests
{
    private static DateOnly D(int jahr, int monat, int tag) => new(jahr, monat, tag);

    /// <summary>Rechnung über 12 Monate zu 100 € und eine Schulung zu 500 €, Inland 19 %.</summary>
    private static Rechnung Original(bool festgeschrieben = true)
    {
        var r = new Rechnung
        {
            Id = 7, ProbeNr = 7, KundeId = 1, AboId = 3, AboNummer = "Probe 2", Sprache = AngebotRegeln.Englisch,
            Rechnungsdatum = D(2026, 12, 11), LeistungVon = D(2026, 12, 11), LeistungBis = D(2027, 12, 10),
            Bestellnummer = "PO-1", Steuerfall = AngebotSteuerfall.Inland, SteuerProzent = 19m, ZahlungszielTage = 15,
            FestgeschriebenAm = festgeschrieben ? DateTime.UtcNow : null,
            Positionen =
            [
                new RechnungPosition
                {
                    Reihenfolge = 1, Art = RechnungZeile.Laufend, Bezeichnung = "Lizenz", Menge = 1, Einzelpreis = 100m, Monate = 12,
                    Von = D(2026, 12, 11), Bis = D(2027, 12, 10), Betrag = 1200m,
                },
                new RechnungPosition { Reihenfolge = 2, Art = RechnungZeile.Einmalig, Bezeichnung = "Schulung", Menge = 1, Einzelpreis = 500m, Betrag = 500m },
                new RechnungPosition { Reihenfolge = 3, Art = RechnungZeile.Einmalig, Bezeichnung = "Rabatt", Menge = 1, Einzelpreis = -50m, Betrag = -50m },
            ],
        };
        Belegregeln.Summen(r);
        return r;
    }

    [Fact]
    public void Storno_hebt_jede_Zeile_auf_und_traegt_Bezug_und_Sprache()
    {
        var original = Original();
        var storno = Belegregeln.Storno(original, D(2027, 1, 5), " falsche Bestellnummer ");

        Assert.Equal(RechnungArt.Storno, storno.Art);
        Assert.Equal(7, storno.BezugRechnungId);
        Assert.Equal("falsche Bestellnummer", storno.Grund);
        Assert.Equal(AngebotRegeln.Englisch, storno.Sprache);
        Assert.Equal((3, "Probe 2", "PO-1"), (storno.AboId, storno.AboNummer, storno.Bestellnummer));
        Assert.Equal(new[] { -1200m, -500m, 50m }, storno.Positionen.Select(p => p.Betrag));
        Assert.Equal((-original.Netto, -original.Steuer, -original.Brutto), (storno.Netto, storno.Steuer, storno.Brutto));
        // Einzelpreis und Monate wie im Original — Menge und Betrag drehen sich
        Assert.Equal((-1m, 100m, 12), (storno.Positionen[0].Menge, storno.Positionen[0].Einzelpreis, storno.Positionen[0].Monate!.Value));
        Assert.Equal(RechnungZeile.Gutschrift, storno.Positionen[0].Art);
        Assert.Equal(RechnungZeile.Einmalig, storno.Positionen[1].Art);
    }

    [Fact]
    public void Storno_nur_fuer_festgeschriebene_Rechnung_ohne_Belege()
    {
        Assert.Null(Belegregeln.StornoPruefen(Original(), hatBelege: false));
        Assert.NotNull(Belegregeln.StornoPruefen(Original(festgeschrieben: false), hatBelege: false));
        Assert.NotNull(Belegregeln.StornoPruefen(Original(), hatBelege: true));

        var storno = Belegregeln.Storno(Original(), D(2027, 1, 5), null);
        storno.FestgeschriebenAm = DateTime.UtcNow;
        Assert.NotNull(Belegregeln.StornoPruefen(storno, hatBelege: false));
    }

    [Fact]
    public void Gutschrift_ueber_einen_Teil_einer_Zeile()
    {
        var gutschrift = Belegregeln.Gutschrift(Original(), D(2027, 3, 1), "Kulanz", [new(1, 200m)]);

        Assert.Equal(RechnungArt.Gutschrift, gutschrift.Art);
        var zeile = Assert.Single(gutschrift.Positionen);
        Assert.Equal((1m, -200m, -200m), (zeile.Menge, zeile.Einzelpreis, zeile.Betrag));
        Assert.Null(zeile.Monate);
        Assert.Equal((-200m, -38m, -238m), (gutschrift.Netto, gutschrift.Steuer, gutschrift.Brutto));
    }

    [Fact]
    public void Gutschrift_ueber_die_ganze_Zeile_behaelt_Preis_und_Monate()
    {
        var zeile = Assert.Single(Belegregeln.Gutschrift(Original(), D(2027, 3, 1), "Kulanz", [new(1, 1200m)]).Positionen);
        Assert.Equal((-1m, 100m, 12, -1200m), (zeile.Menge, zeile.Einzelpreis, zeile.Monate!.Value, zeile.Betrag));
    }

    private static Belegregeln.GutschriftZeile Z(int nr, decimal betrag) => new(nr, betrag);

    [Fact]
    public void Gutschrift_wird_geprueft()
    {
        var r = Original();
        string? Pruefen(decimal[] bisher, bool storniert, params Belegregeln.GutschriftZeile[] zeilen) =>
            Belegregeln.GutschriftPruefen(r, zeilen, bisher, storniert);

        Assert.Null(Pruefen([], false, Z(1, 1200m), Z(2, 450m)));
        Assert.NotNull(Pruefen([], false));                                  // nichts gewählt
        Assert.NotNull(Pruefen([], false, Z(1, 1200.01m)));                // mehr als die Zeile
        Assert.NotNull(Pruefen([], false, Z(1, 0m)));
        Assert.NotNull(Pruefen([], false, Z(1, 10.001m)));                 // drei Nachkommastellen
        Assert.NotNull(Pruefen([], false, Z(3, 10m)));                     // Rabattzeile ist negativ
        Assert.NotNull(Pruefen([], false, Z(9, 10m)));                     // Zeile gibt es nicht
        Assert.NotNull(Pruefen([], false, Z(1, 10m), Z(1, 10m)));        // doppelt
        Assert.NotNull(Pruefen([], true, Z(1, 10m)));                      // storniert
        Assert.NotNull(Pruefen([], false, Z(1, 1200m), Z(2, 500m)));     // 1700 > 1650 netto (Rabatt)
        // Zusammen mit früheren Gutschriften nicht über das Netto der Rechnung
        Assert.Null(Pruefen([-1000m], false, Z(1, 650m)));
        Assert.NotNull(Pruefen([-1000m], false, Z(1, 650.01m)));
        Assert.NotNull(Belegregeln.GutschriftPruefen(Original(festgeschrieben: false), [new(1, 10m)], [], false));
    }

    [Fact]
    public void Probe_Nummern()
    {
        Assert.Equal("Rechnung-2026", Belegregeln.NummernkreisSchluessel(2026));
        Assert.Equal("PROBE-2027-0001", Belegregeln.NummernPraefix(2027) + 1.ToString(Belegregeln.NummernFormat));
        Assert.True(Belegregeln.IstProbe(null));
        Assert.True(Belegregeln.IstProbe(" "));
        Assert.True(Belegregeln.IstProbe("PROBE-2026-0001"));
        Assert.False(Belegregeln.IstProbe("RE-2028-0001"));
    }

    [Fact]
    public void Rest_nach_Gutschriften()
    {
        Assert.Equal(1650m, Belegregeln.Rest(1650m, []));
        Assert.Equal(1250m, Belegregeln.Rest(1650m, [-300m, -100m]));
    }
}
