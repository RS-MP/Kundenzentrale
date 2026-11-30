using System.Text;
using Rausoft.Erp.Domain.Contracts;

namespace Rausoft.Erp.Tests.Contracts;

/// <summary>
/// Unterschriebenen Vertrag aus dem Mail-Anhang ablegen: Was die Kundenzentrale zurückweist,
/// bevor eine Datei als „unterschrieben“ gilt — daran hängt die Freigabe wartender Schritte
/// (z. B. World-Check-Daten). Erfundene Daten.
/// </summary>
public class UnterschriebeneFassungTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n%erfunden");
    private static readonly DateOnly Heute = new(2026, 11, 27);

    private static Vertragsdokument Datei(int version, string sha, bool ausVorlage) => new()
    {
        Version = version, Dateipfad = @"X:\ablage\4711.pdf", DateinameOriginal = "4711.pdf", Sha256 = sha,
        VorlagenVersionId = ausVorlage ? 7 : null,
    };

    [Fact]
    public void PdfMitPdfInhaltWirdAngenommen() =>
        Assert.Null(UnterschriebeneFassung.DateiFehler("Vertrag unterschrieben.PDF", Pdf));

    [Theory]
    [InlineData("vertrag.docx")]
    [InlineData("scan.jpg")]
    [InlineData("vertrag.pdf.exe")]
    [InlineData(null)]
    public void AndereDateiartenWerdenAbgewiesen(string? name) =>
        Assert.Contains("nur ein PDF", UnterschriebeneFassung.DateiFehler(name, Pdf));

    [Fact]
    public void DerNameAlleinReichtNicht()
    {
        // Heißt .pdf, ist aber keins — z. B. eine umbenannte HTML-Datei
        var fehler = UnterschriebeneFassung.DateiFehler("vertrag.pdf", Encoding.ASCII.GetBytes("<html><script>"));

        Assert.Contains("nur ein PDF", fehler);
    }

    [Fact]
    public void LeerUndZuGrossWerdenAbgewiesen()
    {
        Assert.Contains("leer", UnterschriebeneFassung.DateiFehler("v.pdf", []));
        var gross = new byte[UnterschriebeneFassung.MaxBytes + 1];
        Pdf.CopyTo(gross, 0);
        Assert.Contains("größer als 15 MB", UnterschriebeneFassung.DateiFehler("v.pdf", gross));
    }

    [Fact]
    public void DieUnveraenderteVerschickteFassungIstNichtDieUnterschriebene()
    {
        var fehler = UnterschriebeneFassung.DoppeltFehler("ABC", [Datei(1, "abc", ausVorlage: true)]);

        Assert.Contains("nicht die unterschriebene", fehler);
    }

    [Fact]
    public void SchonAbgelegteDateiWirdNichtDoppeltRegistriert()
    {
        var fehler = UnterschriebeneFassung.DoppeltFehler("abc", [Datei(1, "000", ausVorlage: true), Datei(2, "abc", ausVorlage: false)]);

        Assert.Contains("schon als Version 2", fehler);
        Assert.Null(UnterschriebeneFassung.DoppeltFehler("neu", [Datei(1, "000", ausVorlage: true)]));
    }

    [Fact]
    public void TagDerUnterschriftMussPlausibelSein()
    {
        Assert.Null(UnterschriebeneFassung.DatumFehler(Heute, Heute, Heute.AddDays(-3)));
        Assert.Null(UnterschriebeneFassung.DatumFehler(Heute.AddDays(-3), Heute, Heute.AddDays(-3)));
        Assert.Null(UnterschriebeneFassung.DatumFehler(Heute.AddYears(-2), Heute, null));
        Assert.Contains("Zukunft", UnterschriebeneFassung.DatumFehler(Heute.AddDays(1), Heute, null));
        Assert.Contains("erst am 24.11.2026 erzeugt", UnterschriebeneFassung.DatumFehler(Heute.AddDays(-4), Heute, Heute.AddDays(-3)));
    }

    [Theory]
    [InlineData(BestandteilTyp.Bestellung)]
    [InlineData(BestandteilTyp.Installationsprotokoll)]
    [InlineData(BestandteilTyp.Kuendigung)]
    public void NurAmVertragstextLaesstSichAblegen(BestandteilTyp typ)
    {
        Assert.NotNull(UnterschriebeneFassung.BestandteilFehler(new Vertragsbestandteil { Typ = typ, Titel = "x" }));
        Assert.Null(UnterschriebeneFassung.BestandteilFehler(new Vertragsbestandteil { Typ = BestandteilTyp.Lizenzvertrag, Titel = "x" }));
    }

    [Fact]
    public void VertraulicheBestandteileBleibenInDerVertragsakte()
    {
        var fehler = UnterschriebeneFassung.BestandteilFehler(
            new Vertragsbestandteil { Typ = BestandteilTyp.Lizenzvertrag, Titel = "x", Vertraulich = true });

        Assert.Contains("vertraulichen Ablage", fehler);
    }

    [Fact]
    public void DateinameFolgtDemEntwurf()
    {
        Assert.Equal("4711-1-unterschrieben.pdf", UnterschriebeneFassung.Dateiname("4711-1.pdf", "4711"));
        Assert.Equal("4711-1-unterschrieben-2.pdf", UnterschriebeneFassung.Dateiname("4711-1.pdf", "4711", 2));
        // Ohne Entwurf: Kundennummer; nie ein Pfad aus fremder Eingabe
        Assert.Equal("4711-unterschrieben.pdf", UnterschriebeneFassung.Dateiname(null, "4711"));
        Assert.DoesNotContain("..", UnterschriebeneFassung.Dateiname(@"..\..\boese.pdf", "4711").Replace("-unterschrieben.pdf", ""));
    }

    // --- Verträge von vor der Kundenzentrale: neues Dokument statt neuer Version ---

    [Fact]
    public void GenauEinZielMussGewaehltSein()
    {
        Assert.Equal(UnterschriebeneFassung.Ziel.Bestandteil, UnterschriebeneFassung.ZielAus(5, null, false).Ziel);
        Assert.Equal(UnterschriebeneFassung.Ziel.NeuesDokument, UnterschriebeneFassung.ZielAus(null, 9, false).Ziel);
        Assert.Equal(UnterschriebeneFassung.Ziel.NeueAkte, UnterschriebeneFassung.ZielAus(null, null, true).Ziel);
        // Nichts oder mehreres zugleich: kein Raten, wohin die Datei soll
        Assert.Contains("genau einen Vertrag", UnterschriebeneFassung.ZielAus(null, null, false).Fehler);
        Assert.Null(UnterschriebeneFassung.ZielAus(5, 9, false).Ziel);
        Assert.Null(UnterschriebeneFassung.ZielAus(null, 9, true).Ziel);
        Assert.Null(UnterschriebeneFassung.ZielAus(5, null, true).Ziel);
    }

    [Fact]
    public void NeuesDokumentBrauchtArtUndTitel()
    {
        Assert.Null(UnterschriebeneFassung.NeuesDokumentFehler(BestandteilTyp.Lizenzvertrag, "Software-Mietvertrag"));
        Assert.Contains("Dokumentart", UnterschriebeneFassung.NeuesDokumentFehler(null, "Software-Mietvertrag"));
        Assert.Contains("Titel", UnterschriebeneFassung.NeuesDokumentFehler(BestandteilTyp.Lizenzvertrag, " \t\n "));
        Assert.Contains("länger als 200", UnterschriebeneFassung.NeuesDokumentFehler(BestandteilTyp.Lizenzvertrag, new string('x', 201)));
        Assert.Null(UnterschriebeneFassung.NeuesDokumentFehler(BestandteilTyp.Lizenzvertrag, new string('x', 200)));
    }

    [Theory]
    [InlineData(BestandteilTyp.Bestellung)]
    [InlineData(BestandteilTyp.Installationsprotokoll)]
    [InlineData(BestandteilTyp.Kuendigung)]
    public void NeuesDokumentIstImmerEinVertragstext(BestandteilTyp typ) =>
        // Sonst gälte ein Vertrag über eine Bestellung als unterschrieben
        Assert.Contains("kein unterschriebener Vertrag", UnterschriebeneFassung.NeuesDokumentFehler(typ, "Bestellung 4711"));

    [Fact]
    public void TitelWirdEinzeilig() =>
        Assert.Equal("Software-Mietvertrag ID.prove", UnterschriebeneFassung.TitelSauber("  Software-Mietvertrag\r\n\tID.prove  "));

    [Fact]
    public void DieselbeDateiBeimKundenWirdNichtDoppeltAbgelegt()
    {
        Assert.Null(UnterschriebeneFassung.BeimKundenBekanntFehler([]));
        Assert.Contains("schon abgelegt (Vertrag V-2026-0007)",
            UnterschriebeneFassung.BeimKundenBekanntFehler([("V-2026-0007", false)]));
    }

    [Fact]
    public void UnsereEigeneFassungGiltAuchAlsNeuesDokumentNichtAlsUnterschrieben()
    {
        // Der Umweg „neues Dokument“ darf die Prüfung am Entwurf nicht aushebeln
        var fehler = UnterschriebeneFassung.BeimKundenBekanntFehler([("V-2026-0007", false), ("V-2026-0009", true)]);

        Assert.Contains("nicht die unterschriebene", fehler);
        Assert.Contains("V-2026-0009", fehler);
    }

    [Fact]
    public void DateinameEinesNeuenDokumentsBeginntMitDerKundennummer()
    {
        Assert.Equal("4711-Software-Mietvertrag-unterschrieben.pdf", UnterschriebeneFassung.DateinameNeu("4711", "Software-Mietvertrag"));
        Assert.Equal("4711-Software-Mietvertrag-unterschrieben-2.pdf", UnterschriebeneFassung.DateinameNeu("4711", "Software-Mietvertrag", 2));
        // Ein Punkt im Titel schneidet nichts ab, und aus dem Titel wird nie ein Pfad
        Assert.Equal("4711-Vertrag v1.2-unterschrieben.pdf", UnterschriebeneFassung.DateinameNeu("4711", "Vertrag v1.2"));
        var boese = UnterschriebeneFassung.DateinameNeu("4711", @"..\..\Windows\x");
        Assert.DoesNotContain(@"\", boese);
        Assert.DoesNotContain("/", UnterschriebeneFassung.DateinameNeu("4711", "a/b"));
    }

    [Fact]
    public void AngabenAusDerMailWerdenEinzeiligUndBegrenzt()
    {
        Assert.Equal("Betreff mit Umbruch", UnterschriebeneFassung.Kurz("Betreff\nmit\tUmbruch".Replace("\n", " ").Replace("\t", " "), 50));
        Assert.Equal("a b", UnterschriebeneFassung.Kurz("a\nb", 50));
        Assert.Equal("12345…", UnterschriebeneFassung.Kurz("1234567890", 5));
        Assert.Equal("", UnterschriebeneFassung.Kurz(null, 5));
    }
}
