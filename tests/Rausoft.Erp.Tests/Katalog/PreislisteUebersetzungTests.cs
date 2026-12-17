using System.Text.Json;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Tests.Katalog;

/// <summary>Übersetzt werden nur Kundentexte; die Übersetzung hängt am deutschen Text. Platzhalterpreise.</summary>
public class PreislisteUebersetzungTests
{
    private const string Beispiel = """
        {
          "schema": "rausoft.preisliste/1", "produkt": "Prüfsoft", "version": 1, "stand": "2026-10",
          "konditionen": "Alle Preise pro Monat.",
          "stufen": [
            { "schluessel": "klein", "name": "KLEIN", "setupEinmalig": 300, "setupHinweis": "ein Termin", "setupHinweisIntern": "GEHEIM",
              "inklusiveBenutzer": 3,
              "merkmale": [ { "text": "Drei Benutzer", "enthalten": true }, { "text": "GEHEIM", "enthalten": true, "sichtbarkeit": "intern" } ] }
          ],
          "volumenstufen": [ { "stammdaten": 5000, "label": "5.000", "preise": { "klein": 50 } },
                             { "stammdaten": 10000000, "label": "ab 10 Mio", "preise": { "klein": "auf Anfrage" } } ],
          "addons": [ { "schluessel": "api", "name": "Schnittstelle", "beschreibung": "Anbindung", "preisMonat": 15, "einrichtungEinmalig": 100, "hinweisIntern": "GEHEIM" },
                      { "schluessel": "x", "name": "GEHEIM", "sichtbarkeit": "intern" } ],
          "sanktionslistenPakete": { "standardlisten": ["A"], "pakete": [ { "schluessel": "europa", "name": "Nationale Listen", "preisMonat": 7, "listen": ["X"] } ] },
          "benutzerStaffel": { "hinweis": "Drei Benutzer", "stufen": [ { "von": 1, "bis": null, "preisProBenutzerMonat": 9.5 } ],
                               "verkaufshilfen": [ { "text": "GEHEIM", "sichtbarkeit": "intern" } ] },
          "worldcheck": { "beschreibung": "GEHEIM", "pakete": [ { "schluessel": "so", "name": "Sanctions Only", "untertitel": "GEHEIM", "staffel": [] } ], "regeln": ["GEHEIM"] },
          "vertriebshinweise": [ { "titel": "GEHEIM", "text": "GEHEIM" } ],
          "sicherheit": [ { "thema": "Cloud", "textExtern": "In Deutschland.", "textIntern": "GEHEIM" } ],
          "warumIdprove": [ { "titel": "Planbar", "text": "Fester Preis." } ],
          "onprem": { "text": "Auch vor Ort." }
        }
        """;

