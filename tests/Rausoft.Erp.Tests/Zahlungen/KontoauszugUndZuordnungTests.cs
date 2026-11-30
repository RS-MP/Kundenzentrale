using System.Text;
using Rausoft.Erp.Domain.Zahlungen;

namespace Rausoft.Erp.Tests.Zahlungen;

/// <summary>
/// Kontoauszug im Format CSV-MT940 lesen und Zahlungseingänge den offenen Rechnungen zuordnen.
/// Alle Namen, Konten und Beträge sind erfunden.
/// </summary>
public class KontoauszugUndZuordnungTests
{
    private const string Kopf =
        "\"Auftragskonto\";\"Buchungstag\";\"Valutadatum\";\"Buchungstext\";\"Verwendungszweck\";\"Beguenstigter/Zahlungspflichtiger\";\"Kontonummer\";\"BLZ\";\"Betrag\";\"Waehrung\";\"Info\"\n";

    private static string Zeile(string tag, string zweck, string name, string betrag, string info = "Umsatz gebucht") =>
        $"\"DE00123456780000000001\";\"{tag}\";\"{tag}\";\"GUTSCHR. UEBERWEISUNG\";\"{zweck}\";\"{name}\";\"DE00999999990000000002\";\"TESTDEFFXXX\";\"{betrag}\";\"EUR\";\"{info}\"\n";

    // --- Lesen ---------------------------------------------------------------------------

    [Fact]
    public void NurGebuchteEingaengeWerdenUebernommen()
    {
        var text = Kopf
                   + Zeile("24.11.26", "RE/2026/00123 Kd 4711", "Muster GmbH", "1.190,00")
                   + Zeile("24.11.26", "Gehalt November", "Erika Beispiel", "-3.200,00")
                   + Zeile("25.11.26", "RE/2026/00124", "Beispiel AG", "59,50", "Umsatz vorgemerkt")
                   + Zeile("25.11.26", "Miete", "Vermieter KG", "-800,00");

        var inhalt = KontoauszugLeser.Lesen(text);

        Assert.Null(inhalt.Fehler);
        var eingang = Assert.Single(inhalt.Eingaenge);
        Assert.Equal(new DateOnly(2026, 11, 24), eingang.Buchungstag);
        Assert.Equal(1190.00m, eingang.Betrag);
        Assert.Equal("Muster GmbH", eingang.Zahler);
        Assert.Equal("EUR", eingang.Waehrung);
        Assert.Equal(2, inhalt.Abgaenge);
        Assert.Equal(1, inhalt.Vorgemerkt);
        // Abgänge tauchen nirgends auf — auch nicht als Text
        Assert.DoesNotContain(inhalt.Eingaenge, e => e.Verwendungszweck.Contains("Gehalt"));
    }

    // --- Von Hand ausgewählte Datei: Vorprüfung, bevor irgendetwas gelesen wird ---

    [Fact]
    public void EchterKontoauszugBestehtDieVorpruefung() =>
        Assert.Null(KontoauszugLeser.DateiFehler(Encoding.Latin1.GetBytes(Kopf + Zeile("24.11.26", "RE/2026/00123", "Müller GmbH", "100,00"))));

    [Fact]
    public void LeereUndZuGrosseDateienWerdenAbgewiesen()
    {
        Assert.Contains("leer", KontoauszugLeser.DateiFehler([]));
        Assert.Contains("größer als 5 MB", KontoauszugLeser.DateiFehler(new byte[KontoauszugLeser.MaxBytes + 1]));
    }

    [Fact]
    public void DerKontoauszugAlsPdfWirdErkannt() =>
        // Naheliegender Fehlgriff: im Online-Banking den PDF-Auszug statt des CSV-Exports geladen
        Assert.Contains("PDF", KontoauszugLeser.DateiFehler(Encoding.ASCII.GetBytes("%PDF-1.7\n%erfunden")));

    [Fact]
    public void BinaerdateienSindKeinKontoauszug()
    {
        // Excel-Mappe (ZIP) — enthält Null-Bytes
        var fehler = KontoauszugLeser.DateiFehler([0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x06, 0x00, 0x08, 0x00]);

        Assert.Contains("keine Textdatei", fehler);
    }

    [Fact]
    public void DieselbeBuchungHatInJederDateiDenselbenFingerabdruck()
    {
        var a = KontoauszugLeser.Lesen(Kopf + Zeile("24.11.26", "RE/2026/00123", "Muster GmbH", "100,00"));
        var b = KontoauszugLeser.Lesen(Kopf + Zeile("23.11.26", "Anderes", "Jemand", "5,00") + Zeile("24.11.26", "RE/2026/00123", "Muster GmbH", "100,00"));

        Assert.Equal(a.Eingaenge[0].Fingerabdruck, b.Eingaenge[1].Fingerabdruck);
        Assert.Equal(64, a.Eingaenge[0].Fingerabdruck.Length);
    }

