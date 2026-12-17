using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Subscriptions;

/// <summary>Erfundene Beträge, keine echten Preise.</summary>
public class AboRegelnTests
{
    private static DateOnly D(int jahr, int monat, int tag) => new(jahr, monat, tag);

    [Fact]
    public void Monate_zaehlen_nach_Monaten_ein_angefangener_zaehlt_voll()
    {
        Assert.Equal(12, AboRegeln.MonateBis(D(2027, 1, 1), D(2028, 1, 1)));
        Assert.Equal(10, AboRegeln.MonateBis(D(2027, 3, 1), D(2028, 1, 1)));
        // 9 volle Monate und 17 Tage
        Assert.Equal(10, AboRegeln.MonateBis(D(2027, 3, 15), D(2028, 1, 1)));
        // 10 volle Monate und 14 Tage
        Assert.Equal(11, AboRegeln.MonateBis(D(2027, 3, 1), D(2028, 1, 15)));
        Assert.Equal(1, AboRegeln.MonateBis(D(2027, 12, 20), D(2028, 1, 1)));
        Assert.Equal(0, AboRegeln.MonateBis(D(2028, 1, 1), D(2028, 1, 1)));
        Assert.Equal(0, AboRegeln.MonateBis(D(2028, 2, 1), D(2028, 1, 1)));
    }

    [Fact]
    public void Restmonate_einer_Erweiterung_mindestens_einer_hoechstens_das_Intervall()
    {
        Assert.Equal(4, AboRegeln.Restmonate(D(2027, 9, 1), D(2028, 1, 1), 12));
        // Verlängerung schon vorbei oder heute: ein Monat, nie null
        Assert.Equal(1, AboRegeln.Restmonate(D(2028, 1, 1), D(2028, 1, 1), 12));
        // Verlängerung weiter weg als ein Intervall
        Assert.Equal(12, AboRegeln.Restmonate(D(2027, 1, 1), D(2029, 1, 1), 12));
        Assert.Equal(12, AboRegeln.Restmonate(D(2027, 1, 1), null, 12));
    }

    [Fact]
    public void Anteilig_bei_Monats_und_Jahrespreisen()
    {
        Assert.Equal(400m, AboRegeln.Anteilig(100m, AngebotPreisangabe.JeMonat, 4));
        Assert.Equal(400m, AboRegeln.Anteilig(1200m, AngebotPreisangabe.JeJahr, 4));
        Assert.Equal(333.33m, AboRegeln.Anteilig(1000m, AngebotPreisangabe.JeJahr, 4));
    }

    [Fact]
    public void Erweiterung_im_Angebot_rechnet_nur_bis_zur_Verlaengerung()
    {
        var s = AngebotRegeln.Summen([(1m, 100m, false, null), (1m, 50m, false, 2), (1m, 500m, true, null)],
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland, laufzeitMonate: 4);

        Assert.Equal(150m, s.Laufend);
        // 100 × 4 Monate, die befristete Position nur ihre 2 Monate
        Assert.Equal(500m, s.Jahresbetrag);
        Assert.Equal(500m, s.Einmalig);
    }

    [Fact]
    public void Zeitraumbetrag_rechnet_jede_Position_fuer_ihre_Monate()
    {
        var beginn = D(2028, 1, 1);
        (decimal, decimal?, DateOnly?, DateOnly?)[] positionen =
        [
            (1m, 100m, null, null),                      // ganzes Jahr: 1200
            (2m, 10m, D(2028, 10, 1), null),             // Erweiterung ab Oktober: 3 Monate × 20 = 60
            (1m, -30m, null, D(2028, 6, 30)),            // Abzug bis Ende Juni: 6 × -30 = -180
            (1m, 40m, null, D(2027, 12, 31)),            // vor dem Zeitraum abgelöst: 0
            (1m, null, null, null),                      // aus Odoo ohne Preis: zählt nicht
        ];

        Assert.Equal(1080m, AboRegeln.Zeitraumbetrag(positionen, AngebotPreisangabe.JeMonat, beginn));
    }

