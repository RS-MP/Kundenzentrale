using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// Ansprechpartner anlegen und ändern: Prüfung der Eingabe, was sich ändert, was davon Odoo
/// betrifft — und die Regel für den Odoo-Import (hier Geändertes bleibt, bis Odoo es führt).
/// Alle Namen und Adressen sind erfunden.
/// </summary>
public class AnsprechpartnerRegelnTests
{
    private static AnsprechpartnerDaten Daten(
        Anrede anrede = Anrede.Frau, string? titel = null, string? vorname = "Erika", string? nachname = "Muster",
        string? position = "Einkauf", string? email = "erika.muster@beispiel.example", string? telefon = "+49 30 1234-50",
        string? mobil = null, string? notiz = null, bool vertrag = false, bool aktiv = true) =>
        new(anrede, titel, vorname, nachname, position, email, telefon, mobil, notiz, vertrag, aktiv);

    private static Ansprechpartner Person(int? odooId = 7001) => new()
    {
        Id = 1, KundeId = 10, OdooId = odooId, Anrede = Anrede.Frau, Vorname = "Erika", Nachname = "Muster",
        Position = "Einkauf", Email = "erika.muster@beispiel.example", TelefonFestnetz = "+49 30 1234-50",
        Rollen = AnsprechpartnerRolle.Hauptansprechpartner,
    };

    private static AnsprechpartnerOdooWerte Odoo(
        string? vorname = "Erika", string nachname = "Muster", Anrede anrede = Anrede.Frau, string? position = "Einkauf",
        string? email = "erika.muster@beispiel.example", string? telefon = "+49 30 1234-50", bool aktiv = true) =>
        new(vorname, nachname, anrede, position, email, telefon, aktiv);

    // ---------- Prüfung ----------

    [Fact]
    public void Bereinigen_SchneidetRaenderAbUndMachtLeeresZuNichts()
    {
        var d = AnsprechpartnerRegeln.Bereinigen(Daten(titel: "  ", vorname: " Erika ", nachname: " Muster ", mobil: "", notiz: " \n "));

        Assert.Null(d.Titel);
        Assert.Equal("Erika", d.Vorname);
        Assert.Equal("Muster", d.Nachname);
        Assert.Null(d.TelefonMobil);
        Assert.Null(d.Notiz);
    }

    [Fact]
    public void GueltigeEingabeHatKeinenFehler()
    {
        Assert.Null(AnsprechpartnerRegeln.Fehler(Daten(titel: "Dr.", mobil: "0170 1234567", notiz: "nur vormittags")));
        // Sammelpostfach: ohne Anrede, Vorname, Telefon
        Assert.Null(AnsprechpartnerRegeln.Fehler(Daten(Anrede.Keine, vorname: null, nachname: "Einkauf", position: null,
            email: "einkauf@beispiel.example", telefon: null)));
    }

    [Fact]
    public void NachnameIstPflicht()
    {
        var fehler = AnsprechpartnerRegeln.Fehler(AnsprechpartnerRegeln.Bereinigen(Daten(nachname: "  ")));

        Assert.Contains("Nachnamen", fehler);
    }

    [Theory]
    [InlineData("erika.muster")]
    [InlineData("erika@beispiel")]
    [InlineData("Erika Muster <erika@beispiel.example>")]
    [InlineData("a@beispiel.example; b@beispiel.example")]
    [InlineData("erika @beispiel.example")]
    public void UngueltigeEmailWirdAbgelehnt(string email)
    {
        Assert.Contains("keine gültige E-Mail-Adresse", AnsprechpartnerRegeln.Fehler(Daten(email: email)));
    }