    [Fact]
    public void ZweiWirklichGleicheBuchungenBleibenZwei()
    {
        var zeile = Zeile("24.11.26", "Abschlag", "Muster GmbH", "100,00");

        var inhalt = KontoauszugLeser.Lesen(Kopf + zeile + zeile);

        Assert.Equal(2, inhalt.Eingaenge.Count);
        Assert.NotEqual(inhalt.Eingaenge[0].Fingerabdruck, inhalt.Eingaenge[1].Fingerabdruck);
    }

    [Fact]
    public void ZeilenumbruchUndAnfuehrungszeichenImFeld()
    {
        var text = Kopf + "\"DE00\";\"24.11.2026\";\"24.11.2026\";\"GUTSCHRIFT\";\"Rechnung \"\"RE/2026/00123\"\"\nvielen Dank\";\"Muster; GmbH\";\"\";\"\";\"12,50\";\"EUR\";\"Umsatz gebucht\"\n";

        var eingang = Assert.Single(KontoauszugLeser.Lesen(text).Eingaenge);

        Assert.Equal("Rechnung \"RE/2026/00123\" vielen Dank", eingang.Verwendungszweck);
        Assert.Equal("Muster; GmbH", eingang.Zahler);
        Assert.Equal(12.50m, eingang.Betrag);
    }

    [Fact]
    public void CsvCamtWirdAnDenUeberschriftenErkannt()
    {
        var text = "\"Auftragskonto\";\"Buchungstag\";\"Valutadatum\";\"Buchungstext\";\"Verwendungszweck\";\"Glaeubiger ID\";\"Mandatsreferenz\";\"Kundenreferenz (End-to-End)\";\"Sammlerreferenz\";\"Lastschrift Ursprungsbetrag\";\"Auslagenersatz Ruecklastschrift\";\"Beguenstigter/Zahlungspflichtiger\";\"Kontonummer/IBAN\";\"BIC (SWIFT-Code)\";\"Betrag\";\"Waehrung\";\"Info\"\n"
                   + "\"DE00\";\"24.11.26\";\"24.11.26\";\"GUTSCHRIFT\";\"RE/2026/00123\";\"\";\"\";\"\";\"\";\"\";\"\";\"Muster GmbH\";\"DE00999\";\"TESTDEFF\";\"77,00\";\"EUR\";\"Umsatz gebucht\"\n";

        var eingang = Assert.Single(KontoauszugLeser.Lesen(text).Eingaenge);

        Assert.Equal("Muster GmbH", eingang.Zahler);
        Assert.Equal(77m, eingang.Betrag);
    }

    [Theory]
    [InlineData(":20:STARTUMS\n:25:12345678/0000000001\n")]
    [InlineData("<?xml version=\"1.0\"?><Document></Document>")]
    [InlineData("Datum;Text\n24.11.2026;irgendwas\n")]
    public void FremdeFormateWerdenAbgelehntStattFalschGelesen(string text)
    {
        var inhalt = KontoauszugLeser.Lesen(text);

        Assert.NotNull(inhalt.Fehler);
        Assert.Empty(inhalt.Eingaenge);
    }

    [Fact]
    public void UmlauteAusLatin1UndUtf8()
    {
        var text = Kopf + Zeile("24.11.26", "Rechnung für Möbel", "Müller & Söhne", "10,00");

        var latin1 = KontoauszugLeser.Lesen(KontoauszugLeser.Text(Encoding.Latin1.GetBytes(text)));
        var utf8 = KontoauszugLeser.Lesen(KontoauszugLeser.Text([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]));

        Assert.Equal("Müller & Söhne", latin1.Eingaenge[0].Zahler);
        Assert.Equal("Müller & Söhne", utf8.Eingaenge[0].Zahler);
        Assert.Equal(latin1.Eingaenge[0].Fingerabdruck, utf8.Eingaenge[0].Fingerabdruck);
    }

    // --- Zuordnen ------------------------------------------------------------------------