    [Fact]
    public void Dauerhafte_Bestellnummer_steht_auf_jeder_Rechnung()
    {
        var naechste = D(2028, 1, 1);
        Assert.Equal("PO-1", AboRegeln.BestellnummerFuer("PO-1", true, null, naechste, D(2027, 1, 1)));
        Assert.Equal("PO-1", AboRegeln.BestellnummerFuer("PO-1", true, null, naechste, naechste));
    }

    [Fact]
    public void Bestellnummer_je_Zeitraum_die_neue_gilt_ab_der_Verlaengerung()
    {
        var naechste = D(2028, 1, 1);
        Assert.Equal("PO-2027", AboRegeln.BestellnummerFuer("PO-2027", false, "PO-2028", naechste, D(2027, 1, 1)));
        Assert.Equal("PO-2028", AboRegeln.BestellnummerFuer("PO-2027", false, "PO-2028", naechste, naechste));
        // Noch keine neue Bestellung: Die alte Nummer darf nicht auf die neue Rechnung
        Assert.Null(AboRegeln.BestellnummerFuer("PO-2027", false, null, naechste, naechste));
        Assert.Null(AboRegeln.BestellnummerFuer(" ", false, null, naechste, D(2027, 1, 1)));
    }

    [Fact]
    public void Automatisches_Abo_braucht_nie_ein_Erneuerungsangebot()
    {
        var stand = AboRegeln.Stand(AboVerlaengerung.Automatisch, null, D(2027, 1, 1), null, D(2027, 6, 1));
        Assert.Equal(AboLage.Automatisch, stand.Lage);
    }

    [Fact]
    public void Nur_mit_Bestellung_90_Tage_vorher_wird_das_Angebot_faellig()
    {
        var ablauf = D(2028, 1, 1);
        AboStand Am(DateOnly heute, string? folge = null, DateOnly? pause = null) =>
            AboRegeln.Stand(AboVerlaengerung.NurMitBestellung, folge, ablauf, pause, heute);

        Assert.Equal(AboLage.NochNichtFaellig, Am(ablauf.AddDays(-91)).Lage);
        Assert.Equal(AboLage.ErneuerungFaellig, Am(ablauf.AddDays(-90)).Lage);
        Assert.Equal(AboLage.ErneuerungFaellig, Am(ablauf.AddDays(-1)).Lage);
        Assert.Equal(AboLage.RechnungZurueckgehalten, Am(ablauf).Lage);
        Assert.Equal(AboLage.RechnungZurueckgehalten, Am(ablauf.AddDays(40)).Lage);
        // Mit Bestellung für den neuen Zeitraum ist alles gut — vor wie nach dem Ablauf
        Assert.Equal(AboLage.BestellungLiegtVor, Am(ablauf.AddDays(-30), "PO-2028").Lage);
        Assert.Equal(AboLage.BestellungLiegtVor, Am(ablauf.AddDays(5), "PO-2028").Lage);
    }

    [Fact]
    public void Pause_haelt_die_Rechnung_weiter_zurueck_bringt_aber_Ruhe()
    {
        var ablauf = D(2028, 1, 1);
        var heute = ablauf.AddDays(3);

        var pausiert = AboRegeln.Stand(AboVerlaengerung.NurMitBestellung, null, ablauf, heute.AddDays(27), heute);
        Assert.Equal(AboLage.RechnungZurueckgehalten, pausiert.Lage);
        Assert.True(pausiert.Pausiert);

        var vorbei = AboRegeln.Stand(AboVerlaengerung.NurMitBestellung, null, ablauf, heute.AddDays(-1), heute);
        Assert.False(vorbei.Pausiert);
    }

    [Fact]
    public void Bezugstext_der_Erweiterung_nennt_Abo_Termin_Monate_und_Betrag()
    {
        var de = AngebotRegeln.BezugText("de", AngebotArt.Erweiterung, "S01234", D(2028, 1, 1), 4, 400m);
        Assert.Contains("S01234", de);
        Assert.Contains("01.01.2028", de);
        Assert.Contains("4 Monate", de);
        Assert.Contains("400,00 €", de);

        var en = AngebotRegeln.BezugText("en", AngebotArt.Erweiterung, "S01234", D(2028, 1, 1), 1, 100m);
        Assert.Contains("1 month:", en);
        Assert.Contains("EUR 100.00", en);

        Assert.Contains("vom 01.01.2028 bis 31.12.2028", AngebotRegeln.BezugText("de", AngebotArt.Erneuerung, "S01234", D(2028, 1, 1), 0, 0m));
        Assert.Null(AngebotRegeln.BezugText("de", AngebotArt.Neu, "S01234", D(2028, 1, 1), 0, 0m));
    }

