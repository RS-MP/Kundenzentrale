using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Dtos;
using Telerik.Documents.Fixed.Model;
using Telerik.Documents.Fixed.Model.ColorSpaces;
using Telerik.Documents.Fixed.Model.Data;
using Telerik.Documents.Fixed.Model.Editing;
using Telerik.Documents.Fixed.Model.Fonts;
using Ausrichtung = Telerik.Documents.Fixed.Model.Editing.Flow.HorizontalAlignment;

namespace Rausoft.Erp.Api.Dienste;

public record AngebotPdfPosition(
    string? KatalogSchluessel, string Bezeichnung, string? Beschreibung, decimal Menge, decimal Einzelpreis, bool Einmalig);

/// <param name="Gutschrift">Schon berechnete Monate einer abgelösten Position — der Betrag ist negativ.</param>
public record RechnungPdfPosition(
    string Bezeichnung, string? Beschreibung, decimal Menge, decimal Einzelpreis, AngebotPreisangabe Preisangabe, bool Einmalig, bool Gutschrift,
    int? Monate, DateOnly? Von, DateOnly? Bis, decimal Betrag);

/// <param name="Art">Rechnung, Gutschrift oder Storno; eine Rechnung mit negativem Betrag heißt im PDF ebenfalls „Gutschrift“.</param>
/// <param name="Sprache">„de“ oder „en“.</param>
/// <param name="BezugKennung">Gutschrift und Storno: Nummer der Rechnung, auf die sich der Beleg bezieht.</param>
public record RechnungPdfDaten(
    Rausoft.Erp.Domain.Subscriptions.RechnungArt Art, string Sprache, string Kennung, bool Probe, string Kunde, string? Kundennummer,
    IReadOnlyList<string> Anschrift, string? AboNummer,
    DateOnly Rechnungsdatum, DateOnly? LeistungVon, DateOnly? LeistungBis, string? Bestellnummer, string? Kundenreferenz,
    int ZahlungszielTage, DateOnly Faellig, AngebotSteuerfall Steuerfall, decimal Netto, decimal SteuerProzent, decimal Steuer, decimal Brutto,
    IReadOnlyList<RechnungPdfPosition> Positionen, string? BezugKennung = null, DateOnly? BezugDatum = null, string? Grund = null,
    string? KundeUStIdNr = null);

/// <param name="Anschrift">Zeilen unter dem Firmennamen (Straße, PLZ Ort, Land).</param>
/// <param name="Text">Text unter den Positionen — der eigene oder der Standardtext.</param>
public record AngebotPdfDaten(
    string Kennung, bool Probe, string Sprache, string Kunde, IReadOnlyList<string> Anschrift,
    DateOnly Angebotsdatum, DateOnly GueltigBis, string? Verkaeufer, string? Kundenreferenz, int ZahlungszielTage,
    AngebotSteuerfall Steuerfall, AngebotPreisangabe Preisangabe, bool MitNachschaltseiten, string Text,
    IReadOnlyList<AngebotPdfPosition> Positionen, decimal SummeEinmalig, decimal SummeLaufend, bool MitDeckblatt = true);

/// <summary>
/// Zeichnet das Angebot als PDF (ANFORDERUNGEN.md, „Angebot — PDF“): Deckblatt, Angebotsseite(n)
/// und — auf Deutsch, wenn gewünscht — die Nachschaltseiten. Die Nachschaltseiten entstehen aus
/// der Preisliste, nicht aus einem starren PDF: Nur so lässt sich rot umranden, was dieser Kunde
/// angeboten bekommt (MP 15.12.2026; „Beliebt“ gibt es nicht mehr). Aufbau und Texte folgen den
/// bisherigen Angeboten aus Odoo. Gezeichnet wird mit Telerik Document Processing; Maße in
/// 1/96 Zoll, A4 hoch.
/// </summary>
public static class AngebotPdf
{
    private const double Breite = 794, Hoehe = 1123, Links = 70, Rechts = 724, Inhalt = Rechts - Links;

    private static readonly RgbColor Rot = new(200, 16, 46), Dunkel = new(28, 28, 28), Grau = new(110, 110, 110),
        Hellgrau = new(160, 160, 160), Flaeche = new(247, 246, 244), Linie = new(222, 222, 222), Weiss = new(255, 255, 255),
        Blau = new(16, 106, 158), RotHell = new(253, 236, 238);

    private static readonly FontFamily Schrift = new("Arial");

    public static byte[] Erzeugen(AngebotPdfDaten d, PreislisteDaten? preisliste, Uebersetzer? uebersetzer = null)
    {
        var dokument = new RadFixedDocument();
        dokument.DocumentInfo.Author = "rausoft GmbH";
        dokument.DocumentInfo.Title = $"{(d.Sprache == AngebotRegeln.Englisch ? "Quotation" : "Angebot")} {d.Kennung} — {d.Kunde}";

        var s = new Sprache(d.Sprache == AngebotRegeln.Englisch);
        if (d.MitDeckblatt)
            Deckblatt(Neu(dokument), d, s);
        Angebotsseiten(dokument, d, s);

        // Englisch: Die Texte der Preisliste kommen aus der Übersetzung im Wiki; was dort fehlt, bleibt deutsch
        if (d.MitNachschaltseiten && preisliste is not null)
        {
            var u = s.Englisch ? uebersetzer ?? new Uebersetzer(new Dictionary<string, string>()) : Uebersetzer.Deutsch;
            var markiert = KatalogMarkierung.Aus(d.Positionen.Select(p => (p.KatalogSchluessel, p.Menge)));
            Leistungsumfang(Neu(dokument), preisliste, markiert, u);
            Erweiterungen(Neu(dokument), preisliste, markiert, u);
            // World-Check gehört immer dazu — für Kunden freigegeben (MP 15.12.2026)
            if (preisliste.Worldcheck is { Pakete.Count: > 0 })
                Worldcheck(Neu(dokument), preisliste, markiert, u);
            Sicherheit(Neu(dokument), preisliste, u);
            Kontakt(Neu(dokument), preisliste, u);
        }

        return new Telerik.Documents.Fixed.FormatProviders.Pdf.PdfFormatProvider().Export(dokument, null);
    }

    private static Blatt Neu(RadFixedDocument dokument)
    {
        var seite = dokument.Pages.AddPage();
        seite.Size = new Size(Breite, Hoehe);
        return new Blatt(seite);
    }

    // ---- Deckblatt ---------------------------------------------------------------------

