using System.Text;
using System.Xml.Linq;
using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Subscriptions;

/// <summary>Erfundene Beträge und ein erfundener Kunde.</summary>
public class ERechnungTests
{
    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";

    private static DateOnly D(int jahr, int monat, int tag) => new(jahr, monat, tag);

    /// <summary>12 Monate zu 100 €, Schulung 500 €, Rabatt 50 € — Inland 19 %.</summary>
    private static ERechnungDaten Daten(RechnungArt art = RechnungArt.Rechnung, AngebotSteuerfall fall = AngebotSteuerfall.Inland,
        string? land = "DE", string? ustId = "DE123456789", decimal vz = 1, string? bezug = null) =>
        new(art, "R-2028-0001", D(2028, 1, 10), "Muster AG", "4711", "Hauptstr. 1", "Gebäude B", "70173", "Stuttgart", land, ustId,
            "PO-9", "S01234", D(2028, 1, 1), D(2028, 12, 31), 15, D(2028, 1, 25),
            fall, fall == AngebotSteuerfall.Inland ? 19m : 0m, vz * 1650m, fall == AngebotSteuerfall.Inland ? vz * 313.50m : 0m,
            fall == AngebotSteuerfall.Inland ? vz * 1963.50m : vz * 1650m,
            bezug, bezug is null ? null : D(2028, 1, 10), bezug is null ? null : "falsche Bestellnummer",
            [
                new("Lizenz", "bis 5.000 Stammdaten", 1, vz * 1200m, D(2028, 1, 1), D(2028, 12, 31)),
                new("Schulung", null, 2, vz * 500m, null, null),
                new("Rabatt", null, 1, vz * -50m, null, null),
            ]);

    private static XElement Xml(ERechnungDaten d, bool xrechnung = false) =>
        XDocument.Parse(Encoding.UTF8.GetString(ERechnung.Erzeugen(d, xrechnung))).Root!;

    private static string? Wert(XElement wurzel, params string[] pfad) =>
        pfad.Aggregate((XElement?)wurzel, (e, name) => e?.Descendants(Ram + name).FirstOrDefault())?.Value;

