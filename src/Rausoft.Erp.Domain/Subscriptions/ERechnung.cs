using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>Die eigenen Angaben auf Rechnung und E-Rechnung (Verkäufer).</summary>
public static class Firmendaten
{
    public const string Name = "Rausoft GmbH";
    public const string Strasse = "Böblinger Str. 25";
    public const string Plz = "71229";
    public const string Ort = "Leonberg";
    public const string Land = "DE";
    public const string UStIdNr = "DE262976662";
    public const string Handelsregister = "HRB 728593";
    public const string EMail = "info@rausoft.de";
    /// <summary>Ansprechstelle für Rechnungsfragen — XRechnung verlangt Name, Telefon und E-Mail.</summary>
    public const string Kontakt = "Buchhaltung";
    public const string Telefon = "+49 7152 31961-0";
    public const string Iban = "DE68603501300000024048";
    public const string Bic = "BBKRDE6BXXX";
}

/// <param name="Menge">Menge der Position (positiv).</param>
/// <param name="Betrag">Netto der Zeile wie auf dem Beleg — negativ bei Rabatt, Gutschrift und Storno.</param>
public sealed record ERechnungZeile(string Bezeichnung, string? Beschreibung, decimal Menge, decimal Betrag, DateOnly? Von, DateOnly? Bis);

/// <param name="Nummer">Belegnummer, wie sie auf dem PDF steht.</param>
/// <param name="Land">Ländercode der Anschrift (ISO 3166-1 alpha-2).</param>
/// <param name="LeitwegId">Leitweg-ID einer Behörde — Pflicht für die XRechnung.</param>
/// <param name="KundeEMail">E-Mail-Adresse des Rechnungsempfängers — Pflicht für die XRechnung.</param>
/// <param name="BezugNummer">Gutschrift und Storno: Nummer der Rechnung, auf die sich der Beleg bezieht.</param>
public sealed record ERechnungDaten(
    RechnungArt Art, string Nummer, DateOnly Datum,
    string Kunde, string? Kundennummer, string? Strasse, string? Zusatz, string? Plz, string? Ort, string? Land, string? KundeUStIdNr,
    string? Bestellnummer, string? AboNummer, DateOnly? LeistungVon, DateOnly? LeistungBis, int ZahlungszielTage, DateOnly Faellig,
    AngebotSteuerfall Steuerfall, decimal SteuerProzent, decimal Netto, decimal Steuer, decimal Brutto,
    string? BezugNummer, DateOnly? BezugDatum, string? Grund, IReadOnlyList<ERechnungZeile> Zeilen,
    string? LeitwegId = null, string? KundeEMail = null);

/// <summary>
/// Die E-Rechnung: das Rechnungs-XML im Format UN/CEFACT CII, Profil EN 16931 (bei ZUGFeRD
/// „Comfort“) — das, was als <c>factur-x.xml</c> im PDF/A-3 steckt. Ohne Datenbank prüfbar.
/// <para>
/// Gutschrift und Storno gehen als Belegart 381 (Gutschrift) mit positiven Beträgen und dem Bezug
/// auf ihre Rechnung hinaus; auf dem PDF stehen dieselben Beträge mit Minus. Steuerfälle: Inland
/// = S (Regelsatz), EU = AE (Reverse Charge), Drittland = O (nicht steuerbar).
/// </para>
/// </summary>
public static class ERechnung
{
    public const string Dateiname = "factur-x.xml";
    private const string Profil = "urn:cen.eu:en16931:2017";
    /// <summary>XRechnung 3.0: dieselbe Norm, enger gefasst für die öffentliche Verwaltung — reines XML, kein PDF.</summary>
    private const string ProfilXRechnung = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";

    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    private static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";

    /// <summary>Der Beleg geht als Gutschrift (381) hinaus: Gutschrift, Storno oder eine Rechnung, die unterm Strich negativ ist.</summary>
    public static bool IstGutschrift(RechnungArt art, decimal netto) => art != RechnungArt.Rechnung || netto < 0;