    private static void Deckblatt(Blatt b, AngebotPdfDaten d, Sprache s)
    {
        Wortmarke(b, 560, 58, 34);
        b.Text("SANCTIONS SCREENING EXPERTISE", 424, 104, 300, 6.5, fett: true, farbe: Grau, ausrichtung: Ausrichtung.Right, sperrung: 0.4);
        if (d.Probe)
        {
            b.Rechteck(Links, 62, 250, 28, null, Rot, 1.5);
            b.Text(s.T("PROBE — NICHT VERSENDEN", "SAMPLE — DO NOT SEND"), Links, 70, 250, 9.5, fett: true, farbe: Rot,
                ausrichtung: Ausrichtung.Center, sperrung: 0.6);
        }

        b.Text(s.T("ANGEBOT", "QUOTATION"), Links, 246, 300, 9.5, fett: true, farbe: Rot);
        var y = 266.0;
        y += b.Text(s.T("Effiziente\nSanktionslistenprüfung für", "Efficient\nsanctions screening for"), Links, y, Inhalt, 34, fett: true);
        y += b.Text(s.T("maximale Compliance", "maximum compliance"), Links, y, Inhalt, 34, fett: true, farbe: Rot);
        b.Rechteck(Links, y + 12, 84, 4, Rot);
        b.Text(s.T("Erkennen, prüfen, dokumentieren — einfach und rechtssicher.", "Detect, screen, document — simple and compliant."),
            Links, y + 36, Inhalt, 13, farbe: Grau);

        b.Text(s.T("FÜR", "FOR"), Links, 620, 300, 9, fett: true, farbe: Rot);
        b.Text(d.Kunde, Links, 638, Inhalt, 15);
        b.Text(s.T("ANGEBOTSNUMMER", "QUOTATION NUMBER"), Links, 696, 300, 8.5, fett: true, farbe: Grau);
        b.Text(d.Kennung, Links, 714, 300, 13);
        b.Text(s.T("GÜLTIG BIS", "VALID UNTIL"), 410, 696, 300, 8.5, fett: true, farbe: Grau);
        b.Text(s.Datum(d.GueltigBis), 410, 714, 300, 13);

        var laufend = d.Preisangabe == AngebotPreisangabe.JeJahr ? s.T("JÄHRLICH", "ANNUALLY") : s.T("MONATLICH", "MONTHLY");
        var steuer = d.Steuerfall == AngebotSteuerfall.Inland ? s.T("zzgl. MwSt.", "excl. VAT") : s.T("netto", "net");
        // Zwei Kästen — außer das Angebot hat nur einmalige oder nur laufende Positionen: dann einer über die ganze Breite
        var mitEinmalig = d.Positionen.Any(p => p.Einmalig) || d.Positionen.Count == 0;
        var mitLaufend = d.Positionen.Any(p => !p.Einmalig) || d.Positionen.Count == 0;
        if (mitEinmalig)
        {
            var breite = mitLaufend ? 320 : Inhalt;
            b.Rechteck(Links, 812, breite, 134, mitLaufend ? Weiss : Dunkel, mitLaufend ? Linie : null);
            b.Text(s.T("EINMALIG", "ONE-OFF"), Links + 22, 834, 280, 8.5, fett: true, farbe: mitLaufend ? Grau : Hellgrau);
            b.Text(s.Eur(d.SummeEinmalig), Links + 22, 868, 280, 25, farbe: mitLaufend ? Dunkel : Weiss);
            b.Text(steuer, Links + 22, 918, 280, 8.5, farbe: mitLaufend ? Grau : Hellgrau);
        }
        if (mitLaufend)
        {
            var x = mitEinmalig ? 407.0 : Links;
            b.Rechteck(x, 812, Rechts - x, 134, Dunkel);
            b.Text(laufend, x + 22, 834, 280, 8.5, fett: true, farbe: Hellgrau);
            b.Text(s.Eur(d.SummeLaufend), x + 22, 868, 280, 25, farbe: Weiss);
            b.Text($"{steuer} · {s.T("jährliche Vorauszahlung", "billed annually in advance")}", x + 22, 918, 280, 8.5, farbe: Hellgrau);
        }

        b.Linie(Links, 1030, Rechts, 1030, Linie);
        b.Text("rausoft GmbH · Böblinger Straße 25 · 71229 Leonberg", Links, 1040, 330, 8.5, farbe: Grau);
        b.Text("+49 (0)7152 / 31 961 - 0 · vertrieb@idprove.de · www.idprove.de", 394, 1040, 330, 8.5, farbe: Grau, ausrichtung: Ausrichtung.Right);
    }

    // ---- Angebotsseite(n) ---------------------------------------------------------------

    private const double SpBeschreibung = 102, SpMengeEnde = 500, SpPreisEnde = 574, SpSteuerEnde = 646, SpBetragEnde = 714, SeitenEnde = 930;