    [Fact]
    public void Rechnung_Inland_traegt_Profil_Belegart_Parteien_und_Summen()
    {
        var x = Xml(Daten());

        Assert.Equal(Rsm + "CrossIndustryInvoice", x.Name);
        Assert.Equal("urn:cen.eu:en16931:2017", Wert(x, "GuidelineSpecifiedDocumentContextParameter", "ID"));
        var kopf = x.Element(Rsm + "ExchangedDocument")!;
        Assert.Equal(("R-2028-0001", "380", "20280110"),
            (kopf.Element(Ram + "ID")!.Value, kopf.Element(Ram + "TypeCode")!.Value, kopf.Element(Ram + "IssueDateTime")!.Value));

        Assert.Equal(Firmendaten.Name, Wert(x, "SellerTradeParty", "Name"));
        Assert.Equal(Firmendaten.UStIdNr, Wert(x, "SellerTradeParty", "SpecifiedTaxRegistration", "ID"));
        var kunde = x.Descendants(Ram + "BuyerTradeParty").Single();
        Assert.Equal(("4711", "Muster AG"), (kunde.Element(Ram + "ID")!.Value, kunde.Element(Ram + "Name")!.Value));
        Assert.Equal(new[] { "70173", "Hauptstr. 1", "Gebäude B", "Stuttgart", "DE" },
            kunde.Element(Ram + "PostalTradeAddress")!.Elements().Select(e => e.Value));
        Assert.Equal("DE123456789", Wert(kunde, "SpecifiedTaxRegistration", "ID"));
        Assert.Equal("PO-9", Wert(x, "BuyerOrderReferencedDocument", "IssuerAssignedID"));
        Assert.Equal("S01234", Wert(x, "ContractReferencedDocument", "IssuerAssignedID"));

        var summen = x.Descendants(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation").Single();
        Assert.Equal(new[] { "1650.00", "1650.00", "313.50", "1963.50", "1963.50" }, summen.Elements().Select(e => e.Value));
        var steuer = x.Descendants(Ram + "ApplicableHeaderTradeSettlement").Single().Element(Ram + "ApplicableTradeTax")!;
        Assert.Equal(new[] { "313.50", "VAT", "1650.00", "S", "19" }, steuer.Elements().Select(e => e.Value));
        Assert.Equal("20280125", Wert(x, "SpecifiedTradePaymentTerms", "DueDateDateTime"));
        Assert.Equal(Firmendaten.Iban, Wert(x, "IBANID"));
        // Lieferdatum ist der Beginn des Leistungszeitraums
        Assert.Equal("20280101", Wert(x, "ActualDeliverySupplyChainEvent", "OccurrenceDateTime"));
        Assert.Empty(x.Descendants(Ram + "BuyerReference"));
    }

    [Fact]
    public void Zeilen_Preis_nie_negativ_Abzug_ueber_die_Menge()
    {
        var zeilen = Xml(Daten()).Descendants(Ram + "IncludedSupplyChainTradeLineItem").ToList();

        Assert.Equal(3, zeilen.Count);
        (string Menge, string Preis, string Betrag) Z(XElement z) =>
            (Wert(z, "BilledQuantity")!, Wert(z, "ChargeAmount")!, Wert(z, "LineTotalAmount")!);
        Assert.Equal(("1", "1200", "1200.00"), Z(zeilen[0]));
        Assert.Equal(("2", "250", "500.00"), Z(zeilen[1]));
        Assert.Equal(("-1", "50", "-50.00"), Z(zeilen[2]));
        Assert.Equal("20280101", Wert(zeilen[0], "BillingSpecifiedPeriod", "StartDateTime"));
        Assert.Equal("bis 5.000 Stammdaten", Wert(zeilen[0], "SpecifiedTradeProduct", "Description"));
    }

    [Fact]
    public void Storno_geht_als_381_mit_positiven_Betraegen_und_Bezug()
    {
        var x = Xml(Daten(RechnungArt.Storno, vz: -1, bezug: "R-2028-0000"));

        Assert.Equal("381", x.Element(Rsm + "ExchangedDocument")!.Element(Ram + "TypeCode")!.Value);
        Assert.Equal("1963.50", Wert(x, "GrandTotalAmount"));
        Assert.Equal(new[] { "1200.00", "500.00", "-50.00" }, x.Descendants(Ram + "LineTotalAmount").Take(3).Select(e => e.Value));
        var bezug = x.Descendants(Ram + "InvoiceReferencedDocument").Single();
        Assert.Equal(("R-2028-0000", "20280110"), (bezug.Element(Ram + "IssuerAssignedID")!.Value, bezug.Element(Ram + "FormattedIssueDateTime")!.Value));
        Assert.Equal("Grund: falsche Bestellnummer", Wert(x, "IncludedNote", "Content"));
        Assert.Empty(x.Descendants(Ram + "DueDateDateTime"));
    }

    [Fact]
    public void Reverse_Charge_und_Drittland()
    {
        var eu = Xml(Daten(fall: AngebotSteuerfall.EuAusland, land: "AT", ustId: "ATU12345678"));
        var steuer = eu.Descendants(Ram + "ApplicableHeaderTradeSettlement").Single().Element(Ram + "ApplicableTradeTax")!;
        Assert.Equal(("AE", "VATEX-EU-AE", "0"),
            (steuer.Element(Ram + "CategoryCode")!.Value, steuer.Element(Ram + "ExemptionReasonCode")!.Value, steuer.Element(Ram + "RateApplicablePercent")!.Value));
        Assert.Equal("ATU12345678", Wert(eu.Descendants(Ram + "BuyerTradeParty").Single(), "SpecifiedTaxRegistration", "ID"));

        // Nicht steuerbar: keine USt-IdNrn. im Beleg, kein Steuersatz
        var dritt = Xml(Daten(fall: AngebotSteuerfall.Drittland, land: "CH", ustId: null));
        Assert.Equal("O", Wert(dritt.Descendants(Ram + "ApplicableHeaderTradeSettlement").Single(), "CategoryCode"));
        Assert.Empty(dritt.Descendants(Ram + "SpecifiedTaxRegistration"));
        Assert.Empty(dritt.Descendants(Ram + "RateApplicablePercent"));
        Assert.Equal(Firmendaten.Handelsregister, Wert(dritt, "SellerTradeParty", "SpecifiedLegalOrganization", "ID"));
    }

    [Fact]
    public void Pruefen_nennt_was_fehlt()
    {
        Assert.Empty(ERechnung.Pruefen(Daten()));
        Assert.Single(ERechnung.Pruefen(Daten(land: null)));
        Assert.Single(ERechnung.Pruefen(Daten(fall: AngebotSteuerfall.EuAusland, land: "AT", ustId: null)));
        Assert.Empty(ERechnung.Pruefen(Daten(ustId: null)));
        Assert.Single(ERechnung.Pruefen(Daten(RechnungArt.Gutschrift, vz: -1)));
        Assert.Single(ERechnung.Pruefen(Daten() with { Ort = " " }));
    }

    [Theory]
    [InlineData(2, 500, 2, 250)]
    [InlineData(1, -50, -1, 50)]
    [InlineData(3, 100, 3, 33.3333)]  // vier Nachkommastellen: 3 × 33,3333 ergibt gerundet wieder 100,00
    [InlineData(0, 80, 1, 80)]
    [InlineData(-2, -800, -2, 400)]   // Storno: Menge steht schon mit Minus
    [InlineData(-1, 80, 1, 80)]       // stornierter Rabatt
    [InlineData(3, -99.99, -3, 33.33)]
    public void Menge_und_Preis(decimal menge, decimal betrag, decimal erwarteteMenge, decimal erwarteterPreis) =>
        Assert.Equal((erwarteteMenge, erwarteterPreis), ERechnung.MengeUndPreis(menge, betrag));

    [Fact]
    public void XRechnung_traegt_Profil_Leitweg_ID_Ansprechstelle_und_Kaeufer_EMail()
    {
        var daten = Daten() with { LeitwegId = "991-12345-67", KundeEMail = "rechnung@muster.example" };
        var x = Xml(daten, xrechnung: true);

        Assert.Equal("urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0", Wert(x, "GuidelineSpecifiedDocumentContextParameter", "ID"));
        Assert.Equal("991-12345-67", Wert(x, "BuyerReference"));
        Assert.Equal((Firmendaten.Kontakt, Firmendaten.Telefon, Firmendaten.EMail),
            (Wert(x, "DefinedTradeContact", "PersonName"), Wert(x, "DefinedTradeContact", "CompleteNumber"), Wert(x, "DefinedTradeContact", "EmailURIUniversalCommunication", "URIID")));
        Assert.Equal("rechnung@muster.example", Wert(x.Descendants(Ram + "BuyerTradeParty").Single(), "URIUniversalCommunication", "URIID"));

        Assert.Empty(ERechnung.Pruefen(daten, xrechnung: true));
        Assert.Equal(2, ERechnung.Pruefen(Daten(), xrechnung: true).Count);
        // Ohne XRechnung stört das Fehlen nicht
        Assert.Empty(ERechnung.Pruefen(Daten()));
    }

    [Fact]
    public void Geschaeftsprozess_steht_nur_in_der_XRechnung()
    {
        var daten = Daten() with { LeitwegId = "991-12345-67", KundeEMail = "rechnung@muster.example" };
        Assert.Equal("urn:fdc:peppol.eu:2017:poacc:billing:01:1.0", Wert(Xml(daten, xrechnung: true), "BusinessProcessSpecifiedDocumentContextParameter", "ID"));
        Assert.Empty(Xml(daten).Descendants(Ram + "BusinessProcessSpecifiedDocumentContextParameter"));
        // Die Leitweg-ID steht auch im ZUGFeRD-XML
        Assert.Equal("991-12345-67", Wert(Xml(daten), "BuyerReference"));
    }

    [Fact]
    public void Ohne_Leistungszeitraum_gilt_das_Belegdatum()
    {
        var x = Xml(Daten() with { LeistungVon = null, LeistungBis = null });
        Assert.Equal("20280110", Wert(x, "ActualDeliverySupplyChainEvent", "OccurrenceDateTime"));
    }
}