    /// <summary>Was für eine gültige E-Rechnung fehlt — leer, wenn alles da ist.</summary>
    /// <param name="xrechnung">Zusätzlich prüfen, was nur die XRechnung verlangt.</param>
    public static List<string> Pruefen(ERechnungDaten d, bool xrechnung = false)
    {
        var fehlt = new List<string>();
        if (xrechnung && string.IsNullOrWhiteSpace(d.LeitwegId))
            fehlt.Add("Die Leitweg-ID der Behörde fehlt — sie wird am Kunden eingetragen.");
        if (xrechnung && string.IsNullOrWhiteSpace(d.KundeEMail))
            fehlt.Add("Die E-Mail-Adresse des Rechnungsempfängers fehlt — ein Ansprechpartner mit der Rolle Rechnungsempfang (oder der Hauptansprechpartner) mit E-Mail-Adresse.");
        if (string.IsNullOrWhiteSpace(d.Kunde))
            fehlt.Add("Der Name des Kunden fehlt.");
        if (string.IsNullOrWhiteSpace(d.Ort) || string.IsNullOrWhiteSpace(d.Plz))
            fehlt.Add("Die Anschrift des Kunden ist unvollständig (PLZ und Ort).");
        if (d.Land?.Trim().Length != 2)
            fehlt.Add("Das Land in der Anschrift des Kunden fehlt oder ist kein zweistelliger Ländercode.");
        if (d.Steuerfall == AngebotSteuerfall.EuAusland && string.IsNullOrWhiteSpace(d.KundeUStIdNr))
            fehlt.Add("Reverse Charge braucht die USt-IdNr. des Kunden — sie ist am Kunden nicht eingetragen.");
        if (d.Zeilen.Count == 0)
            fehlt.Add("Der Beleg hat keine Zeilen.");
        if (IstGutschrift(d.Art, d.Netto) && d.Art != RechnungArt.Rechnung && string.IsNullOrWhiteSpace(d.BezugNummer))
            fehlt.Add("Der Bezug auf die Rechnung fehlt.");
        return fehlt;
    }