    private static void Angebotsseiten(RadFixedDocument dokument, AngebotPdfDaten d, Sprache s)
    {
        var blaetter = new List<Blatt>();
        var b = Neu(dokument);
        blaetter.Add(b);
        BriefkopfLogo(b);
        b.Text($"Rausoft GmbH | Böblinger Str. 25 | 71229 Leonberg | {s.T("Deutschland", "Germany")}", 94, 176, 320, 8);
        b.Linie(94, 191, 400, 191, Hellgrau);
        var y = 210.0;
        y += b.Text(d.Kunde, 94, y, 330, 9.5);
        foreach (var zeile in d.Anschrift)
            y += b.Text(zeile, 94, y, 330, 9.5);

        var meta = new List<(string, string)>
        {
            (s.T("Angebotsnr.:", "Quotation no.:"), d.Kennung),
            (s.T("Angebotsdatum:", "Quotation date:"), s.Datum(d.Angebotsdatum)),
            (s.T("Gültigkeit:", "Valid until:"), s.Datum(d.GueltigBis)),
        };
        if (!string.IsNullOrWhiteSpace(d.Kundenreferenz))
            meta.Add((s.T("Kundenreferenz:", "Your reference:"), d.Kundenreferenz));
        if (!string.IsNullOrWhiteSpace(d.Verkaeufer))
            meta.Add((s.T("Vertriebsmitarbeiter:", "Sales contact:"), d.Verkaeufer));
        var my = 174.0;
        foreach (var (name, wert) in meta)
        {
            b.Text(name, 474, my, 150, 10.5);
            b.Text(wert, 628, my, 96, 10.5);
            my += 18;
        }

        b.Text($"{s.T("Angebot", "Quotation")} {d.Kennung}", 94, 362, 500, 15, fett: true, farbe: Blau);
        y = Tabellenkopf(b, 420, s);

        var steuer = d.Steuerfall switch
        {
            AngebotSteuerfall.Inland => s.T("19% USt", "19% VAT"),
            AngebotSteuerfall.EuAusland => s.T("0% USt EU", "0% VAT EU"),
            _ => s.T("0% USt", "0% VAT"),
        };
        var laufendTitel = d.Preisangabe == AngebotPreisangabe.JeJahr
            ? s.T("Jährliche Zahlung", "Annual payment") : s.T("Monatliche Zahlung", "Monthly payment");
        foreach (var (einmalig, titel, summe) in new[]
                 {
                     (true, s.T("Einmalige Zahlung", "One-off payment"), d.SummeEinmalig),
                     (false, laufendTitel, d.SummeLaufend),
                 })
        {
            var gruppe = d.Positionen.Where(p => p.Einmalig == einmalig).ToList();
            if (gruppe.Count == 0)
                continue;
            Umbruch(40);
            b.Rechteck(94, y, 630, 34, new RgbColor(235, 236, 238));
            b.Text(titel, SpBeschreibung, y + 10, 300, 10.5, fett: true);
            b.Text(s.Eur(summe), SpBetragEnde - 150, y + 10, 150, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
            y += 34;
            foreach (var p in gruppe)
            {
                var hoehe = 12 + b.Text(p.Bezeichnung, SpBeschreibung + 8, 0, 300, 10.5, messen: true)
                    + (string.IsNullOrWhiteSpace(p.Beschreibung) ? 0 : b.Text(p.Beschreibung, SpBeschreibung + 8, 0, 300, 10, messen: true)) + 12;
                Umbruch(hoehe);
                var zy = y + 12;
                var th = b.Text(p.Bezeichnung, SpBeschreibung + 8, zy, 300, 10.5);
                if (!string.IsNullOrWhiteSpace(p.Beschreibung))
                    b.Text(p.Beschreibung, SpBeschreibung + 8, zy + th, 300, 10);
                b.Text($"{s.Zahl(p.Menge)} {s.T("Einheit(en)", "unit(s)")}", SpMengeEnde - 110, zy, 110, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(s.Zahl(p.Einzelpreis), SpPreisEnde - 70, zy, 70, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(steuer, SpSteuerEnde - 70, zy, 70, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(s.Eur(AngebotRegeln.Betrag(p.Menge, p.Einzelpreis)), SpBetragEnde - 80, zy, 80, 10.5, ausrichtung: Ausrichtung.Right);
                y += hoehe;
            }
        }
        if (d.Positionen.Count == 0)
            y += 12 + b.Text(s.T("(noch keine Positionen)", "(no items yet)"), SpBeschreibung + 8, y + 12, 300, 10.5, farbe: Grau);

        y += 14;
        Umbruch(b.Text(d.Text, 94, 0, 630, 10.5, messen: true) + 50, tabellenkopf: false);
        y += b.Text(d.Text, 94, y, 630, 10.5, ausrichtung: Ausrichtung.Justified);
        b.Text($"{s.T("Zahlungsbedingungen", "Payment terms")}: {d.ZahlungszielTage} {s.T("Tage", "days")}", 94, y + 18, 630, 10.5);

        for (var i = 0; i < blaetter.Count; i++)
            BriefFuss(blaetter[i], s, i + 1, blaetter.Count);

        // Neue Seite, wenn der nächste Block nicht mehr über den Fuß passt
        void Umbruch(double bedarf, bool tabellenkopf = true)
        {
            if (y + bedarf <= SeitenEnde)
                return;
            b = Neu(dokument);
            blaetter.Add(b);
            BriefkopfLogo(b);
            b.Text($"{s.T("Angebot", "Quotation")} {d.Kennung} — {s.T("Fortsetzung", "continued")}", 94, 120, 500, 11, fett: true, farbe: Blau);
            // Steht auf der Folgeseite nur noch der Schlusstext, bleibt der Tabellenkopf weg
            y = tabellenkopf ? Tabellenkopf(b, 160, s) : 160;
        }
    }

    private static double Tabellenkopf(Blatt b, double y, Sprache s)
    {
        b.Text(s.T("Beschreibung", "Description"), SpBeschreibung, y, 200, 10.5, fett: true);
        b.Text(s.T("Menge", "Quantity"), SpMengeEnde - 110, y, 110, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
        b.Text(s.T("Einzelpreis", "Unit price"), SpPreisEnde - 70, y, 70, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
        b.Text(s.T("Steuern", "Taxes"), SpSteuerEnde - 70, y, 70, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
        b.Text(s.T("Betrag", "Amount"), SpBetragEnde - 80, y, 80, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
        b.Linie(94, y + 24, Rechts, y + 24, Grau, 1.2);
        return y + 25;
    }

    private static void BriefkopfLogo(Blatt b)
    {
        b.Text("rausoft", 524, 34, 200, 32, fett: true, farbe: Blau, ausrichtung: Ausrichtung.Right);
        b.Text("software development", 524, 70, 200, 7.5, fett: true, farbe: Dunkel, ausrichtung: Ausrichtung.Right, sperrung: 0.8);
    }

    private static void BriefFuss(Blatt b, Sprache s, int seite, int seiten)
    {
        b.Linie(94, 978, Rechts, 978, Linie);
        var spalten = new[]
        {
            $"Rausoft GmbH\nBöblinger Str. 25\n71229 Leonberg\n{s.T("Deutschland", "Germany")}",
            "Tel. +49 7152 31 961-0\ninfo@rausoft.de\nwww.rausoft.de\nwww.idprove.de",
            $"{s.T("Registergericht Stuttgart", "Stuttgart Local Court")}\nHRB 728593\n{s.T("USt-IdNr.", "VAT ID")} DE262976662",
            "Kreissparkasse Böblingen\nIBAN DE68 6035 0130 0000 0240 48\nBIC BBKRDE6BXXX",
        };
        for (var i = 0; i < spalten.Length; i++)
            b.Text(spalten[i], 94 + i * 157, 986, 155, 7.5);
        b.Text($"{s.T("Seite", "Page")} {seite} {s.T("von", "of")} {seiten}", 524, 1058, 200, 7.5, farbe: Grau, ausrichtung: Ausrichtung.Right);
    }

    // ---- Rechnung ------------------------------------------------------------------------
    // Sieht aus wie die Angebotsseite — ohne Deckblatt und Nachschaltseiten (MP 15.12.2026).

    /// <summary>
    /// Zeichnet einen Beleg — Rechnung, Gutschrift oder Storno: Briefbogen, Anschrift, Tabelle und
    /// Summen wie die Angebotsseite, deutsch oder englisch. Gutschrift und Storno nennen die
    /// Rechnung, auf die sie sich beziehen. Ein Probe-Beleg trägt oben „PROBE — NICHT VERSENDEN“.
    /// </summary>
    /// <param name="eRechnung">Das Rechnungs-XML (EN 16931) — damit wird das PDF zur ZUGFeRD-Rechnung: PDF/A-3 mit eingebetteter <c>factur-x.xml</c>.</param>
    public static byte[] RechnungErzeugen(RechnungPdfDaten d, byte[]? eRechnung = null)
    {
        var s = new Sprache(d.Sprache == AngebotRegeln.Englisch);
        var storno = d.Art == Rausoft.Erp.Domain.Subscriptions.RechnungArt.Storno;
        // Eine Rechnung aus dem Lauf, die unterm Strich negativ ist (Wechsel auf weniger), heißt ebenfalls Gutschrift
        var gutschrift = !storno && (d.Art == Rausoft.Erp.Domain.Subscriptions.RechnungArt.Gutschrift || d.Brutto < 0);
        var titel = storno ? s.T("Stornorechnung", "Cancellation invoice") : gutschrift ? s.T("Gutschrift", "Credit note") : s.T("Rechnung", "Invoice");

        var dokument = new RadFixedDocument();
        dokument.DocumentInfo.Author = "rausoft GmbH";
        dokument.DocumentInfo.Title = $"{titel} {d.Kennung} — {d.Kunde}";

        var blaetter = new List<Blatt>();
        var b = Neu(dokument);
        blaetter.Add(b);
        BriefkopfLogo(b);
        if (d.Probe)
        {
            b.Rechteck(94, 62, 250, 28, null, Rot, 1.5);
            b.Text("PROBE — NICHT VERSENDEN", 94, 70, 250, 9.5, fett: true, farbe: Rot, ausrichtung: Ausrichtung.Center, sperrung: 0.6);
        }
        b.Text($"Rausoft GmbH | Böblinger Str. 25 | 71229 Leonberg | {s.T("Deutschland", "Germany")}", 94, 176, 320, 8);
        b.Linie(94, 191, 400, 191, Hellgrau);
        var y = 210.0;
        y += b.Text(d.Kunde, 94, y, 330, 9.5);
        foreach (var zeile in d.Anschrift)
            y += b.Text(zeile, 94, y, 330, 9.5);

        var bezug = string.IsNullOrWhiteSpace(d.BezugKennung)
            ? null
            : d.BezugDatum is { } bezugDatum ? $"{d.BezugKennung} {s.T("vom", "of")} {s.Datum(bezugDatum)}" : d.BezugKennung;
        var meta = new List<(string, string)>
        {
            (storno ? s.T("Stornonr.:", "Cancellation no.:") : gutschrift ? s.T("Gutschriftsnr.:", "Credit note no.:") : s.T("Rechnungsnr.:", "Invoice no.:"), d.Kennung),
            (storno || gutschrift ? s.T("Datum:", "Date:") : s.T("Rechnungsdatum:", "Invoice date:"), s.Datum(d.Rechnungsdatum)),
        };
        if (bezug is not null)
            meta.Add((s.T("Zu Rechnung:", "For invoice:"), bezug));
        if (!string.IsNullOrWhiteSpace(d.Kundennummer))
            meta.Add((s.T("Kundennummer:", "Customer no.:"), d.Kundennummer));
        // Bei Reverse Charge Pflichtangabe; sonst steht sie da, wenn der Kunde eine hat
        if (!string.IsNullOrWhiteSpace(d.KundeUStIdNr))
            meta.Add((s.T("Ihre USt-IdNr.:", "Your VAT ID:"), d.KundeUStIdNr));
        if (d.LeistungVon is { } von && d.LeistungBis is { } bis)
            meta.Add((s.T("Leistungszeitraum:", "Service period:"), $"{s.Datum(von)} – {s.Datum(bis)}"));
        if (!string.IsNullOrWhiteSpace(d.Bestellnummer))
            meta.Add((s.T("Ihre Bestellnummer:", "Your order no.:"), d.Bestellnummer));
        if (!string.IsNullOrWhiteSpace(d.Kundenreferenz) && d.Kundenreferenz != d.Bestellnummer)
            meta.Add((s.T("Kundenreferenz:", "Your reference:"), d.Kundenreferenz));
        if (!string.IsNullOrWhiteSpace(d.AboNummer))
            meta.Add((s.T("Abonnement:", "Subscription:"), d.AboNummer));
        var my = 174.0;
        foreach (var (name, wert) in meta)
        {
            b.Text(name, 444, my, 130, 10.5);
            my += b.Text(wert, 578, my, 146, 10.5) + 4;
        }

        b.Text($"{titel} {d.Kennung}", 94, 362, 500, 15, fett: true, farbe: Blau);
        y = Tabellenkopf(b, 420, s);

        var steuer = d.Steuerfall switch
        {
            AngebotSteuerfall.Inland => $"{d.SteuerProzent:0.##}% {s.T("USt", "VAT")}",
            AngebotSteuerfall.EuAusland => s.T("0% USt EU", "0% VAT EU"),
            _ => s.T("0% USt", "0% VAT"),
        };
        foreach (var (einmalig, gruppenTitel) in new[] { (true, s.T("Einmalige Zahlung", "One-off payment")), (false, s.T("Abonnement", "Subscription")) })
        {
            var gruppe = d.Positionen.Where(p => p.Einmalig == einmalig).ToList();
            if (gruppe.Count == 0)
                continue;
            Umbruch(40);
            b.Rechteck(94, y, 630, 34, new RgbColor(235, 236, 238));
            b.Text(gruppenTitel, SpBeschreibung, y + 10, 300, 10.5, fett: true);
            b.Text(s.Eur(gruppe.Sum(p => p.Betrag)), SpBetragEnde - 150, y + 10, 150, 10.5, fett: true, ausrichtung: Ausrichtung.Right);
            y += 34;
            foreach (var p in gruppe)
            {
                // Unter der Bezeichnung: Erläuterung und — bei laufenden Zeilen — Zeitraum und Abo-Monate
                var zusatz = string.Join("\n", new[]
                {
                    p.Beschreibung,
                    p.Von is { } zv && p.Bis is { } zb
                        ? $"{(p.Gutschrift ? s.T("Gutschrift für ", "Credit for ") : "")}{s.Datum(zv)} – {s.Datum(zb)}{(p.Monate is { } m ? $" · {m} {(m == 1 ? s.T("Monat", "month") : s.T("Monate", "months"))}" : "")}"
                        : null,
                }.Where(t => !string.IsNullOrWhiteSpace(t)));
                var hoehe = 12 + b.Text(p.Bezeichnung, SpBeschreibung + 8, 0, 300, 10.5, messen: true)
                    + (zusatz.Length == 0 ? 0 : b.Text(zusatz, SpBeschreibung + 8, 0, 300, 10, messen: true)) + 12;
                Umbruch(hoehe);
                var zy = y + 12;
                var th = b.Text(p.Bezeichnung, SpBeschreibung + 8, zy, 300, 10.5);
                if (zusatz.Length > 0)
                    b.Text(zusatz, SpBeschreibung + 8, zy + th, 300, 10, farbe: Grau);
                b.Text($"{s.Zahl(p.Menge)} {s.T("Einheit(en)", "unit(s)")}", SpMengeEnde - 110, zy, 110, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(s.Zahl(p.Einzelpreis), SpPreisEnde - 70, zy, 70, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(steuer, SpSteuerEnde - 70, zy, 70, 10.5, ausrichtung: Ausrichtung.Right);
                b.Text(s.Eur(p.Betrag), SpBetragEnde - 80, zy, 80, 10.5, ausrichtung: Ausrichtung.Right);
                y += hoehe;
            }
        }

        // Summenblock rechts
        Umbruch(130, tabellenkopf: false);
        y += 10;
        b.Linie(444, y, Rechts, y, Grau, 1.2);
        y += 10;
        var ust = d.Steuerfall == AngebotSteuerfall.Inland ? $"{d.SteuerProzent:0.##} %" : "0 %";
        foreach (var (name, wert, fett) in new[]
                 {
                     (s.T("Nettobetrag", "Net amount"), s.Eur(d.Netto), false),
                     ($"{s.T("Umsatzsteuer", "VAT")} {ust}", s.Eur(d.Steuer), false),
                     (storno ? s.T("Stornobetrag", "Cancelled amount") : gutschrift ? s.T("Gutschriftsbetrag", "Credit total") : s.T("Rechnungsbetrag", "Invoice total"), s.Eur(d.Brutto), true),
                 })
        {
            b.Text(name, 444, y, 150, 10.5, fett: fett);
            b.Text(wert, SpBetragEnde - 120, y, 120, 10.5, fett: fett, ausrichtung: Ausrichtung.Right);
            y += 20;
        }

        y += 14;
        var schluss = new List<string>();
        if (storno && bezug is not null)
            schluss.Add(s.T($"Dieser Beleg hebt die Rechnung {bezug} vollständig auf.", $"This document cancels invoice {bezug} in full."));
        else if (gutschrift && bezug is not null)
            schluss.Add(s.T($"Gutschrift zur Rechnung {bezug}.", $"Credit note for invoice {bezug}."));
        if (!string.IsNullOrWhiteSpace(d.Grund))
            schluss.Add($"{s.T("Grund", "Reason")}: {d.Grund}");
        if (!storno && !gutschrift)
            schluss.Add(s.T(
                $"Zahlungsbedingungen: {d.ZahlungszielTage} Tage — bitte überweisen Sie den Rechnungsbetrag bis zum {s.Datum(d.Faellig)} unter Angabe der Rechnungsnummer.",
                $"Payment terms: {d.ZahlungszielTage} days — please transfer the invoice total by {s.Datum(d.Faellig)}, quoting the invoice number."));
        else
            schluss.Add(s.T(
                "Den Betrag verrechnen wir mit Ihrer nächsten Rechnung oder erstatten ihn auf Wunsch.",
                "We will offset the amount against your next invoice or refund it on request."));
        if (!storno && !gutschrift && d.LeistungVon is null)
            schluss.Add(s.T("Das Leistungsdatum entspricht dem Rechnungsdatum.", "The date of supply corresponds to the invoice date."));
        if (d.Positionen.Any(p => !p.Einmalig && p.Monate is not null && p.Preisangabe == AngebotPreisangabe.JeMonat))
            schluss.Add(s.T(
                "Die Einzelpreise des Abonnements gelten je Monat; berechnet wird im Voraus für den genannten Zeitraum, in ganzen Abo-Monaten.",
                "Subscription unit prices are per month; billed in advance for the period stated, in whole subscription months."));
        if (d.Steuerfall == AngebotSteuerfall.EuAusland)
            schluss.Add(s.T("Steuerschuldnerschaft des Leistungsempfängers (Reverse Charge).", "Reverse charge — VAT to be accounted for by the recipient."));
        else if (d.Steuerfall == AngebotSteuerfall.Drittland)
            schluss.Add(s.T("Nicht im Inland steuerbare Leistung.", "Service not taxable in Germany."));
        var text = string.Join("\n", schluss);
        Umbruch(b.Text(text, 94, 0, 630, 10.5, messen: true) + 20, tabellenkopf: false);
        b.Text(text, 94, y, 630, 10.5);

        for (var i = 0; i < blaetter.Count; i++)
            BriefFuss(blaetter[i], s, i + 1, blaetter.Count);
        var export = new Telerik.Documents.Fixed.FormatProviders.Pdf.PdfFormatProvider();
        if (eRechnung is not null)
        {
            // ZUGFeRD: PDF/A-3 mit dem XML als Anhang; „Comfort“ ist das Profil EN 16931
            dokument.EmbeddedFiles.AddZugferdInvoice(eRechnung, Telerik.Documents.Fixed.Model.EmbeddedFiles.ZugferdConformanceLevel.Comfort);
            export.ExportSettings.ComplianceLevel = Telerik.Documents.Fixed.FormatProviders.Pdf.Export.PdfComplianceLevel.PdfA3B;
        }
        return export.Export(dokument, null);

        void Umbruch(double bedarf, bool tabellenkopf = true)
        {
            if (y + bedarf <= SeitenEnde)
                return;
            b = Neu(dokument);
            blaetter.Add(b);
            BriefkopfLogo(b);
            b.Text($"{titel} {d.Kennung} — {s.T("Fortsetzung", "continued")}", 94, 120, 500, 11, fett: true, farbe: Blau);
            y = tabellenkopf ? Tabellenkopf(b, 160, s) : 160;
        }
    }

    // ---- Nachschaltseiten (aus der Preisliste) ------------------------------------------
    // Feste Texte stehen hier deutsch und englisch (Wortlaut der bisherigen Nachschaltseiten);
    // die Texte der Preisliste übersetzt der Uebersetzer aus dem Wiki — fehlt dort etwas, bleibt es deutsch.

    private static double Seitenkopf(Blatt b, string abschnitt, string rubrik, string titel, string? einleitung)
    {
        Wortmarke(b, Links, 40, 24);
        b.Text(abschnitt.ToUpperInvariant(), 424, 50, 300, 7.5, fett: true, farbe: Hellgrau, ausrichtung: Ausrichtung.Right, sperrung: 1.2);
        b.Linie(Links, 82, Rechts, 82, Linie);
        b.Text(rubrik.ToUpperInvariant(), Links, 104, Inhalt, 8.5, fett: true, farbe: Rot, sperrung: 2);
        var y = 124 + b.Text(titel, Links, 124, Inhalt, 24, fett: true);
        if (einleitung is not null)
            y += 8 + b.Text(einleitung, Links, y + 8, Inhalt - 20, 11, farbe: Grau);
        return y + 20;
    }

    private static void Seitenfuss(Blatt b, string produkt, string abschnitt)
    {
        b.Linie(Links, 1066, Rechts, 1066, Linie);
        b.Text("rausoft GmbH · Böblinger Straße 25 · 71229 Leonberg · www.idprove.de", Links, 1076, 400, 8.5, farbe: Hellgrau);
        b.Text($"{produkt} · {abschnitt}", 424, 1076, 300, 8.5, farbe: Hellgrau, ausrichtung: Ausrichtung.Right);
    }

    private static string Konditionen(PreislisteDaten p, Uebersetzer u) =>
        p.Konditionen is { } k ? u.Text(k) : u.T("Alle Preise pro Monat, zzgl. MwSt., Abrechnung jährlich im Voraus.",
            "All prices per month, excluding VAT, billed annually in advance.");

    private static void Leistungsumfang(Blatt b, PreislisteDaten p, KatalogMarkierung m, Uebersetzer u)
    {
        var zahl = Zahlwort(p.Stufen.Count, u);
        var y = Seitenkopf(b, u.T("Leistungsumfang & Preise", "Scope of Services & Pricing"),
            u.T($"Die {zahl} Lizenz-Stufen", $"{zahl} licence tiers"),
            u.T($"{p.Produkt} — ein Modell, {zahl} Stufen", $"{p.Produkt} — one model, {zahl.ToLowerInvariant()} tiers"),
            u.T("Cloudbasierte Sanktionslistenprüfung aus Deutschland. Sie zahlen nach Anzahl Ihrer Stammdatensätze und prüfen, " +
                "so oft Sie wollen — die Prüfungshäufigkeit hat keinen Einfluss auf den Preis.",
                "Cloud-based sanctions screening from Germany. Pricing is based on the number of master data records. " +
                "Screen as often as you like — screening frequency does not affect the price."));

        // Karten je Stufe: erst messen, dann in gleicher Höhe zeichnen
        var anzahl = Math.Max(1, p.Stufen.Count);
        const double abstand = 14;
        var kartenBreite = (Inhalt - abstand * (anzahl - 1)) / anzahl;
        var hoehe = p.Stufen.Select((stufe, i) => Stufenkarte(b, stufe, Links + i * (kartenBreite + abstand), y, kartenBreite, 0, false, true, u)).Max();
        for (var i = 0; i < p.Stufen.Count; i++)
            Stufenkarte(b, p.Stufen[i], Links + i * (kartenBreite + abstand), y, kartenBreite, hoehe, Gleich(p.Stufen[i].Schluessel, m.Stufe), false, u);
        y += hoehe + 26;

        b.Text(u.T("PREIS NACH STAMMDATEN-VOLUMEN", "PRICING BY MASTER DATA VOLUME"), Links, y, Inhalt, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
        y += 18;
        var spalte = (Inhalt - 200) / anzahl;
        b.Rechteck(Links, y, Inhalt, 30, Dunkel);
        b.Text(u.T("STAMMDATEN", "MASTER DATA RECORDS"), Links + 16, y + 10, 180, 8, fett: true, farbe: Weiss, sperrung: 0.8);
        for (var i = 0; i < p.Stufen.Count; i++)
            b.Text(p.Stufen[i].Name, Links + 200 + i * spalte, y + 10, spalte - 16, 8, fett: true, farbe: Weiss, ausrichtung: Ausrichtung.Right, sperrung: 0.8);
        y += 30;
        const double zeile = 25;
        foreach (var v in p.Volumenstufen)
        {
            var gewaehlt = m.Stufe is not null && v.Stammdaten == m.Stammdaten;
            if (gewaehlt)
                b.Rechteck(Links, y, Inhalt, zeile, RotHell);
            // Ein Label mit Buchstaben („ab 10 Mio“) steht im Wiki zur Übersetzung, reine Zahlen setzt die Sprache selbst
            b.Text(v.Label is { } label && label.Any(char.IsLetter) ? u.Text(label) : u.Zahl(v.Stammdaten), Links + 16, y + 7, 180, 10, fett: true);
            for (var i = 0; i < p.Stufen.Count; i++)
            {
                var preis = v.Preise.GetValueOrDefault(p.Stufen[i].Schluessel);
                var zelle = gewaehlt && Gleich(p.Stufen[i].Schluessel, m.Stufe);
                b.Text(preis is { IstLeer: false } ? u.Preis(preis) : "—", Links + 200 + i * spalte, y + 7, spalte - 16, 10,
                    fett: zelle, farbe: preis is { IstLeer: false } ? Dunkel : Hellgrau, ausrichtung: Ausrichtung.Right);
                if (zelle)
                    b.Rechteck(Links + 200 + i * spalte + spalte - 96, y + 2, 90, zeile - 4, null, Rot, 1.8);
            }
            b.Linie(Links, y + zeile, Rechts, y + zeile, Linie, 0.6);
            y += zeile;
        }
        b.Text(Konditionen(p, u), Links, y + 12, Inhalt, 8.5, farbe: Hellgrau);
        Seitenfuss(b, p.Produkt, u.T("Leistungsumfang", "Scope of Services"));
    }

    /// <summary>Zeichnet (oder misst) die Karte einer Stufe; die gewählte ist rot umrandet.</summary>
    private static double Stufenkarte(Blatt b, PreislisteStufe stufe, double x, double y, double breite, double hoehe, bool gewaehlt, bool messen, Uebersetzer u)
    {
        if (!messen)
            b.Rechteck(x, y, breite, hoehe, gewaehlt ? Weiss : Flaeche, gewaehlt ? Rot : Linie, gewaehlt ? 2.2 : 0.8);
        const double rand = 16;
        var innen = breite - 2 * rand;
        var cy = y + rand;
        cy += 4 + b.Text(stufe.Name, x + rand, cy, innen, 14, fett: true, messen: messen);
        var volumen = stufe.VolumenHinweis is { } hinweis ? u.Text(hinweis)
            : stufe.VolumenVon is { } von && stufe.VolumenBis is { } bis ? $"{u.Zahl(von)} – {u.Zahl(bis)} {u.T("Stammdaten", "records")}"
            : stufe.VolumenVon is { } ab ? u.T($"ab {u.Zahl(ab)} Stammdaten", $"From {u.Zahl(ab)} records") : null;
        if (volumen is not null)
            cy += 2 + b.Text(volumen, x + rand, cy, innen, 9.5, farbe: Grau, messen: messen);
        var setup = stufe.SetupEinmalig is not { IstLeer: false } einrichtung ? null
            : einrichtung.Zahl == 0 ? u.T("Einrichtung kostenlos", "Free setup")
            : u.T($"Einrichtung {u.Preis(einrichtung)}", einrichtung.Zahl is null ? $"Setup: {u.Preis(einrichtung)}" : $"Setup {u.Preis(einrichtung)}");
        if (setup is not null)
            cy += b.Text(setup, x + rand, cy, innen, 9.5, fett: true, messen: messen);
        cy += 10;
        if (!messen)
            b.Linie(x + rand, cy, x + breite - rand, cy, Linie);
        cy += 12;
        foreach (var merkmal in stufe.Merkmale.Where(e => !Intern(e.Sichtbarkeit)))
        {
            if (!messen)
                b.Rechteck(x + rand, cy + 3, 7, 7, merkmal.Enthalten ? Rot : Hellgrau);
            cy += 7 + b.Text(u.Text(merkmal.Text), x + rand + 16, cy, innen - 16, 9, farbe: merkmal.Enthalten ? Dunkel : Hellgrau, messen: messen);
        }
        return cy + rand - 7 - y;
    }

    private static void Erweiterungen(Blatt b, PreislisteDaten p, KatalogMarkierung m, Uebersetzer u)
    {
        var y = Seitenkopf(b, u.T("Add-ons & Module", "Add-ons & Modules"), u.T("Erweiterungen", "Extensions"),
            u.T("Modular erweiterbar", "A modular solution"),
            u.T("Ergänzen Sie ID.prove um zusätzliche Funktionen, Listen und Benutzer. Alle Preise pro Monat, zzgl. MwSt.",
                "Extend ID.prove with additional features, lists and users. All prices per month, excluding VAT."));

        var addons = p.Addons.Where(a => !Intern(a.Sichtbarkeit)).ToList();
        if (addons.Count > 0)
        {
            b.Text(u.T("ADD-ONS & MODULE", "ADD-ONS & MODULES"), Links, y, Inhalt, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
            y += 18;
            b.Rechteck(Links, y, Inhalt, 28, Flaeche, Linie, 0.6);
            b.Text("ADD-ON", Links + 14, y + 9, 140, 7.5, fett: true, farbe: Hellgrau, sperrung: 0.8);
            b.Text(u.T("BESCHREIBUNG", "DESCRIPTION"), Links + 160, y + 9, 240, 7.5, fett: true, farbe: Hellgrau, sperrung: 0.8);
            b.Text(u.T("VERFÜGBAR AB", "AVAILABLE FROM"), Links + 395, y + 9, 150, 7.5, fett: true, farbe: Hellgrau, sperrung: 0.8);
            b.Text(u.T("PREIS", "PRICE"), Links + 540, y + 9, 100, 7.5, fett: true, farbe: Hellgrau, ausrichtung: Ausrichtung.Right, sperrung: 0.8);
            y += 28;
            foreach (var a in addons)
            {
                var name = u.Text(a.Name);
                var beschreibung = a.Beschreibung is { } text ? u.Text(text) : "";
                var ab = string.Join(" · ", new[]
                    {
                        p.Stufen.FirstOrDefault(st => Gleich(st.Schluessel, a.VerfuegbarAb))?.Name,
                        a.VerfuegbarkeitHinweis is { } hinweis ? u.Text(hinweis) : null,
                    }.Where(t => !string.IsNullOrWhiteSpace(t)));
                var preis = a.PreisMonat is not { IstLeer: false } pm ? "—" : pm.Zahl == 0 ? u.T("inklusive", "Included") : u.Preis(pm);
                var hoehe = 20 + new[]
                {
                    b.Text(name, 0, 0, 140, 9.5, fett: true, messen: true),
                    b.Text(beschreibung, 0, 0, 220, 9, messen: true),
                    b.Text(ab, 0, 0, 150, 8.5, messen: true),
                }.Max();
                b.Text(name, Links + 14, y + 10, 140, 9.5, fett: true);
                b.Text(beschreibung, Links + 160, y + 10, 220, 9, farbe: Grau);
                b.Text(ab, Links + 395, y + 10, 150, 8.5, farbe: Hellgrau);
                b.Text(preis, Links + 540, y + 10, 100, 9.5, fett: true, ausrichtung: Ausrichtung.Right);
                if (a.EinrichtungEinmalig is { IstLeer: false } einrichtung && einrichtung.Zahl != 0)
                    b.Text($"+ {u.Preis(einrichtung)} {u.T("Einrichtung", "setup")}", Links + 520, y + 24, 120, 8, farbe: Hellgrau, ausrichtung: Ausrichtung.Right);
                if (m.Addons.Contains(a.Schluessel))
                    b.Rechteck(Links + 1, y + 2, Inhalt - 2, hoehe - 4, null, Rot, 1.8);
                b.Linie(Links, y + hoehe, Rechts, y + hoehe, Linie, 0.6);
                y += hoehe;
            }
            y += 26;
        }

        const double halb = (Inhalt - 24) / 2;
        var links = y;
        if (p.SanktionslistenPakete is { Pakete.Count: > 0 } pakete)
        {
            b.Text(u.T("SANKTIONSLISTEN-PAKETE", "SANCTIONS LIST PACKAGES"), Links, links, halb, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
            links += 18;
            foreach (var paket in pakete.Pakete)
            {
                var listen = paket.Listen.Count > 0 ? string.Join(", ", paket.Listen.Take(4)) + (paket.Listen.Count > 4 ? " …" : "")
                    : paket.Hinweis is { } hinweis ? u.Text(hinweis) : null;
                var hoehe = listen is null ? 30.0 : 44;
                b.Text(u.Text(paket.Name), Links + 12, links + 9, halb - 130, 9.5, fett: true);
                if (listen is not null)
                    b.Text(listen, Links + 12, links + 24, halb - 130, 8.5, farbe: Grau);
                b.Text(paket.Listen.Count > 0 ? paket.Listen.Count.ToString(CultureInfo.InvariantCulture) : "1", Links + halb - 120, links + 9, 40, 9.5,
                    farbe: Hellgrau, ausrichtung: Ausrichtung.Right);
                b.Text(paket.PreisMonat is { } preis ? u.Preis(preis) : "—", Links + halb - 80, links + 9, 68, 9.5, fett: true, ausrichtung: Ausrichtung.Right);
                if (m.Pakete.Contains(paket.Schluessel))
                    b.Rechteck(Links + 1, links + 2, halb - 2, hoehe - 4, null, Rot, 1.8);
                b.Linie(Links, links + hoehe, Links + halb, links + hoehe, Linie, 0.6);
                links += hoehe;
            }
            b.Text(u.T($"In allen Stufen inklusive: {pakete.Standardlisten.Count} Standardlisten (EU, UN, US).",
                $"All tiers include: {pakete.Standardlisten.Count} standard lists (EU, UN, US)."), Links, links + 10, halb, 8.5, farbe: Hellgrau);
        }

        if (p.BenutzerStaffel is { Stufen.Count: > 0 } staffel)
        {
            var x = Links + halb + 24;
            var rechts = y;
            b.Text(u.T("BENUTZER-PAKETE", "USER PACKAGES"), x, rechts, halb, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
            rechts += 18;
            // Es zählen alle Benutzer, auch die in der Stufe enthaltenen (MP 15.12.2026)
            var gewaehlt = m.BenutzerPauschale || m.ZusatzBenutzer <= 0 ? null
                : Angebotskatalog.BenutzerStufe(p, m.ZusatzBenutzer + (p.Stufen.FirstOrDefault(s => string.Equals(s.Schluessel, m.Stufe, StringComparison.OrdinalIgnoreCase))?.InklusiveBenutzer ?? 0));
            foreach (var stufe in staffel.Stufen)
            {
                b.Text(stufe.Bis is { } bis ? $"{stufe.Von} – {bis} {u.T("Benutzer", "users")}"
                    : u.T($"ab {stufe.Von} Benutzer", $"{stufe.Von} or more users"), x + 12, rechts + 9, halb - 110, 9.5);
                b.Text(stufe.PreisProBenutzerMonat is { } preis ? u.Preis(preis, preis.Zahl is null ? -1 : 2) : "—",
                    x + halb - 100, rechts + 9, 88, 9.5, fett: true, ausrichtung: Ausrichtung.Right);
                if (ReferenceEquals(stufe, gewaehlt))
                    b.Rechteck(x + 1, rechts + 2, halb - 2, 26, null, Rot, 1.8);
                b.Linie(x, rechts + 30, x + halb, rechts + 30, Linie, 0.6);
                rechts += 30;
            }
            foreach (var pauschale in staffel.Pauschalen ?? [])
            {
                var nur = p.Stufen.FirstOrDefault(st => Gleich(st.Schluessel, pauschale.NurStufe))?.Name;
                b.Text(u.Text(pauschale.Name) + (nur is null ? "" : u.T($" (nur {nur})", $" ({nur} only)")), x + 12, rechts + 9, halb - 110, 9.5);
                b.Text(pauschale.PreisMonat is { } preis ? u.Preis(preis) : "—", x + halb - 100, rechts + 9, 88, 9.5, fett: true, ausrichtung: Ausrichtung.Right);
                if (m.BenutzerPauschale)
                    b.Rechteck(x + 1, rechts + 2, halb - 2, 26, null, Rot, 1.8);
                b.Linie(x, rechts + 30, x + halb, rechts + 30, Linie, 0.6);
                rechts += 30;
            }
            if (staffel.Hinweis is { } hinweis)
                b.Text(u.Text(hinweis), x, rechts + 10, halb, 8.5, farbe: Hellgrau);
        }
        Seitenfuss(b, p.Produkt, u.T("Add-ons & Module", "Add-ons & Modules"));
    }

    private static void Worldcheck(Blatt b, PreislisteDaten p, KatalogMarkierung m, Uebersetzer u)
    {
        var wc = p.Worldcheck!;
        var y = Seitenkopf(b, "World-Check", u.T("Zusatzdaten · LSEG World-Check", "Additional data · LSEG World-Check"),
            u.T("World-Check — Premium-Compliance-Daten", "World-Check — Premium Compliance Data"),
            u.T("Die Standard-Sanktionslisten (EU, UN, US) zeigen, wer selbst gelistet ist. Sanktionen können aber auch Unternehmen " +
                "betreffen, die gelisteten Personen gehören oder von ihnen kontrolliert werden, ohne selbst auf einer Liste zu stehen. " +
                "Mit LSEG World-Check ergänzen Sie Ihre Prüfung in ID.prove um diese Informationen.",
                "Standard sanctions lists (EU, UN, US) identify directly listed parties. Sanctions can also apply to companies owned or " +
                "controlled by listed individuals, even if those companies are not listed themselves. LSEG World-Check adds this " +
                "information to your screening in ID.prove."));

        const double abstand = 14;
        var breite = (Inhalt - abstand * (wc.Pakete.Count - 1)) / wc.Pakete.Count;
        for (var i = 0; i < wc.Pakete.Count; i++)
        {
            var paket = wc.Pakete[i];
            var gewaehlt = Gleich(paket.Schluessel, m.WorldcheckPaket);
            var x = Links + i * (breite + abstand);
            b.Rechteck(x, y, breite, 70, gewaehlt ? Weiss : Flaeche, gewaehlt ? Rot : Linie, gewaehlt ? 2.2 : 0.8);
            b.Text(paket.Name, x + 16, y + 16, breite - 32, 14, fett: true);
            // Der Untertitel der Preisliste ist interne Vertriebssprache („Massenmarkt“, „Premium“) —
            // der Kunde liest den Wortlaut der bisherigen Nachschaltseiten; unbekannte Pakete bleiben ohne.
            var untertitel = paket.Schluessel.ToLowerInvariant() switch
            {
                "sanctions-only" => u.T("Explizite und implizite Sanktionen", "Explicit and implicit sanctions"),
                "full-file" => u.T("Erweiterte Daten für KYC und Geldwäscheprävention", "Extended data for KYC and anti-money laundering"),
                _ => null,
            };
            if (untertitel is not null)
                b.Text(untertitel, x + 16, y + 40, breite - 32, 9.5, farbe: Grau);
        }
        y += 70 + 26;

        b.Text(u.T("PREIS NACH STAMMDATEN-VOLUMEN", "PRICING BY MASTER DATA VOLUME"), Links, y, Inhalt, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
        y += 18;
        var spalte = (Inhalt - 200) / wc.Pakete.Count;
        b.Rechteck(Links, y, Inhalt, 30, Dunkel);
        b.Text(u.T("STAMMDATEN", "MASTER DATA"), Links + 16, y + 10, 180, 8, fett: true, farbe: Weiss, sperrung: 0.8);
        for (var i = 0; i < wc.Pakete.Count; i++)
            b.Text(wc.Pakete[i].Name.ToUpperInvariant(), Links + 200 + i * spalte, y + 10, spalte - 16, 8, fett: true, farbe: Weiss,
                ausrichtung: Ausrichtung.Right, sperrung: 0.8);
        y += 30;
        const double zeile = 25;
        foreach (var menge in wc.Pakete.SelectMany(x => x.Staffel.Select(st => st.Stammdaten)).Distinct().Order())
        {
            var gewaehlt = m.WorldcheckPaket is not null && menge == m.WorldcheckStammdaten;
            if (gewaehlt)
                b.Rechteck(Links, y, Inhalt, zeile, RotHell);
            b.Text(u.Zahl(menge), Links + 16, y + 7, 180, 10, fett: true);
            for (var i = 0; i < wc.Pakete.Count; i++)
            {
                var preis = wc.Pakete[i].Staffel.FirstOrDefault(st => st.Stammdaten == menge)?.PreisMonat;
                var zelle = gewaehlt && Gleich(wc.Pakete[i].Schluessel, m.WorldcheckPaket);
                b.Text(preis is { IstLeer: false } ? u.Preis(preis) : "—", Links + 200 + i * spalte, y + 7, spalte - 16, 10,
                    fett: zelle, farbe: preis is { IstLeer: false } ? Dunkel : Hellgrau, ausrichtung: Ausrichtung.Right);
                if (zelle)
                    b.Rechteck(Links + 200 + i * spalte + spalte - 96, y + 2, 90, zeile - 4, null, Rot, 1.8);
            }
            b.Linie(Links, y + zeile, Rechts, y + zeile, Linie, 0.6);
            y += zeile;
        }
        var ab = p.Stufen.FirstOrDefault(st => Gleich(st.Schluessel, wc.VerfuegbarAb))?.Name;
        y += 12 + b.Text(u.T("Alle Preise pro Monat, zzgl. MwSt., Abrechnung jährlich im Voraus. Größere Volumen auf Anfrage.",
                             "All prices per month, excluding VAT, billed annually in advance. Larger volumes on request.") +
                         (ab is null ? "" : u.T($" Verfügbar ab {ab}.", $" Available from {ab}.")), Links, y + 12, Inhalt, 8.5, farbe: Hellgrau);
        y += 22;
        b.Rechteck(Links, y, Inhalt, 50, Weiss, Linie, 0.8);
        b.Text(u.T("HINWEIS", "NOTE"), Links + 16, y + 12, 60, 7.5, fett: true, farbe: Hellgrau, sperrung: 1.4);
        b.Text(u.T("Ein World-Check-Treffer zeigt ein mögliches Risiko und einen Anlass zur näheren Prüfung an. Er bedeutet nicht, " +
                   "dass von der betroffenen Person oder dem Unternehmen zwingend ein Risiko ausgeht.",
                   "A World-Check match indicates a potential risk and a reason for closer review. It does not mean that the individual " +
                   "or company concerned necessarily poses a risk."), Links + 84, y + 10, Inhalt - 100, 9, farbe: Grau);
        Seitenfuss(b, p.Produkt, "World-Check");
    }

    private static void Sicherheit(Blatt b, PreislisteDaten p, Uebersetzer u)
    {
        var y = Seitenkopf(b, u.T("Sicherheit & Mehrwert", "Security & Benefits"), u.T("Sicherheit & Hosting", "Security & Hosting"),
            u.T("Cloud aus Deutschland", "Cloud hosting in Germany"),
            p.Onprem is { } onprem && !Intern(onprem.Sichtbarkeit) ? u.Text(onprem.Text) : null);

        var karten = (p.Sicherheit ?? []).Where(e => !string.IsNullOrWhiteSpace(e.TextExtern))
            .Select(e => (Thema: u.Text(e.Thema), Text: u.Text(e.TextExtern!))).ToList();
        const double abstand = 14;
        var breite = (Inhalt - 2 * abstand) / 3;
        for (var start = 0; start < karten.Count; start += 3)
        {
            var reihe = karten.Skip(start).Take(3).ToList();
            var hoehe = 44 + reihe.Max(k => b.Text(k.Text, 0, 0, breite - 32, 9, messen: true));
            for (var i = 0; i < reihe.Count; i++)
            {
                var x = Links + i * (breite + abstand);
                b.Rechteck(x, y, breite, hoehe, Flaeche, Linie, 0.8);
                b.Text(reihe[i].Thema, x + 16, y + 14, breite - 32, 11, fett: true);
                b.Text(reihe[i].Text, x + 16, y + 32, breite - 32, 9, farbe: Grau);
            }
            y += hoehe + abstand;
        }

        var gruende = (p.WarumIdprove ?? []).Select(g => (Titel: u.Text(g.Titel), Text: u.Text(g.Text))).ToList();
        if (gruende.Count > 0)
        {
            y += 12;
            b.Text(u.T("WARUM ID.PROVE", "WHY ID.PROVE"), Links, y, Inhalt, 8, fett: true, farbe: Hellgrau, sperrung: 1.6);
            y += 18;
            var halb = (Inhalt - 64) / 2;
            var hoehen = new List<double>();
            for (var start = 0; start < gruende.Count; start += 2)
                hoehen.Add(34 + gruende.Skip(start).Take(2).Max(g => b.Text(g.Text, 0, 0, halb - 10, 9.5, messen: true)));
            b.Rechteck(Links, y, Inhalt, hoehen.Sum() + 28, Dunkel);
            var gy = y + 22;
            for (var start = 0; start < gruende.Count; start += 2)
            {
                var reihe = gruende.Skip(start).Take(2).ToList();
                for (var i = 0; i < reihe.Count; i++)
                {
                    var x = Links + 26 + i * (halb + 12);
                    b.Text(reihe[i].Titel, x, gy, halb - 10, 11.5, fett: true, farbe: Weiss);
                    b.Text(reihe[i].Text, x, gy + 18, halb - 10, 9.5, farbe: new RgbColor(205, 205, 205));
                }
                gy += hoehen[start / 2];
            }
        }
        Seitenfuss(b, p.Produkt, u.T("Sicherheit & Mehrwert", "Security & Benefits"));
    }

    private static void Kontakt(Blatt b, PreislisteDaten p, Uebersetzer u)
    {
        var y = Seitenkopf(b, u.T("Kontakt", "Contact"), u.T("Nächster Schritt", "Next step"),
            u.T("Lassen Sie uns das\nGespräch fortsetzen.", "Let's continue\nthe conversation."), null);
        y += b.Text(u.T("Wir zeigen Ihnen die Software gerne live in einer kurzen Online-Demo und beantworten Ihre Fragen zu diesem Angebot. " +
                        "Eine halbe Stunde genügt, um die wichtigsten Punkte zu klären.",
                        "We would be happy to show you the software in a short live online demo and answer your questions about this quotation. " +
                        "Half an hour is enough to address the key points."), Links, y, 480, 11, farbe: Grau) + 30;
        foreach (var (name, wert) in new[] { ("WEB", "www.idprove.de"), (u.T("E-MAIL", "EMAIL"), "vertrieb@idprove.de"), (u.T("TELEFON", "PHONE"), "+49 7152 31961-0") })
        {
            b.Linie(Links, y, Links + 460, y, Linie);
            b.Text(name, Links, y + 18, 90, 7.5, farbe: Hellgrau, sperrung: 1.6);
            b.Text(wert, Links + 92, y + 14, 360, 12);
            y += 48;
        }
        b.Linie(Links, y, Links + 460, y, Linie);

        b.Rechteck(Links, 962, 72, 4, Rot);
        Wortmarke(b, Links, 976, 30);
        b.Text("SANCTIONS SCREENING EXPERTISE", Links, 1016, 300, 7, fett: true, sperrung: 0.4);
        var stand = p.Stand.Length == 7 ? $"{p.Stand[5..]}/{p.Stand[..4]}" : p.Stand;
        b.Text(u.T(
            "Ein Produkt der rausoft GmbH\nBöblinger Straße 25 · 71229 Leonberg\nAmtsgericht Stuttgart HRB 728593 · USt-IdNr. DE262976662\n" +
            $"Geschäftsführer: Marcus Rau, Matthias Pätzold\nAlle Preise zzgl. MwSt. · Stand: {stand}\nÄnderungen und Irrtümer vorbehalten.",
            "A product of rausoft GmbH\nBöblinger Straße 25 · 71229 Leonberg\nStuttgart Local Court HRB 728593 · VAT ID DE262976662\n" +
            $"Managing Directors: Marcus Rau, Matthias Pätzold\nAll prices exclude VAT · As of: {stand}\nSubject to change. Errors excepted."),
            420, 934, 304, 8.5, farbe: Hellgrau);
        Seitenfuss(b, p.Produkt, u.T("Kontakt", "Contact"));
    }

    // ---- Hilfen -------------------------------------------------------------------------

    /// <summary>„ID.prove“ als Schriftzug — bis die Logo-Dateien vom Marketing vorliegen.</summary>
    private static void Wortmarke(Blatt b, double x, double y, double groesse)
    {
        var breite = b.Text("ID.", x, y, 200, groesse, fett: true, farbe: Rot, breiteMessen: true);
        b.Text("prove", x + breite, y, 300, groesse, fett: true, kursiv: true);
    }

    private static readonly CultureInfo DeKultur = CultureInfo.GetCultureInfo("de-DE");

    private static string Zahlwort(int anzahl, Uebersetzer u) => anzahl switch
    {
        2 => u.T("zwei", "Two"), 3 => u.T("drei", "Three"), 4 => u.T("vier", "Four"), 5 => u.T("fünf", "Five"),
        _ => anzahl.ToString(CultureInfo.InvariantCulture),
    };

    private static bool Intern(string? sichtbarkeit) => string.Equals(sichtbarkeit, "intern", StringComparison.OrdinalIgnoreCase);

    private static bool Gleich(string? a, string? b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private sealed class Sprache(bool englisch)
    {
        private readonly CultureInfo _kultur = CultureInfo.GetCultureInfo(englisch ? "en-GB" : "de-DE");
        public bool Englisch => englisch;
        public string T(string deutsch, string englischerText) => englisch ? englischerText : deutsch;
        public string Zahl(decimal zahl) => zahl.ToString("N2", _kultur);
        public string Eur(decimal betrag) => betrag.ToString("N2", _kultur) + " €";
        public string Datum(DateOnly tag) => englisch ? tag.ToString("d MMM yyyy", _kultur) : tag.ToString("dd.MM.yyyy", _kultur);
    }

    /// <summary>Eine Seite mit den wenigen Zeichenfunktionen, die das Angebot braucht.</summary>
    private sealed class Blatt(RadFixedPage seite)
    {
        private readonly FixedContentEditor _ed = new(seite);

        /// <returns>Höhe des gesetzten Texts (oder seine Breite, wenn <paramref name="breiteMessen"/>).</returns>
        public double Text(string text, double x, double y, double breite, double groesse, bool fett = false, RgbColor? farbe = null,
            Ausrichtung ausrichtung = Ausrichtung.Left, double sperrung = 0, bool kursiv = false, bool messen = false, bool breiteMessen = false)
        {
            if (string.IsNullOrEmpty(text))
                return 0;
            var block = new Block();
            block.TextProperties.FontSize = groesse;
            if (!block.TextProperties.TrySetFont(Schrift, kursiv ? FontStyles.Italic : FontStyles.Normal, fett ? FontWeights.Bold : FontWeights.Normal))
                block.TextProperties.Font = fett ? FontsRepository.HelveticaBold : FontsRepository.Helvetica;
            if (sperrung > 0)
                block.TextProperties.CharacterSpacing = sperrung;
            block.GraphicProperties.FillColor = farbe ?? Dunkel;
            block.HorizontalAlignment = ausrichtung;
            var zeilen = text.Replace("\r", "").Split('\n');
            for (var i = 0; i < zeilen.Length; i++)
            {
                if (i > 0)
                    block.InsertLineBreak();
                if (zeilen[i].Length > 0)
                    block.InsertText(zeilen[i]);
            }
            var bedarf = block.Measure(new Size(breite, 20000), CancellationToken.None);
            if (!messen)
            {
                _ed.Position = new MatrixPosition();
                _ed.Position.Translate(x, y);
                _ed.DrawBlock(block, new Size(breite, bedarf.Height));
            }
            return breiteMessen ? bedarf.Width : bedarf.Height;
        }

        public void Rechteck(double x, double y, double breite, double hoehe, RgbColor? fuellung, RgbColor? rand = null, double dicke = 1)
        {
            _ed.Position = new MatrixPosition();
            _ed.GraphicProperties.IsFilled = fuellung is not null;
            if (fuellung is not null)
                _ed.GraphicProperties.FillColor = fuellung;
            _ed.GraphicProperties.IsStroked = rand is not null;
            if (rand is not null)
            {
                _ed.GraphicProperties.StrokeColor = rand;
                _ed.GraphicProperties.StrokeThickness = dicke;
            }
            _ed.DrawRectangle(new Rect(x, y, breite, hoehe));
        }

        public void Linie(double x1, double y1, double x2, double y2, RgbColor farbe, double dicke = 1)
        {
            _ed.Position = new MatrixPosition();
            _ed.GraphicProperties.IsFilled = false;
            _ed.GraphicProperties.IsStroked = true;
            _ed.GraphicProperties.StrokeColor = farbe;
            _ed.GraphicProperties.StrokeThickness = dicke;
            _ed.DrawLine(new Point(x1, y1), new Point(x2, y2));
        }
    }
}
