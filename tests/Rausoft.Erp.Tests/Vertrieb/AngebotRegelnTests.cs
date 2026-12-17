using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Vertrieb;

/// <summary>Erfundene Beträge, keine echten Preise.</summary>
public class AngebotRegelnTests
{
    private static readonly DateOnly Tag = new(2026, 12, 15);

    [Fact]
    public void Ohne_Nummer_heisst_das_Angebot_erkennbar_Probe()
    {
        Assert.Equal("Probe 12", AngebotRegeln.Kennung(null, 12));
        Assert.Equal("Probe 12", AngebotRegeln.Kennung(" ", 12));
        Assert.Equal("S01300", AngebotRegeln.Kennung("S01300", 12));
    }

    [Fact]
    public void Monatspreise_werden_trotzdem_als_Jahr_berechnet()
    {
        var s = AngebotRegeln.Summen(
            [(1m, 100m, false, null), (3m, 10m, false, null), (1m, 500m, true, null)],
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland);

        Assert.Equal(500m, s.Einmalig);
        Assert.Equal(130m, s.Laufend);
        Assert.Equal(1560m, s.Jahresbetrag);
        Assert.Equal(19m, s.SteuerProzent);
    }

    [Fact]
    public void Jahrespreise_sind_schon_der_Jahresbetrag()
    {
        var s = AngebotRegeln.Summen([(1m, 4000m, false, null), (1m, 900m, false, null)],
            AngebotPreisangabe.JeJahr, AngebotSteuerfall.EuAusland);

        Assert.Equal(4900m, s.Laufend);
        Assert.Equal(4900m, s.Jahresbetrag);
        Assert.Equal(0m, s.SteuerProzent);
    }

    [Fact]
    public void Abzug_ueber_24_Monate_zaehlt_im_ersten_Jahr_voll_einer_ueber_6_Monate_nur_halb()
    {
        var lang = AngebotRegeln.Summen([(1m, 800m, false, null), (1m, -300m, false, 24)],
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland);
        Assert.Equal(500m, lang.Laufend);
        Assert.Equal(6000m, lang.Jahresbetrag);

        var kurz = AngebotRegeln.Summen([(1m, 800m, false, null), (1m, -300m, false, 6)],
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland);
        Assert.Equal(800m * 12 - 300m * 6, kurz.Jahresbetrag);

        var jahr = AngebotRegeln.Summen([(1m, -1200m, false, 6)], AngebotPreisangabe.JeJahr, AngebotSteuerfall.Inland);
        Assert.Equal(-600m, jahr.Jahresbetrag);
    }

    [Fact]
    public void Standardtext_folgt_Sprache_Nachschaltseiten_und_Steuerfall()
    {
        var de = AngebotRegeln.StandardText("de", true, AngebotSteuerfall.Inland);
        Assert.Contains("Mindestvertragslaufzeit beträgt 12 Monate", de);
        Assert.Contains("auf den folgenden Seiten", de);
        Assert.Contains("zzgl. 19 % MwSt.", de);

        var ohne = AngebotRegeln.StandardText("de", false, AngebotSteuerfall.EuAusland);
        Assert.DoesNotContain("folgenden Seiten", ohne);
        Assert.DoesNotContain("19 %", ohne);

        Assert.Contains("minimum contract term is 12 months", AngebotRegeln.StandardText("en", true, AngebotSteuerfall.Inland));

        // Einmalangebot: kein Abo, also kein Satz zur Mindestlaufzeit
        var einmal = AngebotRegeln.StandardText("de", false, AngebotSteuerfall.Inland, mitLaufendem: false);
        Assert.DoesNotContain("Mindestvertragslaufzeit", einmal);
        Assert.Contains("zzgl. 19 % MwSt.", einmal);
    }

    [Fact]
    public void Pruefung_nennt_die_Position_die_nicht_passt()
    {
        string? Pruefen(params (string?, string?, decimal, decimal, bool, int?)[] positionen) =>
            AngebotRegeln.Pruefen("de", Tag, Tag.AddDays(30), 15, null, positionen);

        Assert.Null(Pruefen(("Lizenz", null, 1m, 100m, false, null), ("Verrechnung", "über zwei Jahre", 1m, -30m, false, 24)));
        Assert.Null(Pruefen());
        Assert.Contains("Position 2 braucht eine Bezeichnung", Pruefen(("Lizenz", null, 1m, 1m, false, null), (" ", null, 1m, 1m, false, null)));
        Assert.Contains("Menge", Pruefen(("Lizenz", null, 0m, 1m, false, null)));
        Assert.Contains("Befristen", Pruefen(("Schulung", null, 1m, 1m, true, 12)));
        Assert.Contains("Befristen", Pruefen(("Lizenz", null, 1m, 1m, false, 0)));
    }