    /// <param name="xrechnung">Als XRechnung: andere Profilkennung; Leitweg-ID und Ansprechstelle stehen in beiden Fällen drin, wenn es sie gibt.</param>
    public static byte[] Erzeugen(ERechnungDaten d, bool xrechnung = false)
    {
        var gutschrift = IstGutschrift(d.Art, d.Netto);
        // In der Gutschrift stehen die Beträge positiv — die Belegart sagt, dass es zurückgeht
        var vz = gutschrift ? -1m : 1m;
        var kategorie = d.Steuerfall switch { AngebotSteuerfall.Inland => "S", AngebotSteuerfall.EuAusland => "AE", _ => "O" };
        var (befreiung, befreiungCode) = d.Steuerfall switch
        {
            AngebotSteuerfall.EuAusland => ("Steuerschuldnerschaft des Leistungsempfängers (Reverse Charge)", "VATEX-EU-AE"),
            AngebotSteuerfall.Drittland => ("Nicht im Inland steuerbare Leistung", "VATEX-EU-O"),
            _ => ((string?)null, (string?)null),
        };
        // Bei „nicht steuerbar“ (O) dürfen keine USt-IdNrn. im Beleg stehen (EN 16931, BR-O-02)
        var mitUStId = kategorie != "O";

        var zeilen = d.Zeilen.Select((z, i) => Zeile(z, i + 1, vz, kategorie, d.SteuerProzent));

        var hinweise = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.Grund))
            hinweise.Add($"Grund: {d.Grund.Trim()}");

        var vereinbarung = new XElement(Ram + "ApplicableHeaderTradeAgreement",
            Wenn("BuyerReference", d.LeitwegId),
            new XElement(Ram + "SellerTradeParty",
                new XElement(Ram + "Name", Firmendaten.Name),
                new XElement(Ram + "SpecifiedLegalOrganization", new XElement(Ram + "ID", Firmendaten.Handelsregister)),
                new XElement(Ram + "DefinedTradeContact",
                    new XElement(Ram + "PersonName", Firmendaten.Kontakt),
                    new XElement(Ram + "TelephoneUniversalCommunication", new XElement(Ram + "CompleteNumber", Firmendaten.Telefon)),
                    new XElement(Ram + "EmailURIUniversalCommunication", new XElement(Ram + "URIID", Firmendaten.EMail))),
                Anschrift(Firmendaten.Plz, Firmendaten.Strasse, null, Firmendaten.Ort, Firmendaten.Land),
                new XElement(Ram + "URIUniversalCommunication", new XElement(Ram + "URIID", new XAttribute("schemeID", "EM"), Firmendaten.EMail)),
                mitUStId ? UStId(Firmendaten.UStIdNr) : null),
            new XElement(Ram + "BuyerTradeParty",
                Wenn("ID", d.Kundennummer),
                new XElement(Ram + "Name", d.Kunde.Trim()),
                Anschrift(d.Plz, d.Strasse, d.Zusatz, d.Ort, d.Land),
                string.IsNullOrWhiteSpace(d.KundeEMail) ? null
                    : new XElement(Ram + "URIUniversalCommunication", new XElement(Ram + "URIID", new XAttribute("schemeID", "EM"), d.KundeEMail.Trim())),
                mitUStId && !string.IsNullOrWhiteSpace(d.KundeUStIdNr) ? UStId(d.KundeUStIdNr) : null),
            string.IsNullOrWhiteSpace(d.Bestellnummer) ? null
                : new XElement(Ram + "BuyerOrderReferencedDocument", new XElement(Ram + "IssuerAssignedID", d.Bestellnummer.Trim())),
            string.IsNullOrWhiteSpace(d.AboNummer) ? null
                : new XElement(Ram + "ContractReferencedDocument", new XElement(Ram + "IssuerAssignedID", d.AboNummer.Trim())));

        // Lieferdatum: der Beginn des Leistungszeitraums (MP 17.12.2026) — ohne Zeitraum das Belegdatum
        var lieferung = new XElement(Ram + "ApplicableHeaderTradeDelivery",
            new XElement(Ram + "ActualDeliverySupplyChainEvent", new XElement(Ram + "OccurrenceDateTime", Datum(Udt, d.LeistungVon ?? d.Datum))));

        var abrechnung = new XElement(Ram + "ApplicableHeaderTradeSettlement",
            new XElement(Ram + "PaymentReference", d.Nummer),
            new XElement(Ram + "InvoiceCurrencyCode", "EUR"),
            new XElement(Ram + "SpecifiedTradeSettlementPaymentMeans",
                new XElement(Ram + "TypeCode", "58"),
                new XElement(Ram + "PayeePartyCreditorFinancialAccount", new XElement(Ram + "IBANID", Firmendaten.Iban)),
                new XElement(Ram + "PayeeSpecifiedCreditorFinancialInstitution", new XElement(Ram + "BICID", Firmendaten.Bic))),
            new XElement(Ram + "ApplicableTradeTax",
                new XElement(Ram + "CalculatedAmount", Geld(vz * d.Steuer)),
                new XElement(Ram + "TypeCode", "VAT"),
                Wenn("ExemptionReason", befreiung),
                new XElement(Ram + "BasisAmount", Geld(vz * d.Netto)),
                new XElement(Ram + "CategoryCode", kategorie),
                Wenn("ExemptionReasonCode", befreiungCode),
                kategorie == "O" ? null : new XElement(Ram + "RateApplicablePercent", Zahl(d.SteuerProzent))),
            d.LeistungVon is { } von && d.LeistungBis is { } bis ? Zeitraum(von, bis) : null,
            new XElement(Ram + "SpecifiedTradePaymentTerms",
                new XElement(Ram + "Description", gutschrift
                    ? "Der Betrag wird verrechnet oder auf Wunsch erstattet."
                    : $"Zahlbar innerhalb von {d.ZahlungszielTage} Tagen ohne Abzug."),
                gutschrift ? null : new XElement(Ram + "DueDateDateTime", Datum(Udt, d.Faellig))),
            new XElement(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation",
                new XElement(Ram + "LineTotalAmount", Geld(vz * d.Zeilen.Sum(z => z.Betrag))),
                new XElement(Ram + "TaxBasisTotalAmount", Geld(vz * d.Netto)),
                new XElement(Ram + "TaxTotalAmount", new XAttribute("currencyID", "EUR"), Geld(vz * d.Steuer)),
                new XElement(Ram + "GrandTotalAmount", Geld(vz * d.Brutto)),
                new XElement(Ram + "DuePayableAmount", Geld(vz * d.Brutto))),
            string.IsNullOrWhiteSpace(d.BezugNummer) ? null
                : new XElement(Ram + "InvoiceReferencedDocument",
                    new XElement(Ram + "IssuerAssignedID", d.BezugNummer.Trim()),
                    d.BezugDatum is { } bezugDatum ? new XElement(Ram + "FormattedIssueDateTime", Datum(Qdt, bezugDatum)) : null));

        var dokument = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement(Rsm + "CrossIndustryInvoice",
                new XAttribute(XNamespace.Xmlns + "rsm", Rsm), new XAttribute(XNamespace.Xmlns + "ram", Ram),
                new XAttribute(XNamespace.Xmlns + "udt", Udt), new XAttribute(XNamespace.Xmlns + "qdt", Qdt),
                new XElement(Rsm + "ExchangedDocumentContext",
                    // XRechnung verlangt den Geschäftsprozess — der Standardwert für eine gewöhnliche Rechnung
                    xrechnung
                        ? new XElement(Ram + "BusinessProcessSpecifiedDocumentContextParameter",
                            new XElement(Ram + "ID", "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0"))
                        : null,
                    new XElement(Ram + "GuidelineSpecifiedDocumentContextParameter", new XElement(Ram + "ID", xrechnung ? ProfilXRechnung : Profil))),
                new XElement(Rsm + "ExchangedDocument",
                    new XElement(Ram + "ID", d.Nummer),
                    new XElement(Ram + "TypeCode", gutschrift ? "381" : "380"),
                    new XElement(Ram + "IssueDateTime", Datum(Udt, d.Datum)),
                    hinweise.Select(h => new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", h)))),
                new XElement(Rsm + "SupplyChainTradeTransaction", zeilen, vereinbarung, lieferung, abrechnung)));

        using var puffer = new MemoryStream();
        using (var schreiber = new StreamWriter(puffer, new UTF8Encoding(false)))
            dokument.Save(schreiber);
        return puffer.ToArray();
    }

    /// <summary>
    /// Menge und Einzelpreis einer Zeile für das XML: Der Preis ist nie negativ (EN 16931, BR-27) — ein
    /// Abzug trägt eine negative Menge. Geht Betrag ÷ Menge nicht auf, steht eine Einheit zum Betrag da.
    /// </summary>
    public static (decimal Menge, decimal Preis) MengeUndPreis(decimal menge, decimal betrag)
    {
        // Auf Storno und Gutschrift steht die Menge schon mit Minus — hier zählt nur ihr Betrag
        menge = Math.Abs(menge);
        var richtung = betrag < 0 ? -1m : 1m;
        var absolut = Math.Abs(betrag);
        if (menge > 0)
        {
            var preis = Math.Round(absolut / menge, 4, MidpointRounding.AwayFromZero);
            if (Math.Round(menge * preis, 2, MidpointRounding.AwayFromZero) == absolut)
                return (richtung * menge, preis);
        }
        return (richtung, absolut);
    }

    private static XElement Zeile(ERechnungZeile z, int nr, decimal vz, string kategorie, decimal steuerProzent)
    {
        var betrag = vz * z.Betrag;
        var (menge, preis) = MengeUndPreis(z.Menge, betrag);
        return new XElement(Ram + "IncludedSupplyChainTradeLineItem",
            new XElement(Ram + "AssociatedDocumentLineDocument", new XElement(Ram + "LineID", nr.ToString(CultureInfo.InvariantCulture))),
            new XElement(Ram + "SpecifiedTradeProduct",
                new XElement(Ram + "Name", z.Bezeichnung.Trim()),
                Wenn("Description", z.Beschreibung)),
            new XElement(Ram + "SpecifiedLineTradeAgreement",
                new XElement(Ram + "NetPriceProductTradePrice", new XElement(Ram + "ChargeAmount", Zahl(preis)))),
            new XElement(Ram + "SpecifiedLineTradeDelivery",
                new XElement(Ram + "BilledQuantity", new XAttribute("unitCode", "C62"), Zahl(menge))),
            new XElement(Ram + "SpecifiedLineTradeSettlement",
                new XElement(Ram + "ApplicableTradeTax",
                    new XElement(Ram + "TypeCode", "VAT"),
                    new XElement(Ram + "CategoryCode", kategorie),
                    kategorie == "O" ? null : new XElement(Ram + "RateApplicablePercent", Zahl(steuerProzent))),
                z.Von is { } von && z.Bis is { } bis ? Zeitraum(von, bis) : null,
                new XElement(Ram + "SpecifiedTradeSettlementLineMonetarySummation", new XElement(Ram + "LineTotalAmount", Geld(betrag)))));
    }

    private static XElement Anschrift(string? plz, string? strasse, string? zusatz, string? ort, string? land) =>
        new(Ram + "PostalTradeAddress",
            Wenn("PostcodeCode", plz), Wenn("LineOne", strasse), Wenn("LineTwo", zusatz), Wenn("CityName", ort),
            new XElement(Ram + "CountryID", (land ?? "").Trim().ToUpperInvariant()));

    private static XElement UStId(string nummer) =>
        new(Ram + "SpecifiedTaxRegistration", new XElement(Ram + "ID", new XAttribute("schemeID", "VA"), nummer.Replace(" ", "").ToUpperInvariant()));

    private static XElement Zeitraum(DateOnly von, DateOnly bis) =>
        new(Ram + "BillingSpecifiedPeriod",
            new XElement(Ram + "StartDateTime", Datum(Udt, von)), new XElement(Ram + "EndDateTime", Datum(Udt, bis)));

    private static XElement Datum(XNamespace ns, DateOnly tag) =>
        new(ns + "DateTimeString", new XAttribute("format", "102"), tag.ToString("yyyyMMdd", CultureInfo.InvariantCulture));

    private static XElement? Wenn(string name, string? wert) => string.IsNullOrWhiteSpace(wert) ? null : new XElement(Ram + name, wert.Trim());

    private static string Geld(decimal betrag) => betrag.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Zahl(decimal zahl) => zahl.ToString("0.####", CultureInfo.InvariantCulture);
}