    private static OffeneRechnung Rechnung(string nummer, decimal offen, string kunde = "Muster GmbH", string waehrung = "EUR") =>
        new(nummer, kunde, 1, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), offen, offen, waehrung, null);

    private static readonly OffeneRechnung[] Offen =
    [
        Rechnung("RE/2026/00123", 1190.00m),
        Rechnung("RE/2026/0012", 50.00m, "Beispiel AG"),
        Rechnung("RE/2026/00124", 59.50m, "Beispiel AG"),
    ];

    [Theory]
    [InlineData("RE/2026/00123 Kd 4711")]
    [InlineData("Rechnung RE 2026 00123")]            // Bank hat die Schrägstriche durch Leerzeichen ersetzt
    [InlineData("SVWZ+RE/2026/0 0123 DANKE")]         // Umbruch mitten in der Nummer
    [InlineData("re-2026-00123")]
    public void NummerImVerwendungszweckUndBetragExaktIstEindeutig(string zweck)
    {
        var z = ZahlungsZuordnung.Pruefen(zweck, "Muster GmbH", 1190.00m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.Eindeutig, z.Art);
        Assert.Equal("RE/2026/00123", Assert.Single(z.Rechnungen).Nummer);
    }

    // Formen aus dem ersten echten Kontoauszug (MP 27.11.2026) — Nummern, Namen und Beträge erfunden
    [Theory]
    [InlineData("SVWZ+RE/2026/00123 1190,00")]                                        // Betrag gleich dahinter
    [InlineData("SVWZ+RNR RE/2026/00123 1190,00 0,00")]
    [InlineData("EREF+3010164SVWZ+Nr. RE/2026/00123/4.11.2026/Skonto 0,000/")]        // Datum gleich dahinter
    [InlineData("SVWZ+0001007556RE/2026/001239.11.2026")]                             // vorn und hinten angeklebt
    [InlineData("SVWZ+7738 /RE.RE/2026/00123")]
    [InlineData("EREF+4682746246-0000006SVWZ+Kd 80737 / Bel RE2026/00123")]           // ohne Schrägstrich
    [InlineData("EREF+2611261119-0000002SVWZ+KD 6667 RNR RE/2026/00123 Datum 25. 11.2026 Betrag 1190,00")]
    public void WasKundenUndBankenUmDieNummerHerumSchreiben(string zweck)
    {
        var z = ZahlungsZuordnung.Pruefen(zweck, "Muster GmbH", 1190.00m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.Eindeutig, z.Art);
        Assert.Equal("RE/2026/00123", Assert.Single(z.Rechnungen).Nummer);
    }

    [Theory]
    [InlineData("SVWZ+2026/00123")]
    [InlineData("Rechnung 2026-00123 vielen Dank")]
    [InlineData("Kd 4711 2026/00123")]
    public void JahrUndNummerOhneReReichen(string zweck)
    {
        var z = ZahlungsZuordnung.Pruefen(zweck, "Muster GmbH", 1190.00m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.Eindeutig, z.Art);
        Assert.Equal("RE/2026/00123", Assert.Single(z.Rechnungen).Nummer);
        // Im Grund steht, dass der Vorsatz fehlte — wer nachsieht, soll es wissen
        Assert.Contains("ohne den Vorsatz", z.Grund);
        Assert.Equal(ZahlungsZuordnung.NummernFund.OhneVorsatz, ZahlungsZuordnung.Fund(zweck, "RE/2026/00123"));
    }

    [Theory]
    [InlineData("Zahlung vom 25.11.2026 00123,00")]      // Datum, dann Betrag — keine Rechnung 2026/00123
    [InlineData("Auftrag 4712026/00123")]                // längere fremde Nummer
    [InlineData("Jahresbeitrag 2026 00123 Stück")]       // nur ein Leerzeichen zwischen Jahr und Zahl
    [InlineData("Rechnung 00123")]                       // die laufende Nummer allein ist zu wenig
    public void OhneReWirdNichtAllesZurRechnungsnummer(string zweck) =>
        Assert.Equal(ZahlungsZuordnung.NummernFund.Keiner, ZahlungsZuordnung.Fund(zweck, "RE/2026/00123"));

    [Fact]
    public void DieVolleNummerSchlaegtDieOhneVorsatz()
    {
        // Zwei Belegkreise mit derselben Jahresnummer: Genannt ist eindeutig der mit „RE“
        OffeneRechnung[] offen = [Rechnung("RE/2026/00123", 100m), Rechnung("XY/2026/00123", 100m, "Beispiel AG")];

        var z = ZahlungsZuordnung.Pruefen("SVWZ+RE/2026/00123", "Muster GmbH", 100m, "EUR", offen);

        Assert.Equal(ZuordnungsArt.Eindeutig, z.Art);
        Assert.Equal("RE/2026/00123", Assert.Single(z.Rechnungen).Nummer);
        // Ohne „RE“ bleibt offen, welche gemeint ist — das entscheidet ein Mensch
        Assert.Equal(ZuordnungsArt.Mehrere, ZahlungsZuordnung.Pruefen("SVWZ+2026/00123", null, 100m, "EUR", offen).Art);
    }

    [Fact]
    public void AuchMitAngeklebtemBetragWirdNurBeiExaktemBetragGebucht()
    {
        var z = ZahlungsZuordnung.Pruefen("SVWZ+RE/2026/00123 1166,20", "Muster GmbH", 1166.20m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.BetragWeichtAb, z.Art);
    }

    // --- Rechnung in Odoo schon bezahlt (von Hand gebucht, bevor der Kontoauszug kam) ---

    private static readonly BezahlteRechnung Bezahlt = new(77, "RE/2026/00200", "Muster GmbH", 1, 160.83m, "EUR", null);
    private static readonly DateOnly Buchungstag = new(2026, 11, 27);

    [Fact]
    public void BezahlteRechnungWirdAmVerwendungszweckErkannt()
    {
        BezahlteRechnung[] bezahlte = [Bezahlt, new(78, "RE/2026/00201", "Beispiel AG", 2, 50m, "EUR", null)];

        Assert.Equal("RE/2026/00200", Assert.Single(ZahlungsZuordnung.BezahlteGenannt("SVWZ+KD 6667 RNR RE/2026/00200 Betrag 160,83", bezahlte)).Nummer);
        Assert.Equal("RE/2026/00200", Assert.Single(ZahlungsZuordnung.BezahlteGenannt("SVWZ+2026/00200", bezahlte)).Nummer);
        Assert.Empty(ZahlungsZuordnung.BezahlteGenannt("Vielen Dank", bezahlte));
        Assert.Equal(2, ZahlungsZuordnung.BezahlteGenannt("RE/2026/00200 und RE/2026/00201", bezahlte).Count);
    }

    [Theory]
    [InlineData(0)]      // am selben Tag gebucht
    [InlineData(-2)]     // Wertstellung zwei Tage vor dem Buchungstag
    [InlineData(30)]     // von Hand erst Wochen später gebucht
    public void DieZahlungInOdooIstDieserEingang(int tageVersatz)
    {
        var e = ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "EUR", Bezahlt, [new(160.83m, Buchungstag.AddDays(tageVersatz))], 0);

        Assert.True(e.Erledigt);
        Assert.Contains("In Odoo schon bezahlt", e.Grund);
        Assert.Contains("nichts gebucht", e.Grund);
    }

    [Theory]
    [InlineData(-3)]     // in Odoo schon vor dem Eingang bezahlt: Das war eine frühere Zahlung
    [InlineData(-40)]
    [InlineData(31)]
    public void EineZahlungAnEinemAnderenTagIstNichtDieserEingang(int tageVersatz)
    {
        // Der Fall, der nicht untergehen darf: Rechnung im Oktober bezahlt, im November noch einmal überwiesen
        var e = ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "EUR", Bezahlt, [new(160.83m, Buchungstag.AddDays(tageVersatz))], 0);

        Assert.False(e.Erledigt);
        Assert.Contains("Doppelt bezahlt?", e.Grund);
    }

    [Fact]
    public void JedeZahlungInOdooDecktNurEinenEingang()
    {
        OdooZahlung[] eine = [new(160.83m, Buchungstag)];

        // Zwei gleiche Eingänge in derselben Woche, in Odoo steht eine Zahlung: der zweite ist die doppelte
        Assert.True(ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "EUR", Bezahlt, eine, 0).Erledigt);
        var zweiter = ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag.AddDays(1), "EUR", Bezahlt, eine, 1);
        Assert.False(zweiter.Erledigt);
        Assert.Contains("anderen Eingang", zweiter.Grund);
        // Stehen in Odoo zwei Zahlungen (zwei Raten gleicher Höhe), sind es zwei Eingänge
        Assert.True(ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag.AddDays(1), "EUR", Bezahlt,
            [new(160.83m, Buchungstag), new(160.83m, Buchungstag.AddDays(1))], 1).Erledigt);
    }

    [Fact]
    public void AndererBetragOderUnlesbareZahlungBleibtInDerKlaerung()
    {
        var andererBetrag = ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "EUR", Bezahlt, [new(157.61m, Buchungstag)], 0);
        Assert.False(andererBetrag.Erledigt);
        Assert.Contains("157,61 €", andererBetrag.Grund);

        var unlesbar = ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "EUR", Bezahlt, [], 0);
        Assert.False(unlesbar.Erledigt);
        Assert.Contains("ließ sich nicht lesen", unlesbar.Grund);

        Assert.False(ZahlungsZuordnung.BezahltPruefen(160.83m, Buchungstag, "USD", Bezahlt, [new(160.83m, Buchungstag)], 0).Erledigt);
    }

    // --- Suche in den offenen Rechnungen beim Zuordnen von Hand ---

    [Theory]
    [InlineData("")]                      // leer zeigt alles
    [InlineData("898")]                   // ein Stück der Nummer
    [InlineData("re 2026 00898")]         // Trennzeichen sind egal
    [InlineData("RE2026/00898")]
    [InlineData("muster")]                // Name, Groß-/Kleinschreibung egal
    [InlineData("Muster 898")]            // mehrere Worte: alle müssen passen
    [InlineData("1136,45")]               // Betrag ohne Tausenderpunkt
    [InlineData("1.136")]
    public void SucheFindetNummerNameUndBetrag(string suche) =>
        Assert.True(Rausoft.Erp.Dtos.ZahlungsSuche.Passt(suche, "RE/2026/00898", "Muster Vertriebs GmbH", "1.136,45 €"));

    [Theory]
    [InlineData("899")]
    [InlineData("Beispiel")]
    [InlineData("Muster 899")]            // ein Wort passt, das andere nicht
    [InlineData("77,10")]
    public void SucheZeigtNurWasPasst(string suche) =>
        Assert.False(Rausoft.Erp.Dtos.ZahlungsSuche.Passt(suche, "RE/2026/00898", "Muster Vertriebs GmbH", "1.136,45 €"));

    [Fact]
    public void KuerzereNummerTrifftNichtDieLaengere()
    {
        // „RE/2026/0012" steckt als Anfang in „RE/2026/00123" — gemeint ist nur die lange
        var z = ZahlungsZuordnung.Pruefen("RE/2026/00123", null, 50.00m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.BetragWeichtAb, z.Art);
        Assert.Equal("RE/2026/00123", Assert.Single(z.Rechnungen).Nummer);
    }

    [Fact]
    public void AbweichenderBetragWirdNieAutomatischGebucht()
    {
        var z = ZahlungsZuordnung.Pruefen("RE/2026/00123 abzgl. 2% Skonto", "Muster GmbH", 1166.20m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.BetragWeichtAb, z.Art);
        Assert.Contains("Skonto", z.Grund);
    }

    [Fact]
    public void SammelueberweisungGehtInDieKlaerung()
    {
        var z = ZahlungsZuordnung.Pruefen("RE/2026/00123 und RE/2026/00124", "Muster GmbH", 1249.50m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.Mehrere, z.Art);
        Assert.Equal(2, z.Rechnungen.Count);
    }

    [Fact]
    public void OhneNummerIstEinPassenderBetragNurEinVorschlag()
    {
        var z = ZahlungsZuordnung.Pruefen("Vielen Dank fuer die gute Zusammenarbeit", "BEISPIEL AG", 59.50m, "EUR", Offen);

        Assert.Equal(ZuordnungsArt.NurBetrag, z.Art);
        Assert.Contains("Zahler passen", z.Grund);
    }

    [Fact]
    public void NichtsPasstOderFremdwaehrung()
    {
        Assert.Equal(ZuordnungsArt.Keine, ZahlungsZuordnung.Pruefen("Erstattung", "Finanzamt", 12.34m, "EUR", Offen).Art);
        Assert.Equal(ZuordnungsArt.Keine, ZahlungsZuordnung.Pruefen("RE/2026/00123", "Muster GmbH", 1190.00m, "USD", Offen).Art);
    }

    [Theory]
    [InlineData("12", false)]          // zu kurz — stünde zufällig in jedem Verwendungszweck
    [InlineData("ABCDEF", false)]      // ohne Ziffer keine Rechnungsnummer
    [InlineData("2026-0012", true)]
    public void NurBelastbareNummernWerdenGesucht(string nummer, bool erwartet) =>
        Assert.Equal(erwartet, ZahlungsZuordnung.Enthaelt(ZahlungsZuordnung.Kern("Zahlung 2026-0012 und 12 ABCDEF"), nummer));

    [Fact]
    public void ZiffernDavorOderDahinterGehoerenZuEinerAnderenNummer()
    {
        Assert.False(ZahlungsZuordnung.Enthaelt(ZahlungsZuordnung.Kern("Kd 9202600125"), "2026/0012"));
        Assert.False(ZahlungsZuordnung.Enthaelt(ZahlungsZuordnung.Kern("12026/0012"), "2026/0012"));
        Assert.True(ZahlungsZuordnung.Enthaelt(ZahlungsZuordnung.Kern("Nr. 2026/0012, danke"), "2026/0012"));
    }
}