    [Fact]
    public void LaengenWieImImport()
    {
        Assert.Contains("Nachname", AnsprechpartnerRegeln.Fehler(Daten(nachname: new string('x', 101))));
        Assert.Contains("Vorname", AnsprechpartnerRegeln.Fehler(Daten(vorname: new string('x', 101))));
        Assert.Contains("Position", AnsprechpartnerRegeln.Fehler(Daten(position: new string('x', 201))));
        Assert.Contains("E-Mail", AnsprechpartnerRegeln.Fehler(Daten(email: new string('x', 190) + "@beispiel.example")));
        Assert.Contains("Telefonnummer", AnsprechpartnerRegeln.Fehler(Daten(telefon: new string('1', 51))));
        Assert.Contains("Mobilnummer", AnsprechpartnerRegeln.Fehler(Daten(mobil: new string('1', 51))));
        Assert.Contains("Titel", AnsprechpartnerRegeln.Fehler(Daten(titel: new string('x', 51))));
        Assert.Null(AnsprechpartnerRegeln.Fehler(Daten(nachname: new string('x', 100), position: new string('x', 200))));
    }

    [Fact]
    public void TelefonBrauchtZiffern()
    {
        Assert.Contains("Mobilnummer", AnsprechpartnerRegeln.Fehler(Daten(mobil: "siehe oben")));
        Assert.Null(AnsprechpartnerRegeln.Fehler(Daten(mobil: "+49 (0) 170 / 123-45, Durchwahl 12")));
    }

    // ---------- Ändern ----------

