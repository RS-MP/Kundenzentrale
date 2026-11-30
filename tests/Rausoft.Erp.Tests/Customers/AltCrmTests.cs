using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// „Das alte CRM bleibt der Zähler“: Suchname, Anmeldename, Angaben für die Anlage und die
/// Prüfung der Verbindungsangabe. Alle Firmen, Personen und Nummern sind erfunden.
/// </summary>
public class AltCrmTests
{
    [Theory]
    [InlineData("Muster GmbH", "Muster")]
    [InlineData("Müller & Söhne GmbH & Co. KG", "Müller & Söhne")]
    [InlineData("Meier AG & Co. KG", "Meier")]
    [InlineData("Beispielbank eG", "Beispielbank")]
    [InlineData("Sportfreunde Beispielstadt e. V.", "Sportfreunde Beispielstadt")]
    [InlineData("Sportfreunde Beispielstadt e.V.", "Sportfreunde Beispielstadt")]
    [InlineData("Gesellschaft für Beispiele mbH", "Gesellschaft für Beispiele")]
    [InlineData("Muster GmbH Niederlassung Süd", "Muster")]
    [InlineData("  Testfirma   Muster  Holding AG ", "Testfirma Muster Holding")]
    [InlineData("Muster UG (haftungsbeschränkt)", "Muster")]
    [InlineData("Stadtwerke Beispielstadt", "Stadtwerke Beispielstadt")]   // ohne Rechtsform bleibt der Name
    [InlineData("AG Beispielstadt", "AG Beispielstadt")]                   // Rechtsform vorn ist Teil des Namens
    [InlineData("AB GmbH", "AB GmbH")]                                     // zu kurzer Kern: ganzer Name
    public void SuchnameEndetVorDerRechtsform(string firmenname, string erwartet) =>
        Assert.Equal(erwartet, AltCrm.Suchname(firmenname));

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void OhneFirmennameKeinSuchname(string? firmenname) => Assert.Null(AltCrm.Suchname(firmenname));

