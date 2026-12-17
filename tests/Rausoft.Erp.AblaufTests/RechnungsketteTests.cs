using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.AblaufTests;

[CollectionDefinition(Name)]
public class AblaufSammlung : ICollectionFixture<Testumgebung>
{
    public const string Name = "Ablauf";
}

/// <summary>
/// Die Rechnungskette als Ganzes über die Schnittstelle der API: Angebot → Bestellung → Abo →
/// Rechnungslauf → Festschreiben → Gutschrift/Storno → PDF, ZUGFeRD und XRechnung. Jeder Test legt
/// seinen eigenen erfundenen Kunden an und prüft nur dessen Belege — der Rechnungslauf rechnet immer
/// für alle, deshalb laufen die Tests nacheinander und verlassen sich nicht auf eine Reihenfolge.
/// </summary>
[Collection(AblaufSammlung.Name)]
public class RechnungsketteTests(Testumgebung t)
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    private static AngebotPositionDaten Laufend(string name, decimal preisJeMonat) => new(null, name, null, 1, preisJeMonat, false, null);

    private static AngebotPositionDaten Einmalig(string name, decimal menge, decimal preis, decimal rabattProzent = 0) =>
        new(null, name, null, menge, preis, true, null, rabattProzent > 0 ? "prozent" : "", rabattProzent);

    /// <summary>Freies Angebot mit den Positionen anlegen und speichern.</summary>
    private async Task<int> AngebotAsync(int kundeId, string steuerfall, string sprache, params AngebotPositionDaten[] positionen)
    {
        var id = await t.SendeAsync<int>(HttpMethod.Post, "api/eigene-angebote", new AngebotAnlegen(kundeId, null, null, sprache));
        var a = await t.HoleAsync<AngebotDetail>($"api/eigene-angebote/{id}");
        await t.SendeAsync(HttpMethod.Put, $"api/eigene-angebote/{id}", new AngebotSpeichern(
            sprache, a.Angebotsdatum, a.GueltigBis, a.VerkaeuferId, null, 15, steuerfall, "monat", false, null, positionen.ToList()));
        return id;
    }

    /// <returns>Id des Abos — 0 beim Einmalangebot.</returns>
    private Task<int> BestellenAsync(int angebotId, string? bestellnummer = "PO-1") =>
        t.SendeAsync<int>(HttpMethod.Post, $"api/eigene-angebote/{angebotId}/bestellt", new AngebotBestellt(bestellnummer, false, "automatisch", Heute));

    private Task<int> LaufAsync(DateOnly stichtag) => t.SendeAsync<int>(HttpMethod.Post, "api/rechnungslauf", new RechnungslaufStarten(stichtag));

    private Task FestschreibenAsync(int lauf) => t.SendeAsync(HttpMethod.Post, $"api/rechnungslauf/{lauf}/festschreiben");

    private async Task<List<RechnungAnsicht>> VorschauAsync(int kundeId, DateOnly stichtag) =>
        (await t.HoleAsync<RechnungslaufVorschau>($"api/rechnungslauf/vorschau?stichtag={stichtag:yyyy-MM-dd}")).Rechnungen.Where(r => r.KundeId == kundeId).ToList();

    /// <summary>Belege des Kunden, jüngster zuerst.</summary>
    private Task<List<RechnungKurz>> BelegeAsync(int kundeId) => t.HoleAsync<List<RechnungKurz>>($"api/rechnungen?kundeId={kundeId}");

    private Task<RechnungAnsicht> BelegAsync(int id) => t.HoleAsync<RechnungAnsicht>($"api/rechnungen/{id}");

    private static int LaufendeNr(string kennung) => int.Parse(kennung[(kennung.LastIndexOf('-') + 1)..]);

    [Fact]
    public async Task Abo_wird_berechnet_festgeschrieben_und_gutgeschrieben()
    {
        var kunde = await t.KundeAnlegenAsync("Ablauf Abo GmbH");
        var angebot = await AngebotAsync(kunde, "inland", "de", Laufend("Lizenz", 100m), Einmalig("Schulung", 1, 500m));
        var abo = await BestellenAsync(angebot);
        Assert.True(abo > 0);

        // Vorschau: erste Rechnung mit dem ersten Jahr im Voraus und der einmaligen Position
        var vorschau = Assert.Single(await VorschauAsync(kunde, Heute));
        Assert.Equal((1700m, 323m, 2023m, 2), (vorschau.Netto, vorschau.Steuer, vorschau.Brutto, vorschau.Zeilen.Count));
        Assert.Equal("PO-1", vorschau.Bestellnummer);

        // Lauf: Probe-Rechnung ohne Nummer, das Abo ist ein Jahr berechnet
        var lauf = await LaufAsync(Heute);
        var entwurf = Assert.Single(await BelegeAsync(kunde));
        Assert.StartsWith("Probe-Rechnung", entwurf.Kennung);
        Assert.False(entwurf.Festgeschrieben);
        Assert.Equal(Heute.AddMonths(12).AddDays(-1), (await t.HoleAsync<AboDetail>($"api/abos/{abo}")).AbgerechnetBis);

        // Zurücknehmen stellt das Abo wieder her — danach lässt sich neu rechnen
        await t.SendeAsync(HttpMethod.Delete, $"api/rechnungslauf/{lauf}");
        Assert.Empty(await BelegeAsync(kunde));
        Assert.Null((await t.HoleAsync<AboDetail>($"api/abos/{abo}")).AbgerechnetBis);
        Assert.Single(await VorschauAsync(kunde, Heute));

        // Festschreiben vergibt die Nummer und sperrt das Zurücknehmen
        lauf = await LaufAsync(Heute);
        await FestschreibenAsync(lauf);
        var rechnung = await BelegAsync(Assert.Single(await BelegeAsync(kunde)).Id);
        Assert.Matches($@"^PROBE-{Heute.Year}-\d{{4}}$", rechnung.Kennung);
        Assert.NotNull(rechnung.FestgeschriebenAm);
        Assert.True(rechnung.Probe);
        Assert.Contains("festgeschrieben", await t.AbgelehntAsync(HttpMethod.Delete, $"api/rechnungslauf/{lauf}"));
        await t.AbgelehntAsync(HttpMethod.Post, $"api/rechnungslauf/{lauf}/festschreiben");

        // Gutschrift über einen Teil der Schulung: eigener Beleg mit der nächsten Nummer und Bezug
        var schulung = rechnung.Zeilen.Single(z => z.Art == "einmalig");
        await t.AbgelehntAsync(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/gutschrift",
            new RechnungGutschreiben(null, [new(schulung.Nr, 200m)]));                       // ohne Grund
        var gutschrift = await BelegAsync(await t.SendeAsync<int>(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/gutschrift",
            new RechnungGutschreiben("Kulanz", [new(schulung.Nr, 200m)])));
        Assert.Equal(("gutschrift", -200m, -38m, -238m), (gutschrift.Art, gutschrift.Netto, gutschrift.Steuer, gutschrift.Brutto));
        Assert.Equal((rechnung.Id, rechnung.Kennung, "Kulanz"), (gutschrift.BezugId!.Value, gutschrift.BezugKennung, gutschrift.Grund));
        Assert.Equal(LaufendeNr(rechnung.Kennung) + 1, LaufendeNr(gutschrift.Kennung));
        Assert.NotNull(gutschrift.FestgeschriebenAm);

        // Mehr als der Rest geht nicht; nach einer Gutschrift auch kein Storno mehr
        var lizenz = rechnung.Zeilen.Single(z => z.Art == "laufend");
        await t.AbgelehntAsync(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/gutschrift",
            new RechnungGutschreiben("zu viel", [new(lizenz.Nr, 1200m), new(schulung.Nr, 500m)]));
        await t.AbgelehntAsync(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/storno", new RechnungStornieren("geht nicht", false));
        rechnung = await BelegAsync(rechnung.Id);
        Assert.Equal((1500m, 1, false), (rechnung.Rest, rechnung.Belege!.Count, rechnung.Storniert));

        // Am selben Tag gibt es für diesen Kunden nichts mehr zu berechnen
        Assert.Empty(await VorschauAsync(kunde, Heute));
    }

    [Fact]
    public async Task Einmalangebot_wird_berechnet_storniert_und_neu_berechnet()
    {
        var kunde = await t.KundeAnlegenAsync("Ablauf Einmal GmbH", "AT", "ATU12345678");
        var angebot = await AngebotAsync(kunde, "eu", "en", Einmalig("Workshop", 2, 400m, rabattProzent: 10));
        Assert.Equal(0, await BestellenAsync(angebot, "PO-EN"));

        // Kein Abo — der Lauf stellt die Positionen einmal in Rechnung, der Rabatt als eigene Zeile
        var vorschau = Assert.Single(await VorschauAsync(kunde, Heute));
        Assert.Equal((null, 720m, 0m, 2, "PO-EN"), (vorschau.AboId, vorschau.Netto, vorschau.Steuer, vorschau.Zeilen.Count, vorschau.Bestellnummer));
        await FestschreibenAsync(await LaufAsync(Heute));
        var rechnung = await BelegAsync(Assert.Single(await BelegeAsync(kunde)).Id);
        Assert.Equal(("en", "eu", angebot, true), (rechnung.Sprache, rechnung.Steuerfall, rechnung.AngebotId!.Value, rechnung.NeuBerechnenMoeglich));
        Assert.Empty(await VorschauAsync(kunde, Heute));
        await t.AbgelehntAsync(HttpMethod.Delete, $"api/eigene-angebote/{angebot}/bestellt");   // steht schon auf einer Rechnung

        // Storno mit „neu berechnen“: Gegenbeleg, und das Angebot steht wieder zur Berechnung an
        var storno = await BelegAsync(await t.SendeAsync<int>(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/storno",
            new RechnungStornieren("falsche Bestellnummer", true)));
        Assert.Equal(("storno", -720m, rechnung.Id), (storno.Art, storno.Netto, storno.BezugId!.Value));
        Assert.Equal(new[] { -2m, -1m }, storno.Zeilen.Select(z => z.Menge));                     // Menge mit Minus
        Assert.True((await BelegAsync(rechnung.Id)).Storniert);
        Assert.Single(await VorschauAsync(kunde, Heute));
        await t.AbgelehntAsync(HttpMethod.Post, $"api/rechnungen/{rechnung.Id}/storno", new RechnungStornieren(null, false));

        // Aufräumen wie im Probebetrieb: Rechnung samt Storno löschen, Bestellung zurücknehmen, Angebot löschen
        await t.SendeAsync(HttpMethod.Delete, $"api/rechnungen/{rechnung.Id}");
        Assert.Empty(await BelegeAsync(kunde));
        await t.SendeAsync(HttpMethod.Delete, $"api/eigene-angebote/{angebot}/bestellt");
        Assert.Empty(await VorschauAsync(kunde, Heute));
        await t.SendeAsync(HttpMethod.Delete, $"api/eigene-angebote/{angebot}");
    }

    [Fact]
    public async Task Rechnung_kommt_als_ZUGFeRD_PDF_und_als_XRechnung()
    {
        var kunde = await t.KundeAnlegenAsync("Ablauf Behörde", rechnungsMail: "rechnung@behoerde.example");
        await BestellenAsync(await AngebotAsync(kunde, "inland", "de", Laufend("Lizenz", 100m)));
        await FestschreibenAsync(await LaufAsync(Heute));
        var rechnung = await BelegAsync(Assert.Single(await BelegeAsync(kunde)).Id);
        Assert.Empty(rechnung.ERechnungFehlt!);

        // PDF/A-3 mit eingebettetem Rechnungs-XML
        var pdf = Encoding.Latin1.GetString(await t.Api.GetByteArrayAsync($"api/rechnungen/{rechnung.Id}/pdf"));
        Assert.StartsWith("%PDF", pdf);
        Assert.Contains("factur-x.xml", pdf);
        Assert.Contains("pdfaid:part>3", pdf);

        // Das XML allein: Nummer, Belegart, Kunde, Lieferdatum = Beginn des Zeitraums
        var xml = XDocument.Parse(await t.Api.GetStringAsync($"api/rechnungen/{rechnung.Id}/xml")).Root!;
        Assert.Equal(rechnung.Kennung, xml.Descendants(Ram + "ID").Skip(1).First().Value);
        Assert.Equal("380", xml.Descendants(Ram + "TypeCode").First().Value);
        Assert.Equal("Ablauf Behörde", xml.Descendants(Ram + "BuyerTradeParty").Single().Element(Ram + "Name")!.Value);
        Assert.Equal(Heute.ToString("yyyyMMdd"), xml.Descendants(Ram + "ActualDeliverySupplyChainEvent").Single().Value.Trim());
        Assert.Equal("1428.00", xml.Descendants(Ram + "GrandTotalAmount").Single().Value);

        // XRechnung gibt es erst mit Leitweg-ID am Kunden
        Assert.Null(rechnung.LeitwegId);
        Assert.Contains("Leitweg-ID", await t.AbgelehntAsync(HttpMethod.Get, $"api/rechnungen/{rechnung.Id}/xrechnung"));
        await t.AbgelehntAsync(HttpMethod.Put, $"api/kunden/{kunde}/leitweg-id", new LeitwegIdAenderung("991 12345/67"));
        await t.SendeAsync(HttpMethod.Put, $"api/kunden/{kunde}/leitweg-id", new LeitwegIdAenderung("991-12345-67"));
        rechnung = await BelegAsync(rechnung.Id);
        Assert.Equal("991-12345-67", rechnung.LeitwegId);
        Assert.Empty(rechnung.XRechnungFehlt!);
        var xrechnung = XDocument.Parse(await t.Api.GetStringAsync($"api/rechnungen/{rechnung.Id}/xrechnung")).Root!;
        Assert.EndsWith("xrechnung_3.0", xrechnung.Descendants(Ram + "GuidelineSpecifiedDocumentContextParameter").Single().Value.Trim());
        Assert.Equal("991-12345-67", xrechnung.Descendants(Ram + "BuyerReference").Single().Value);
        Assert.Equal("rechnung@behoerde.example", xrechnung.Descendants(Ram + "BuyerTradeParty").Single().Descendants(Ram + "URIID").Single().Value);
    }

    [Fact]
    public async Task Reverse_Charge_ohne_USt_IdNr_ergibt_PDF_ohne_XML_und_einen_Hinweis()
    {
        var kunde = await t.KundeAnlegenAsync("Ablauf EU ohne Nummer", "AT");
        await BestellenAsync(await AngebotAsync(kunde, "eu", "de", Einmalig("Workshop", 1, 400m)));
        await LaufAsync(Heute);
        var rechnung = await BelegAsync(Assert.Single(await BelegeAsync(kunde)).Id);

        Assert.Contains("USt-IdNr.", Assert.Single(rechnung.ERechnungFehlt!));
        await t.AbgelehntAsync(HttpMethod.Get, $"api/rechnungen/{rechnung.Id}/xml");
        var pdf = Encoding.Latin1.GetString(await t.Api.GetByteArrayAsync($"api/rechnungen/{rechnung.Id}/pdf"));
        Assert.StartsWith("%PDF", pdf);
        Assert.DoesNotContain("factur-x.xml", pdf);

        // Die Sprache lässt sich bis zum Festschreiben umstellen — danach nicht mehr
        await t.SendeAsync(HttpMethod.Put, $"api/rechnungen/{rechnung.Id}/sprache", new RechnungSpracheDaten("en"));
        Assert.Equal("en", (await BelegAsync(rechnung.Id)).Sprache);
        await FestschreibenAsync(rechnung.LaufId!.Value);
        await t.AbgelehntAsync(HttpMethod.Put, $"api/rechnungen/{rechnung.Id}/sprache", new RechnungSpracheDaten("de"));
    }

    [Fact]
    public async Task Verlaengerung_im_naechsten_Jahr_bekommt_neuen_Zeitraum_und_die_Nummer_des_Jahres()
    {
        var kunde = await t.KundeAnlegenAsync("Ablauf Verlängerung GmbH");
        var abo = await BestellenAsync(await AngebotAsync(kunde, "inland", "de", Laufend("Lizenz", 100m)));
        await FestschreibenAsync(await LaufAsync(Heute));
        var verlaengerung = Heute.AddMonths(12);
        Assert.Equal(verlaengerung, (await t.HoleAsync<AboDetail>($"api/abos/{abo}")).NaechsteVerlaengerung);

        // Einen Tag vorher ist noch nichts fällig; am Tag der Verlängerung das nächste Jahr
        Assert.Empty(await VorschauAsync(kunde, verlaengerung.AddDays(-1)));
        await FestschreibenAsync(await LaufAsync(verlaengerung));
        var belege = await BelegeAsync(kunde);
        Assert.Equal(2, belege.Count);
        var zweite = await BelegAsync(belege[0].Id);
        Assert.True(zweite.NeuerZeitraum);
        Assert.Equal((verlaengerung, verlaengerung.AddMonths(12).AddDays(-1), 1200m), (zweite.LeistungVon!.Value, zweite.LeistungBis!.Value, zweite.Netto));
        // Die erste Bestellnummer galt nur für das erste Jahr
        Assert.Null(zweite.Bestellnummer);
        Assert.StartsWith($"PROBE-{verlaengerung.Year}-", zweite.Kennung);
        Assert.Equal(verlaengerung.AddMonths(12), (await t.HoleAsync<AboDetail>($"api/abos/{abo}")).NaechsteVerlaengerung);
    }
}