    [Fact]
    public void OhneAenderungIstDieListeLeer()
    {
        var ap = Person();

        var aenderungen = AnsprechpartnerRegeln.Aenderungen(ap, Daten());

        Assert.Empty(aenderungen);
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, AnsprechpartnerRegeln.OdooFelder(aenderungen));
    }

    [Fact]
    public void AenderungenNennenFeldAltUndNeu()
    {
        var aenderungen = AnsprechpartnerRegeln.Aenderungen(Person(),
            Daten(email: "e.muster@beispiel.example", mobil: "0170 1234567", aktiv: false));

        Assert.Equal(["E-Mail", "Mobil", "Aktiv"], aenderungen.Select(a => a.Feld));
        Assert.Equal(new AnsprechpartnerAenderung("E-Mail", "erika.muster@beispiel.example", "e.muster@beispiel.example"), aenderungen[0]);
        Assert.Equal(new AnsprechpartnerAenderung("Mobil", null, "0170 1234567"), aenderungen[1]);
    }

    [Fact]
    public void MobilNotizUndRolleVertragBetreffenOdooNicht()
    {
        var aenderungen = AnsprechpartnerRegeln.Aenderungen(Person(), Daten(mobil: "0170 1234567", notiz: "nur vormittags", vertrag: true));

        Assert.Equal(3, aenderungen.Count);
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, AnsprechpartnerRegeln.OdooFelder(aenderungen));
    }

    [Fact]
    public void OdooFelderJeAenderung()
    {
        AnsprechpartnerOdooFeld Felder(AnsprechpartnerDaten d) =>
            AnsprechpartnerRegeln.OdooFelder(AnsprechpartnerRegeln.Aenderungen(Person(), d));

        // Der Titel steht in Odoo im Namensfeld („Dr. Muster“)
        Assert.Equal(AnsprechpartnerOdooFeld.Name, Felder(Daten(titel: "Dr.")));
        Assert.Equal(AnsprechpartnerOdooFeld.Name, Felder(Daten(nachname: "Muster-Beispiel")));
        Assert.Equal(AnsprechpartnerOdooFeld.Anrede, Felder(Daten(Anrede.Keine)));
        Assert.Equal(AnsprechpartnerOdooFeld.Position | AnsprechpartnerOdooFeld.Telefon, Felder(Daten(position: "Leitung Einkauf", telefon: null)));
        Assert.Equal(AnsprechpartnerOdooFeld.Email | AnsprechpartnerOdooFeld.Aktiv, Felder(Daten(email: null, aktiv: false)));
    }

    [Fact]
    public void AnwendenLaesstDieRollenAusOdooStehen()
    {
        var ap = Person();
        ap.Rollen = AnsprechpartnerRolle.Hauptansprechpartner | AnsprechpartnerRolle.Technik;

        AnsprechpartnerRegeln.Anwenden(ap, Daten(titel: "Dr.", mobil: "0170 1234567", vertrag: true));
        Assert.Equal(AnsprechpartnerRolle.Hauptansprechpartner | AnsprechpartnerRolle.Technik | AnsprechpartnerRolle.Vertrag, ap.Rollen);
        Assert.Equal("Dr.", ap.Titel);
        Assert.Equal("0170 1234567", ap.TelefonMobil);
        Assert.Equal("Dr. Muster", AnsprechpartnerRegeln.OdooName(ap));

        AnsprechpartnerRegeln.Anwenden(ap, Daten(vertrag: false));
        Assert.Equal(AnsprechpartnerRolle.Hauptansprechpartner | AnsprechpartnerRolle.Technik, ap.Rollen);
        Assert.Equal("Muster", AnsprechpartnerRegeln.OdooName(ap));
    }

    // ---------- Odoo-Import ----------

    [Fact]
    public void Import_UebernimmtAllesWennHierNichtsOffenIst()
    {
        var ap = Person();
        ap.Titel = "Dr.";
        ap.TelefonMobil = "0170 1234567";
        ap.Notiz = "nur vormittags";
        ap.Rollen |= AnsprechpartnerRolle.Vertrag;

        var angekommen = AnsprechpartnerRegeln.AusOdoo(ap,
            Odoo(vorname: "Erika Maria", anrede: Anrede.Keine, position: null, email: "em@beispiel.example", telefon: "030 99", aktiv: false));

        Assert.False(angekommen);
        Assert.Equal("Erika Maria", ap.Vorname);
        Assert.Equal(Anrede.Keine, ap.Anrede);
        Assert.Null(ap.Position);
        Assert.Equal("em@beispiel.example", ap.Email);
        Assert.Equal("030 99", ap.TelefonFestnetz);
        Assert.False(ap.Aktiv);
        // Was Odoo nicht kennt, fasst der Import nie an
        Assert.Equal("Dr.", ap.Titel);
        Assert.Equal("0170 1234567", ap.TelefonMobil);
        Assert.Equal("nur vormittags", ap.Notiz);
        Assert.True(ap.Rollen.HasFlag(AnsprechpartnerRolle.Vertrag));
    }

    [Fact]
    public void Import_UeberschreibtHierGeaendertesNicht_AberDieUebrigenFelder()
    {
        var ap = Person();
        ap.Email = "neu@beispiel.example";
        ap.OdooOffen = AnsprechpartnerOdooFeld.Email;
        ap.OdooHinweis = "In Odoo steht es noch nicht: …";

        var angekommen = AnsprechpartnerRegeln.AusOdoo(ap, Odoo(position: "Leitung Einkauf"));

        Assert.False(angekommen);
        Assert.Equal("neu@beispiel.example", ap.Email);
        Assert.Equal("Leitung Einkauf", ap.Position);
        Assert.Equal(AnsprechpartnerOdooFeld.Email, ap.OdooOffen);
        Assert.NotNull(ap.OdooHinweis);
    }

    [Fact]
    public void Import_NimmtDieMarkierungWegSobaldOdooDenselbenWertFuehrt()
    {
        var ap = Person();
        ap.Email = "neu@beispiel.example";
        ap.Aktiv = false;
        ap.OdooOffen = AnsprechpartnerOdooFeld.Email | AnsprechpartnerOdooFeld.Aktiv;
        ap.OdooHinweis = "In Odoo steht es noch nicht: …";

        // Die E-Mail ist angekommen (Großschreibung egal), „inaktiv“ noch nicht
        Assert.False(AnsprechpartnerRegeln.AusOdoo(ap, Odoo(email: "Neu@Beispiel.example")));
        Assert.Equal(AnsprechpartnerOdooFeld.Aktiv, ap.OdooOffen);
        Assert.False(ap.Aktiv);
        Assert.NotNull(ap.OdooHinweis);

        Assert.True(AnsprechpartnerRegeln.AusOdoo(ap, Odoo(email: "neu@beispiel.example", aktiv: false)));
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, ap.OdooOffen);
        Assert.Null(ap.OdooHinweis);
    }

    [Fact]
    public void Import_HierAngelegterBleibtBisOdooIhnKennt()
    {
        // Hier angelegt, in Odoo inzwischen von Hand ergänzt — mit anderer Telefonnummer
        var ap = Person(odooId: null);
        ap.OdooOffen = AnsprechpartnerOdooFeld.Alle;
        var odoo = Odoo(telefon: "030 0000");

        var treffer = AnsprechpartnerRegeln.HierVorhanden([ap], odoo);
        Assert.Same(ap, treffer);

        Assert.False(AnsprechpartnerRegeln.AusOdoo(ap, odoo));
        Assert.Equal("+49 30 1234-50", ap.TelefonFestnetz);
        Assert.Equal(AnsprechpartnerOdooFeld.Telefon, ap.OdooOffen);
    }

    [Fact]
    public void Verknuepfen_UeberDieEmailAdresse()
    {
        var hier = Person(odooId: null);
        var andere = new Ansprechpartner { Id = 2, Nachname = "Beispiel", Email = "b@beispiel.example" };

        Assert.Same(hier, AnsprechpartnerRegeln.HierVorhanden([andere, hier], Odoo(vorname: "E.", email: "ERIKA.MUSTER@beispiel.example")));
    }

    [Fact]
    public void Verknuepfen_OhneEmailUeberDenNamen()
    {
        var hier = Person(odooId: null);
        hier.Email = null;

        Assert.Same(hier, AnsprechpartnerRegeln.HierVorhanden([hier], Odoo(vorname: "erika", nachname: "MUSTER")));
        // Gleicher Name, aber beide mit (verschiedener) E-Mail: zwei Personen
        hier.Email = "anders@beispiel.example";
        Assert.Null(AnsprechpartnerRegeln.HierVorhanden([hier], Odoo()));
    }

    [Fact]
    public void Verknuepfen_NieMitSchonVerknuepftenOderDemSammelEintrag()
    {
        var verknuepft = Person(odooId: 7001);
        var sammel = new Ansprechpartner
        {
            Id = 3, Nachname = AnsprechpartnerRegeln.SammelNachname, Email = "erika.muster@beispiel.example",
            Rollen = AnsprechpartnerRolle.Rechnungsempfang,
        };

        Assert.Null(AnsprechpartnerRegeln.HierVorhanden([verknuepft, sammel], Odoo()));
    }

    [Fact]
    public void Verknuepfen_MehrdeutigesBleibtGetrennt()
    {
        var a = new Ansprechpartner { Id = 4, Vorname = "Erika", Nachname = "Muster" };
        var b = new Ansprechpartner { Id = 5, Vorname = "Erika", Nachname = "Muster" };

        Assert.Null(AnsprechpartnerRegeln.HierVorhanden([a, b], Odoo(email: null)));
    }

    [Fact]
    public void SammelEintrag_IstNurDerVomImportAngelegte()
    {
        var sammel = new Ansprechpartner { Nachname = AnsprechpartnerRegeln.SammelNachname, Rollen = AnsprechpartnerRolle.Rechnungsempfang };
        // Hier angelegt, trägt die Rolle (gleiche Adresse wie die Rechnungs-E-Mail): kein Sammel-Eintrag
        var hier = Person(odooId: null);
        hier.Rollen = AnsprechpartnerRolle.Rechnungsempfang;
        var inOdoo = Person();
        inOdoo.Rollen = AnsprechpartnerRolle.Rechnungsempfang;

        Assert.True(AnsprechpartnerRegeln.IstSammelRechnungsempfang(sammel));
        Assert.False(AnsprechpartnerRegeln.IstSammelRechnungsempfang(hier));
        Assert.False(AnsprechpartnerRegeln.IstSammelRechnungsempfang(inOdoo));
    }
}
