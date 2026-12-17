using System.Text.Json;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Tests.Katalog;

/// <summary>
/// Der Katalog rechnet aus Preisliste und Auswahl die Positionen eines Angebots.
/// Platzhalterpreise, keine echten Werte.
/// </summary>
public class AngebotskatalogTests
{
    private const string Beispiel = """
        {
          "schema": "rausoft.preisliste/1", "produkt": "Prüfsoft", "version": 1, "stand": "2026-10",
          "stufen": [
            { "schluessel": "klein", "name": "KLEIN", "setupEinmalig": 0, "inklusiveBenutzer": 1, "merkmale": [] },
            { "schluessel": "mittel", "name": "MITTEL", "setupEinmalig": 300, "setupHinweis": "ein Termin", "inklusiveBenutzer": 3, "merkmale": [] },
            { "schluessel": "gross", "name": "GROSS", "setupEinmalig": "auf Anfrage", "merkmale": [] }
          ],
          "volumenstufen": [
            { "stammdaten": 1000, "label": "1.000", "preise": { "klein": 10, "mittel": 20, "gross": null } },
            { "stammdaten": 5000, "label": "5.000", "preise": { "klein": null, "mittel": 50, "gross": 80 } },
            { "stammdaten": 100000, "preise": { "klein": null, "mittel": null, "gross": "auf Anfrage" } }
          ],
          "addons": [
            { "schluessel": "api", "name": "Schnittstelle", "verfuegbarAb": "mittel", "preisMonat": 15, "einrichtungEinmalig": 100 },
            { "schluessel": "monitor", "name": "Monitor", "preisMonat": 5, "einrichtungEinmalig": 0 }
          ],
          "sanktionslistenPakete": { "standardlisten": ["A"], "pakete": [
            { "schluessel": "europa", "name": "Europa", "preisMonat": 7, "listen": ["X", "Y"] },
            { "schluessel": "einzelliste", "name": "Einzelliste", "preisMonat": 2, "listen": [] } ] },
          "benutzerStaffel": { "stufen": [ { "von": 1, "bis": 4, "preisProBenutzerMonat": 9 }, { "von": 5, "bis": null, "preisProBenutzerMonat": 6 } ],
                               "pauschalen": [ { "name": "Unlimited", "nurStufe": "gross", "preisMonat": 99 } ] },
          "worldcheck": { "sichtbarkeit": "intern", "verfuegbarAb": "mittel", "pakete": [
            { "schluessel": "so", "name": "Sanctions Only", "staffel": [ { "stammdaten": 1000, "preisMonat": 40, "preisJahr": 480 } ] } ] }
        }
        """;