    [Fact]
    public void Standardtext_mit_Bezug_nennt_keine_neue_Mindestlaufzeit()
    {
        var text = AngebotRegeln.StandardText("de", false, AngebotSteuerfall.Inland, true, "Dieses Angebot erweitert Ihr laufendes Abonnement S01234.");
        Assert.StartsWith("Dieses Angebot erweitert", text);
        Assert.DoesNotContain("Mindestvertragslaufzeit", text);
    }

    [Fact]
    public void Abo_Monate_zaehlen_ab_dem_Tag_des_Startdatums_ohne_halbe_Monate()
    {
        // Abo vom 11.12.: 11.12.–10.01., 11.01.–10.02. — Verlängerung am 11.12. des Folgejahres
        var verlaengerung = D(2027, 12, 11);
        Assert.Equal(12, AboRegeln.MonateBis(D(2026, 12, 11), verlaengerung));
        // Mitten im Abo-Monat 11.10.–10.11. bestellt: Dieser Monat zählt ganz, dazu 11.11.–10.12.
        Assert.Equal(2, AboRegeln.MonateBis(D(2027, 10, 25), verlaengerung));
        Assert.Equal(D(2027, 10, 11), AboRegeln.MonatsBeginn(D(2027, 10, 25), verlaengerung));
        // Genau auf der Grenze beginnt ein neuer Abo-Monat
        Assert.Equal(D(2027, 11, 11), AboRegeln.MonatsBeginn(D(2027, 11, 11), verlaengerung));
        Assert.Equal(1, AboRegeln.MonateBis(D(2027, 11, 11), verlaengerung));
        // Am letzten Tag eines Abo-Monats gehört der Tag noch zu ihm
        Assert.Equal(D(2027, 10, 11), AboRegeln.MonatsBeginn(D(2027, 11, 10), verlaengerung));
    }

    [Fact]
    public void Sechs_Monate_Laufzeit_rechnen_sechs_Monate_und_sagen_es_im_Text()
    {
        var s = AngebotRegeln.Summen([(1m, 100m, false, null), (1m, -30m, false, 24)],
            AngebotPreisangabe.JeMonat, AngebotSteuerfall.Inland, laufzeitMonate: 6);
        Assert.Equal(420m, s.Jahresbetrag);

        var text = AngebotRegeln.StandardText("de", false, AngebotSteuerfall.Inland, laufzeitMonate: 6);
        Assert.Contains("beträgt 6 Monate", text);
        Assert.Contains("um jeweils weitere 6 Monate", text);
        Assert.Contains("12 Monate", AngebotRegeln.StandardText("de", false, AngebotSteuerfall.Inland));

        // Erweiterung in einem 6-Monats-Abo: höchstens das Intervall
        Assert.Equal(6, AboRegeln.Restmonate(D(2027, 1, 1), D(2028, 1, 1), 6));
        Assert.Equal(600m, AboRegeln.Zeitraumbetrag([(1m, 100m, null, null)], AngebotPreisangabe.JeMonat, D(2027, 1, 11), 6));
    }

    [Fact]
    public void Gekuendigtes_Abo_braucht_weder_Erneuerung_noch_Pause()
    {
        var stand = AboRegeln.Stand(AboVerlaengerung.NurMitBestellung, null, D(2028, 1, 1), D(2028, 1, 20), D(2027, 12, 1), ende: D(2027, 12, 31));
        Assert.Equal(AboLage.Gekuendigt, stand.Lage);
        Assert.False(stand.Pausiert);
        Assert.Contains("31.12.2027", AboRegeln.StandText(stand, D(2028, 1, 1), null, D(2027, 12, 31)));

        Assert.Equal(AboLage.Gekuendigt, AboRegeln.Stand(AboVerlaengerung.Automatisch, null, D(2028, 1, 1), null, D(2027, 12, 1), D(2027, 12, 31)).Lage);
    }
}