    [Theory]
    [InlineData(@"RS\mm", "mm")]
    [InlineData(@"rs.local\Max.Muster", "Max.Muster")]
    [InlineData("mm@rs.local", "mm")]
    [InlineData("mm", "mm")]
    [InlineData(@"RS\", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void LoginIstDasWindowsKontoOhneDomaene(string? konto, string? erwartet) =>
        Assert.Equal(erwartet, AltCrm.Login(konto));

    [Fact]
    public void AnlageNimmtHauptsitzUndGekennzeichnetenHauptansprechpartner()
    {
        var kunde = Kunde("Muster GmbH", ust: " DE123456789 ");
        kunde.Adressen.Add(new Adresse { Id = 1, Typ = AdressTyp.Rechnung, Strasse = "Postfach 1", Plz = "70001", Ort = "Stuttgart" });
        kunde.Adressen.Add(new Adresse { Id = 2, Typ = AdressTyp.Hauptsitz, Strasse = " Hauptstr. 5 ", Plz = "70173", Ort = "Stuttgart", Land = "de" });
        kunde.Adressen.Add(new Adresse { Id = 3, Typ = AdressTyp.Hauptsitz, Strasse = "Alt 1", Plz = "1", Ort = "Alt", Aktiv = false });
        kunde.Ansprechpartner.Add(new Ansprechpartner { Id = 1, Nachname = "Technik", Rollen = AnsprechpartnerRolle.Technik });
        kunde.Ansprechpartner.Add(new Ansprechpartner
        {
            Id = 2, Anrede = Anrede.Frau, Titel = "Dr.", Vorname = "Erika", Nachname = "Muster", Position = "GF",
            Email = "erika@example.org", TelefonMobil = "0170 0000000",
            Rollen = AnsprechpartnerRolle.Hauptansprechpartner | AnsprechpartnerRolle.Vertrag,
        });

        var anlage = AltCrm.Anlage(kunde, out var sperre);

        Assert.Null(sperre);
        Assert.NotNull(anlage);
        Assert.Equal(("Muster GmbH", "Hauptstr. 5", "70173", "Stuttgart", "DE"), (anlage.Firma, anlage.Strasse, anlage.Plz, anlage.Ort, anlage.LandAlpha2));
        Assert.Equal("DE123456789", anlage.UStIdNr);
        Assert.Equal(("Frau", "Dr.", "Erika", "Muster", "GF"), (anlage.ApAnrede, anlage.ApTitel, anlage.ApVorname, anlage.ApName, anlage.ApAbteilung));
        Assert.Equal("0170 0000000", anlage.ApTelefon);   // ohne Festnetz die Mobilnummer
        Assert.Equal("erika@example.org", anlage.ApEmail);
    }

    [Fact]
    public void OhneKennzeichenGiltNurDerEinzigeAktiveAnsprechpartner()
    {
        var einer = Kunde("Muster GmbH");
        einer.Ansprechpartner.Add(new Ansprechpartner { Id = 1, Nachname = "Allein", Anrede = Anrede.Herr });
        einer.Ansprechpartner.Add(new Ansprechpartner { Id = 2, Nachname = "Ehemalig", Aktiv = false });
        Assert.Equal("Allein", AltCrm.Hauptansprechpartner(einer.Ansprechpartner)?.Nachname);

        // Mehrere ohne Kennzeichen: lieber keiner als der falsche — das alte CRM führt dann „Zentrale“
        einer.Ansprechpartner.Add(new Ansprechpartner { Id = 3, Nachname = "Zweiter" });
        Assert.Null(AltCrm.Hauptansprechpartner(einer.Ansprechpartner));

        einer.Adressen.Add(new Adresse { Strasse = "Weg 1", Plz = "70173", Ort = "Stuttgart" });
        var anlage = AltCrm.Anlage(einer, out _);
        Assert.NotNull(anlage);
        Assert.Null(anlage.ApName);
        Assert.Equal(AltCrm.AnredeOhne, anlage.ApAnrede);
    }

    [Fact]
    public void OhneAnschriftGibtEsKeineAnlage()
    {
        var kunde = Kunde("Muster GmbH");
        kunde.Adressen.Add(new Adresse { Strasse = " ", Plz = "70173", Ort = "" });

        var anlage = AltCrm.Anlage(kunde, out var sperre);

        Assert.Null(anlage);
        Assert.Contains("Straße, Ort", sperre);
        Assert.DoesNotContain("PLZ", sperre!.Split(':')[1].Split('.')[0]);
    }

    [Fact]
    public void BemerkungNenntHerkunftAnlegerUndOdooKontakt()
    {
        Assert.Equal("Aus der Kundenzentrale angelegt am 30.11.2026 von Max Muster. Odoo-Kontakt 61917.",
            AltCrm.Bemerkung(new DateTime(2026, 11, 30, 9, 0, 0), " Max Muster ", 61917));
        Assert.Equal("Aus der Kundenzentrale angelegt am 01.02.2027.", AltCrm.Bemerkung(new DateTime(2027, 2, 1), null, null));
    }

    [Fact]
    public void KuerzungenNennenNurWasNichtPasst()
    {
        var anlage = new AltCrmAnlage(new string('F', 60), "Kurze Str. 1", "70173", "Stuttgart", "DE", null,
            AltCrm.AnredeOhne, null, null, null, null, null, null);

        var hinweise = AltCrm.Kuerzungen(anlage, firmaZeichen: 50, strasseZeichen: 50, ortZeichen: 50);

        Assert.Single(hinweise);
        Assert.Contains("50 Zeichen", hinweise[0]);
        Assert.Empty(AltCrm.Kuerzungen(anlage, 4000, 4000, 4000));
    }

    [Theory]
    // In Ordnung
    [InlineData("Server=RS-X;Database=CRM;Trusted_Connection=True;Encrypt=True", false, false, true)]
    [InlineData("Data Source=RS-X;Initial Catalog=CRM;Integrated Security=SSPI", false, false, true)]
    [InlineData("Server=RS-X;Database=CRM_Test;Trusted_Connection=True", true, false, true)]
    [InlineData(@"Server=(localdb)\MSSQLLocalDB;Database=CRM_Nachbau;Trusted_Connection=True", false, true, true)]
    // Kennwort oder Benutzername in der Konfiguration: nie
    [InlineData("Server=RS-X;Database=CRM;User ID=irgendwer;Password=geheim", false, false, false)]
    [InlineData("Server=RS-X;Database=CRM;Trusted_Connection=True;Pwd=geheim", false, false, false)]
    [InlineData("Server=RS-X;Database=CRM;uid=irgendwer", false, false, false)]
    // Ohne Windows-Anmeldung oder ohne Datenbank
    [InlineData("Server=RS-X;Database=CRM", false, false, false)]
    [InlineData("Server=RS-X;Database=CRM;Trusted_Connection=False", false, false, false)]
    [InlineData("Server=RS-X;Trusted_Connection=True", false, false, false)]
    // Testsystem nie auf die echte Datenbank, Produktivsystem nie auf eine Kopie
    [InlineData("Server=RS-X;Database=CRM;Trusted_Connection=True", true, false, false)]
    [InlineData("Server=RS-X;Database=CRM_Test;Trusted_Connection=True", false, false, false)]
    [InlineData("das ist keine Verbindung", false, false, false)]
    [InlineData("", false, false, false)]
    public void VerbindungNurMitWindowsAnmeldungUndPassenderDatenbank(string verbindung, bool testsystem, bool entwicklung, bool inOrdnung)
    {
        var sperre = AltCrm.VerbindungsSperre(verbindung, testsystem, entwicklung);

        Assert.Equal(inOrdnung, sperre is null);
        // Die Meldung nennt nie den Inhalt der Verbindungsangabe (dort könnte ein Kennwort stehen)
        if (sperre is not null)
            Assert.DoesNotContain("geheim", sperre);
    }

    [Fact]
    public void VergebeneNummerIstNieVorlaeufigAuchWennSieDerOdooIdGleicht()
    {
        // Das alte CRM zählt selbst — seine nächste Nummer kann zufällig die Odoo-ID des Kunden sein
        Assert.True(Kundennummern.IstVorlaeufig("25800", 25800, vergebenAm: null));
        Assert.False(Kundennummern.IstVorlaeufig("25800", 25800, vergebenAm: new DateTime(2026, 11, 30)));
        Assert.False(Kundennummern.IstVorlaeufig("25771", 61917, vergebenAm: null));
    }

    [Fact]
    public void AusweichnummerBleibtAlsVorlaeufigErkennbar()
    {
        var ausweich = Kundennummern.Ausweichnummer(25800);

        Assert.Equal("O25800", ausweich);
        Assert.True(Kundennummern.IstVorlaeufig(ausweich, 25800));
    }

    private static Kunde Kunde(string firmenname, string? ust = null) =>
        new() { Kundennummer = "61917", Firmenname = firmenname, OdooId = 61917, UStIdNr = ust };
}