    [Fact]
    public void Pruefung_der_Kopfdaten()
    {
        Assert.Contains("Deutsch oder Englisch", AngebotRegeln.Pruefen("fr", Tag, Tag, 15, null, []));
        Assert.Contains("Gültig bis", AngebotRegeln.Pruefen("de", Tag, Tag.AddDays(-1), 15, null, []));
        Assert.Contains("Zahlungsziel", AngebotRegeln.Pruefen("en", Tag, Tag, 400, null, []));
    }

    [Fact]
    public void Rabatt_in_Prozent_und_als_fester_Betrag()
    {
        Assert.Equal(30m, AngebotRegeln.RabattBetrag(3m, 100m, AngebotRabatt.Prozent, 10m));
        Assert.Equal(50m, AngebotRegeln.RabattBetrag(3m, 100m, AngebotRabatt.Betrag, 50m));
        Assert.Equal(0m, AngebotRegeln.RabattBetrag(3m, 100m, AngebotRabatt.Keiner, 10m));
        // Kaufmännisch gerundet
        Assert.Equal(3.33m, AngebotRegeln.RabattBetrag(1m, 33.33m, AngebotRabatt.Prozent, 10m));
    }

    [Fact]
    public void Dauerhafter_Rabatt_senkt_laufende_Summe_und_Jahresbetrag()
    {
        var s = AngebotRegeln.Summen(AngebotRegeln.Rechenzeilen(
            [(1m, 100m, false, null, AngebotRabatt.Prozent, 10m, null), (1m, 500m, true, null, AngebotRabatt.Betrag, 100m, null)]),
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland);

        Assert.Equal(90m, s.Laufend);
        Assert.Equal(1080m, s.Jahresbetrag);
        Assert.Equal(400m, s.Einmalig);
    }

    [Fact]
    public void Befristeter_Rabatt_zaehlt_nur_fuer_seine_Monate_und_nie_laenger_als_die_Position()
    {
        // 20 % für 6 Monate: 12 × 100 − 6 × 20
        var s = AngebotRegeln.Summen(AngebotRegeln.Rechenzeilen([(1m, 100m, false, null, AngebotRabatt.Prozent, 20m, 6)]),
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland);
        Assert.Equal(1080m, s.Jahresbetrag);

        Assert.Equal(3, AngebotRegeln.RabattDauer(3, 12));
        Assert.Equal(12, AngebotRegeln.RabattDauer(null, 12));
        Assert.Equal(24, AngebotRegeln.RabattDauer(24, null));
        Assert.Null(AngebotRegeln.RabattDauer(null, null));
    }

    [Fact]
    public void Rabatt_wird_geprueft_und_benannt()
    {
        Assert.Null(AngebotRegeln.RabattPruefen(1, AngebotRabatt.Prozent, 10m, 12, false));
        Assert.NotNull(AngebotRegeln.RabattPruefen(1, AngebotRabatt.Prozent, 101m, null, false));
        Assert.NotNull(AngebotRegeln.RabattPruefen(1, AngebotRabatt.Betrag, -5m, null, false));
        // Einmalige Position: Der Rabatt ist ohnehin einmalig, eine Dauer ergibt keinen Sinn
        Assert.NotNull(AngebotRegeln.RabattPruefen(1, AngebotRabatt.Prozent, 10m, 12, true));

        Assert.Equal("Rabatt 10 % auf Grundpaket (für 12 Monate)", AngebotRegeln.RabattText("de", AngebotRabatt.Prozent, 10m, 12, "Grundpaket"));
        Assert.Equal("Rabatt auf Schulung", AngebotRegeln.RabattText("de", AngebotRabatt.Betrag, 100m, null, "Schulung"));
        Assert.Equal("Discount 7.5 % on Base package", AngebotRegeln.RabattText("en", AngebotRabatt.Prozent, 7.5m, null, "Base package"));
    }
}