    private static readonly PreislisteDaten P =
        JsonSerializer.Deserialize<PreislisteDaten>(Beispiel, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    [Fact]
    public void Stufe_und_Volumen_ergeben_die_Grundposition_und_die_abhaengige_Einrichtung()
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 5000 });

        Assert.Empty(e.Hinweise);
        Assert.Collection(e.Positionen,
            grund =>
            {
                Assert.Equal("saas.mittel.5000", grund.Schluessel);
                Assert.Equal("Prüfsoft MITTEL", grund.Bezeichnung);
                Assert.Equal("bis 5.000 Stammdaten", grund.Zusatz);
                Assert.Equal(50m, grund.Einzelpreis);
                Assert.Equal(KatalogAbrechnung.Monatlich, grund.Abrechnung);
                Assert.False(grund.Abhaengig);
            },
            einrichtung =>
            {
                Assert.Equal("setup.mittel", einrichtung.Schluessel);
                Assert.Equal(Angebotskatalog.NameEinrichtung, einrichtung.Bezeichnung);
                Assert.Equal(300m, einrichtung.Einzelpreis);
                Assert.Equal(KatalogAbrechnung.Einmalig, einrichtung.Abrechnung);
                Assert.True(einrichtung.Abhaengig);
            });
        Assert.Equal(50m, e.SummeMonat);
        Assert.Equal(600m, e.SummeJahr);
        Assert.Equal(300m, e.SummeEinmalig);
        Assert.False(e.OhneFestenPreis);
    }

    [Fact]
    public void Einrichtung_fuer_0_Euro_kommt_nicht_aufs_Angebot()
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "klein", Stammdaten = 1000 });

        Assert.Single(e.Positionen);
        Assert.Equal(0m, e.SummeEinmalig);
    }

    [Fact]
    public void Volumen_das_es_in_der_Stufe_nicht_gibt_wird_gemeldet_statt_gerechnet()
    {
        Assert.Equal([1000L], Angebotskatalog.VolumenFuer(P, "klein").Select(v => v.Stammdaten));

        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "klein", Stammdaten = 5000 });

        Assert.Empty(e.Positionen);
        Assert.Contains(e.Hinweise, h => h.Contains("KLEIN gibt es nicht mit 5.000 Stammdaten"));
    }

    [Fact]
    public void Preis_auf_Anfrage_bleibt_Text_und_macht_die_Summe_unvollstaendig()
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "gross", Stammdaten = 100000 });

        Assert.All(e.Positionen, x => Assert.Null(x.Einzelpreis));
        Assert.Equal("auf Anfrage", e.Positionen[0].PreisText);
        Assert.Equal("bis 100.000 Stammdaten", e.Positionen[0].Zusatz);
        Assert.Equal(Angebotskatalog.NameEinrichtung, e.Positionen[1].Bezeichnung);
        Assert.True(e.OhneFestenPreis);
        Assert.Equal(0m, e.SummeMonat);
    }

    [Fact]
    public void Addon_bringt_seine_Einrichtung_mit_und_ist_erst_ab_seiner_Stufe_zu_haben()
    {
        var mittel = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 1000, Addons = ["api", "monitor"] });
        Assert.Contains(mittel.Positionen, x => x.Schluessel == "addon.api" && x.Einzelpreis == 15m);
        Assert.Contains(mittel.Positionen, x => x.Schluessel == "addon.api.einrichtung" && x.Abhaengig && x.Einzelpreis == 100m);
        Assert.Contains(mittel.Positionen, x => x.Schluessel == "addon.monitor");
        Assert.DoesNotContain(mittel.Positionen, x => x.Schluessel == "addon.monitor.einrichtung");
        Assert.Equal(20m + 15m + 5m, mittel.SummeMonat);
        Assert.Equal(300m + 100m, mittel.SummeEinmalig);

        var klein = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "klein", Stammdaten = 1000, Addons = ["api"] });
        Assert.DoesNotContain(klein.Positionen, x => x.Schluessel.StartsWith("addon."));
        Assert.Contains(klein.Hinweise, h => h == "Schnittstelle gibt es erst ab MITTEL.");
    }

    [Theory]
    [InlineData(1, 9)]
    // Es zählen alle Benutzer, auch die 3 enthaltenen: 1 zusätzlicher = 4 gesamt (Staffel 1–4), 2 zusätzliche = 5 gesamt (Staffel 5+)
    [InlineData(2, 6)]
    [InlineData(5, 6)]
    [InlineData(40, 6)]
    public void Zusaetzliche_Benutzer_kosten_alle_den_Preis_ihrer_Staffel(int anzahl, decimal jeBenutzer)
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 1000, ZusatzBenutzer = anzahl });

        var benutzer = Assert.Single(e.Positionen, x => x.Schluessel == "benutzer");
        Assert.Equal(anzahl, benutzer.Menge);
        Assert.Equal(jeBenutzer, benutzer.Einzelpreis);
        Assert.Equal(anzahl * jeBenutzer, benutzer.Gesamt);
    }

    [Fact]
    public void Benutzer_Pauschale_gilt_nur_in_ihrer_Stufe_und_ersetzt_die_Staffel()
    {
        var gross = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "gross", Stammdaten = 5000, BenutzerPauschale = "Unlimited", ZusatzBenutzer = 7 });
        Assert.Contains(gross.Positionen, x => x.Schluessel == "benutzer.unlimited" && x.Einzelpreis == 99m);
        Assert.DoesNotContain(gross.Positionen, x => x.Schluessel == "benutzer");

        var mittel = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 5000, BenutzerPauschale = "Unlimited" });
        Assert.Contains(mittel.Hinweise, h => h.Contains("nur in GROSS"));
    }

    [Fact]
    public void Sanktionslisten_Pakete_zaehlen_mit_ihrer_Anzahl()
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl
        {
            Stufe = "mittel", Stammdaten = 1000,
            Pakete = [new("europa"), new("einzelliste", 3)],
        });

        Assert.Contains(e.Positionen, x => x.Schluessel == "paket.europa" && x.Zusatz == "X, Y" && x.Gesamt == 7m);
        Assert.Contains(e.Positionen, x => x.Schluessel == "paket.einzelliste" && x.Menge == 3 && x.Gesamt == 6m);
    }

    [Fact]
    public void WorldCheck_zum_SaaS_erst_ab_seiner_Stufe_und_allein_ohne_Stufe()
    {
        var wahl = new KatalogAuswahl { Stufe = "mittel", Stammdaten = 1000, WorldcheckPaket = "so", WorldcheckStammdaten = 1000 };

        var mittel = Angebotskatalog.Berechnen(P, wahl);
        Assert.Contains(mittel.Positionen, x => x.Schluessel == "worldcheck.so.1000" && x.Einzelpreis == 40m);

        var klein = Angebotskatalog.Berechnen(P, wahl with { Stufe = "klein" });
        Assert.DoesNotContain(klein.Positionen, x => x.Schluessel.StartsWith("worldcheck."));
        Assert.Contains(klein.Hinweise, h => h == "World-Check gibt es erst ab MITTEL.");

        var allein = Angebotskatalog.Berechnen(P, new KatalogAuswahl
        {
            Vorlage = Angebotskatalog.VorlageWorldcheck, WorldcheckPaket = "so", WorldcheckStammdaten = 1000,
        });
        var position = Assert.Single(allein.Positionen);
        Assert.Equal("World-Check Sanctions Only", position.Bezeichnung);
        Assert.Empty(allein.Hinweise);
    }

    [Fact]
    public void Ohne_Markierung_sagt_der_Katalog_was_fehlt()
    {
        Assert.Equal(["Bitte eine Stufe markieren."], Angebotskatalog.Berechnen(P, new KatalogAuswahl()).Hinweise);
        Assert.Equal(["Bitte das Stammdaten-Volumen markieren."],
            Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel" }).Hinweise);
        Assert.Equal(["Bitte ein World-Check-Paket markieren."],
            Angebotskatalog.Berechnen(P, new KatalogAuswahl { Vorlage = Angebotskatalog.VorlageWorldcheck }).Hinweise);
    }

    /// <summary>Die Nachschaltseiten umranden rot, was im Angebot steht — gelesen aus den Schlüsseln der Positionen.</summary>
    [Fact]
    public void Markierung_wird_aus_den_Schluesseln_der_Positionen_gelesen()
    {
        var m = KatalogMarkierung.Aus(
        [
            ("saas.professional.5000", 1m), ("setup.professional", 1m), ("addon.rest-api", 1m), ("addon.rest-api.einrichtung", 1m),
            ("paket.europa", 1m), ("benutzer", 6m), ("worldcheck.full-file.15000", 1m), (null, 1m), ("frei erfunden", 2m),
        ]);

        Assert.Equal("professional", m.Stufe);
        Assert.Equal(5000, m.Stammdaten);
        Assert.Equal(["rest-api"], m.Addons);
        Assert.Equal(["europa"], m.Pakete);
        Assert.Equal(6, m.ZusatzBenutzer);
        Assert.False(m.BenutzerPauschale);
        Assert.Equal("full-file", m.WorldcheckPaket);
        Assert.Equal(15000, m.WorldcheckStammdaten);
        Assert.True(KatalogMarkierung.Aus([("benutzer.unlimited", 1m)]).BenutzerPauschale);
        Assert.Null(KatalogMarkierung.Aus([]).Stufe);
    }

    /// <summary>Was die Stufe schon mitbringt, wird nicht angeboten — erkannt am Preis 0 oder am Hinweis der Preisliste.</summary>
    [Fact]
    public void Inklusive_Addons_kommen_nicht_aufs_Angebot()
    {
        const string json = """
            {
              "schema": "rausoft.preisliste/1", "produkt": "Prüfsoft", "version": 1, "stand": "2026-10",
              "stufen": [ { "schluessel": "starter", "name": "STARTER", "merkmale": [] },
                          { "schluessel": "professional", "name": "PROFESSIONAL", "merkmale": [] },
                          { "schluessel": "enterprise", "name": "ENTERPRISE", "merkmale": [] } ],
              "volumenstufen": [ { "stammdaten": 1000, "preise": { "starter": 10, "professional": 20, "enterprise": 30 } } ],
              "addons": [
                { "schluessel": "api", "name": "API", "verfuegbarAb": "professional", "preisMonat": 0, "verfuegbarkeitHinweis": "ab PROFESSIONAL inklusive, im STARTER nicht buchbar" },
                { "schluessel": "erp", "name": "ERP", "verfuegbarAb": "starter", "preisMonat": 49, "verfuegbarkeitHinweis": "in PROFESSIONAL/ENTERPRISE inklusive" },
                { "schluessel": "extra", "name": "Extra", "verfuegbarAb": "professional", "preisMonat": 99, "verfuegbarkeitHinweis": "ab PROFESSIONAL inklusive" },
                { "schluessel": "mandant", "name": "Mandant", "verfuegbarAb": "professional", "preisMonat": 99 }
              ]
            }
            """;
        var p = JsonSerializer.Deserialize<PreislisteDaten>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        bool Inklusive(string addon, string stufe) => Angebotskatalog.Inklusive(p, p.Addons.Single(a => a.Schluessel == addon), stufe);

        // In STARTER gibt es die API gar nicht — „inklusive“ ist sie dort nicht
        Assert.False(Inklusive("api", "starter"));
        Assert.True(Inklusive("api", "professional"));
        Assert.False(Inklusive("erp", "starter"));
        Assert.True(Inklusive("erp", "professional"));
        Assert.True(Inklusive("erp", "enterprise"));
        // „ab PROFESSIONAL inklusive“ gilt auch für die höhere Stufe
        Assert.True(Inklusive("extra", "enterprise"));
        Assert.False(Inklusive("mandant", "professional"));

        var starter = Angebotskatalog.Berechnen(p, new KatalogAuswahl { Stufe = "starter", Stammdaten = 1000, Addons = ["erp"] });
        Assert.Contains(starter.Positionen, x => x.Schluessel == "addon.erp" && x.Einzelpreis == 49m);

        var professional = Angebotskatalog.Berechnen(p, new KatalogAuswahl { Stufe = "professional", Stammdaten = 1000, Addons = ["erp", "api", "mandant"] });
        Assert.DoesNotContain(professional.Positionen, x => x.Schluessel is "addon.erp" or "addon.api");
        Assert.Contains(professional.Positionen, x => x.Schluessel == "addon.mandant");
        Assert.Contains("ERP ist in PROFESSIONAL schon enthalten.", professional.Hinweise);
    }

    [Fact]
    public void Erweiterung_bringt_nur_was_dazukommt_ohne_Grundposition_und_Schulung()
    {
        // Upsell: Die Stufe sagt, was der Kunde hat — auch ohne Volumen kein Hinweis und keine Grundposition
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 1000, Addons = ["api", "monitor"], NurZusatz = true });

        Assert.Empty(e.Hinweise);
        Assert.DoesNotContain(e.Positionen, x => x.Schluessel.StartsWith("saas.") || x.Schluessel.StartsWith("setup."));
        Assert.Contains(e.Positionen, x => x.Schluessel == "addon.api");
        Assert.Contains(e.Positionen, x => x.Schluessel == "addon.api.einrichtung");
        Assert.Equal(15m + 5m, e.SummeMonat);
        Assert.Equal(100m, e.SummeEinmalig);

        var ohneVolumen = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Addons = ["monitor"], NurZusatz = true });
        Assert.Empty(ohneVolumen.Hinweise);
        Assert.Single(ohneVolumen.Positionen);

        // Verfügbarkeit hängt weiter an der Stufe des Kunden
        var klein = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "klein", Addons = ["api"], NurZusatz = true });
        Assert.Empty(klein.Positionen);
        Assert.Contains(klein.Hinweise, h => h == "Schnittstelle gibt es erst ab MITTEL.");

        var ohneStufe = Angebotskatalog.Berechnen(P, new KatalogAuswahl { NurZusatz = true });
        Assert.Contains("Bitte die Stufe markieren, die der Kunde hat.", ohneStufe.Hinweise);
    }

    [Fact]
    public void Benutzer_Position_nennt_Gesamtzahl_und_Enthaltene()
    {
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl { Stufe = "mittel", Stammdaten = 1000, ZusatzBenutzer = 2 });
        var benutzer = Assert.Single(e.Positionen, x => x.Schluessel == "benutzer");
        Assert.Equal("Staffel 5+: 5 Benutzer gesamt, davon 3 enthalten", benutzer.Zusatz);
        Assert.Equal(2m, benutzer.Menge);
    }

    [Fact]
    public void Erweiterung_mit_anderem_Volumen_ist_ein_Wechsel_der_Grundposition_ohne_Schulung()
    {
        var gleich = Angebotskatalog.Berechnen(P, new KatalogAuswahl
            { Stufe = "mittel", Stammdaten = 1000, NurZusatz = true, BisherGrund = "saas.mittel.1000", Addons = ["monitor"] });
        Assert.DoesNotContain(gleich.Positionen, x => x.Schluessel.StartsWith("saas."));

        var wechsel = Angebotskatalog.Berechnen(P, new KatalogAuswahl
            { Stufe = "mittel", Stammdaten = 5000, NurZusatz = true, BisherGrund = "saas.mittel.1000" });
        Assert.Empty(wechsel.Hinweise);
        var grund = Assert.Single(wechsel.Positionen);
        Assert.Equal("saas.mittel.5000", grund.Schluessel);
        Assert.Equal(50m, grund.Einzelpreis);
        // Keine Schulung beim Wechsel: Der Kunde ist längst eingerichtet
        Assert.DoesNotContain(wechsel.Positionen, x => x.Schluessel.StartsWith("setup."));
    }

    [Fact]
    public void Erweiterung_um_Benutzer_zaehlt_den_Bestand_mit_und_ersetzt_die_Position()
    {
        // Kunde hat 3 enthaltene und 1 zusätzlichen (Staffel 1–4 zu 9). Einer mehr: 5 gesamt, Staffel 5+ zu 6 — für beide zusätzlichen
        var e = Angebotskatalog.Berechnen(P, new KatalogAuswahl
            { Stufe = "mittel", NurZusatz = true, BisherGrund = "saas.mittel.1000", BisherBenutzer = 1, ZusatzBenutzer = 1 });

        var benutzer = Assert.Single(e.Positionen);
        Assert.Equal("benutzer", benutzer.Schluessel);
        Assert.Equal(2m, benutzer.Menge);
        Assert.Equal(6m, benutzer.Einzelpreis);
    }
}