    private static readonly PreislisteDaten P =
        JsonSerializer.Deserialize<PreislisteDaten>(Beispiel, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    [Fact]
    public void Gesammelt_werden_nur_Kundentexte_jeder_einmal()
    {
        var texte = PreislisteTexte.Sammeln(P).Select(t => t.Text).ToList();

        Assert.DoesNotContain(texte, t => t.Contains("GEHEIM"));
        Assert.Equal(texte.Count, texte.Distinct().Count());
        // „Drei Benutzer“ steht als Merkmal und als Hinweis der Staffel — ein Eintrag genügt
        Assert.Single(texte, t => t == "Drei Benutzer");
        Assert.Contains("Alle Preise pro Monat.", texte);
        Assert.Contains("ein Termin", texte);
        Assert.Contains("Schnittstelle", texte);
        Assert.Contains("Anbindung", texte);
        Assert.Contains("Nationale Listen", texte);
        Assert.Contains("In Deutschland.", texte);
        Assert.Contains("Fester Preis.", texte);
        Assert.Contains("Auch vor Ort.", texte);
        // Labels mit Buchstaben ja, reine Zahlen nicht — die setzt das Angebot selbst
        Assert.Contains("ab 10 Mio", texte);
        Assert.DoesNotContain("5.000", texte);
    }

    [Fact]
    public void Schluessel_uebersteht_Zeilenenden_und_Raender()
    {
        Assert.Equal(PreislisteTexte.Schluessel("Zeile eins\nZeile zwei"), PreislisteTexte.Schluessel("  Zeile eins\r\nZeile zwei \r\n"));
        Assert.NotEqual(PreislisteTexte.Schluessel("Anbindung"), PreislisteTexte.Schluessel("anbindung"));
        Assert.Equal(64, PreislisteTexte.Schluessel("x").Length);
    }

    [Fact]
    public void Uebersetzer_nimmt_die_englische_Fassung_und_sonst_den_deutschen_Text()
    {
        var u = new Uebersetzer(new Dictionary<string, string> { [PreislisteTexte.Schluessel("Anbindung")] = "Integration" });

        Assert.Equal("Integration", u.Text("Anbindung"));
        Assert.Equal("Integration", u.Text(" Anbindung\r\n"));
        Assert.Equal("Schnittstelle", u.Text("Schnittstelle"));
        Assert.Equal("5,000", u.Zahl(5000));
        Assert.Equal("1,290 €", u.Preis(new PreisWert(1290m, null)));
        Assert.Equal("19.80 €", u.Preis(new PreisWert(19.8m, null)));
        Assert.Equal("25.00 €", u.Preis(new PreisWert(25m, null), 2));

        Assert.Equal("Anbindung", Uebersetzer.Deutsch.Text("Anbindung"));
        Assert.Equal("5.000", Uebersetzer.Deutsch.Zahl(5000));
        Assert.Equal("1.290 €", Uebersetzer.Deutsch.Preis(new PreisWert(1290m, null)));
        Assert.Equal("auf Anfrage", Uebersetzer.Deutsch.Preis(new PreisWert(null, "auf Anfrage")));
    }

    [Fact]
    public void Englisches_Angebot_bekommt_englische_Positionen_bei_gleichen_Schluesseln_und_Preisen()
    {
        var u = new Uebersetzer(new Dictionary<string, string>
        {
            [PreislisteTexte.Schluessel("Schnittstelle")] = "Interface",
            [PreislisteTexte.Schluessel("ein Termin")] = "one session",
        });
        var auswahl = new KatalogAuswahl
        {
            Stufe = "klein", Stammdaten = 5000, ZusatzBenutzer = 2, Addons = ["api"], Pakete = [new("europa")],
            WorldcheckPaket = null,
        };

        var de = Angebotskatalog.Berechnen(P, auswahl);
        var en = Angebotskatalog.Berechnen(P, auswahl, u);

        Assert.Equal(de.Positionen.Select(p => (p.Schluessel, p.Einzelpreis, p.Menge)), en.Positionen.Select(p => (p.Schluessel, p.Einzelpreis, p.Menge)));
        Assert.Equal("up to 5,000 master data records", en.Positionen.Single(p => p.Schluessel == "saas.klein.5000").Zusatz);
        Assert.Equal("bis 5.000 Stammdaten", de.Positionen.Single(p => p.Schluessel == "saas.klein.5000").Zusatz);
        var setup = en.Positionen.Single(p => p.Schluessel == "setup.klein");
        Assert.Equal("Training incl. setup", setup.Bezeichnung);
        Assert.Equal("one session", setup.Zusatz);
        Assert.Equal("Interface", en.Positionen.Single(p => p.Schluessel == "addon.api").Bezeichnung);
        Assert.Equal("Setup Interface", en.Positionen.Single(p => p.Schluessel == "addon.api.einrichtung").Bezeichnung);
        Assert.Equal("Additional users", en.Positionen.Single(p => p.Schluessel == "benutzer").Bezeichnung);
        Assert.Equal("Tier 1+: 5 users in total, 3 of them included", en.Positionen.Single(p => p.Schluessel == "benutzer").Zusatz);
        // Ohne Übersetzung im Wiki bleibt der deutsche Name stehen
        Assert.Equal("Sanctions lists: Nationale Listen", en.Positionen.Single(p => p.Schluessel == "paket.europa").Bezeichnung);
    }
}
