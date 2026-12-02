using System.Text.Json;
using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

/// <summary>
/// Ansprechpartner nach Odoo schreiben — gegen ein nachgestelltes Odoo mit erfundenen Daten.
/// Entscheidend: nur die hier geänderten Felder, nur am richtigen Kontakt, und keine Person doppelt.
/// </summary>
public class AnsprechpartnerOdooTests
{
    private const int Firma = 4100;
    private const int Kontakt = 4101;
    private const string Firmenname = "Beispiel Logistik GmbH";

    private static NachgestelltesOdoo Odoo(bool mitKontakt = true)
    {
        var odoo = new NachgestelltesOdoo();
        var schema = odoo.Schema["res.partner"];
        schema["x_studio_nachname"] = new("char");
        schema["function"] = new("char");
        schema["active"] = new("boolean");
        odoo.Neu("res.partner", Firma, new() { ["name"] = Firmenname, ["is_company"] = true, ["active"] = true });
        if (mitKontakt)
            odoo.Neu("res.partner", Kontakt, new()
            {
                ["name"] = "Muster", ["x_studio_vorname"] = "Erika", ["x_studio_nachname"] = "Muster", ["x_studio_anrede"] = 2,
                ["function"] = "Einkauf", ["email"] = "erika.muster@beispiel.example", ["phone"] = "+49 30 1234-50",
                ["parent_id"] = Firma, ["type"] = "contact", ["active"] = true,
            });
        return odoo;
    }

    private static Ansprechpartner Person(int? odooId = Kontakt) => new()
    {
        Id = 1, KundeId = 10, OdooId = odooId, Anrede = Anrede.Frau, Vorname = "Erika", Nachname = "Muster",
        Position = "Einkauf", Email = "erika.muster@beispiel.example", TelefonFestnetz = "+49 30 1234-50",
    };

    private static Task<AnsprechpartnerSchreibErgebnis> Schreiben(
        NachgestelltesOdoo odoo, Ansprechpartner ap, AnsprechpartnerOdooFeld felder,
        bool firmaPruefen = false, int[]? vergeben = null, int firma = Firma) =>
        AnsprechpartnerOdoo.SchreibenAsync(odoo, ap, firma, Firmenname, felder, firmaPruefen, vergeben ?? []);

    // ---------- Ändern ----------

    [Fact]
    public async Task NurDasGeaenderteFeldWirdGeschrieben()
    {
        var odoo = Odoo();
        // In Odoo hat inzwischen jemand die Telefonnummer geändert — die bleibt
        odoo.Satz("res.partner", Kontakt)["phone"] = "030 0000";
        var ap = Person();
        ap.Email = "e.muster@beispiel.example";

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Email);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        Assert.Equal(Kontakt, ergebnis.OdooId);
        var satz = odoo.Satz("res.partner", Kontakt);
        Assert.Equal("e.muster@beispiel.example", satz["email"]);
        Assert.Equal("030 0000", satz["phone"]);
        Assert.Equal(1, odoo.Anzahl("res.partner.write"));
        Assert.Equal(0, odoo.Anzahl("res.partner.create"));
    }

    [Fact]
    public async Task GleicherStandIstErledigtOhneZuSchreiben()
    {
        var odoo = Odoo();

        var ergebnis = await Schreiben(odoo, Person(), AnsprechpartnerOdooFeld.Alle);

        Assert.Equal(AnsprechpartnerSchreibAusgang.SchonEingetragen, ergebnis.Ausgang);
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, ergebnis.NichtGeschrieben);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task NameAnredeUndTitelGehenInDieRichtigenFelder()
    {
        var odoo = Odoo();
        var ap = Person();
        (ap.Anrede, ap.Titel, ap.Vorname, ap.Nachname) = (Anrede.Herr, "Dr.", "Erik", "Muster-Beispiel");

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Name | AnsprechpartnerOdooFeld.Anrede);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        var satz = odoo.Satz("res.partner", Kontakt);
        Assert.Equal("Dr. Muster-Beispiel", satz["name"]);
        Assert.Equal("Erik", satz["x_studio_vorname"]);
        Assert.Equal("Muster-Beispiel", satz["x_studio_nachname"]);
        Assert.Equal(1, satz["x_studio_anrede"]); // „Herr“ — in dieser Datenbank nachgeschlagen
    }

    [Fact]
    public async Task LeerenUndInaktivSetzen()
    {
        var odoo = Odoo();
        var ap = Person();
        (ap.Anrede, ap.Position, ap.TelefonFestnetz, ap.Aktiv) = (Anrede.Keine, null, null, false);

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        var satz = odoo.Satz("res.partner", Kontakt);
        Assert.Null(satz["x_studio_anrede"]);
        Assert.Null(satz["function"]);
        Assert.Null(satz["phone"]);
        Assert.NotEqual(true, satz["active"]);
        Assert.Equal("erika.muster@beispiel.example", satz["email"]);
    }

    [Fact]
    public async Task NichtZuordenbareAnredeWirdGemeldetDerRestGeschrieben()
    {
        var odoo = Odoo();
        odoo.Tabelle("x_titel").Clear();
        odoo.Satz("res.partner", Kontakt)["x_studio_anrede"] = null;
        var ap = Person();
        ap.Position = "Leitung Einkauf";

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Anrede | AnsprechpartnerOdooFeld.Position);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        Assert.Equal(AnsprechpartnerOdooFeld.Anrede, ergebnis.NichtGeschrieben);
        Assert.Single(ergebnis.Hinweise!);
        Assert.Equal("Leitung Einkauf", odoo.Satz("res.partner", Kontakt)["function"]);
    }

    [Fact]
    public async Task FehlendeZusatzfelderWerdenNichtGeschrieben()
    {
        var odoo = Odoo();
        odoo.Schema["res.partner"].Remove("x_studio_nachname");
        odoo.Schema["res.partner"]["x_studio_vorname"] = new("char", NurLesen: true);
        odoo.Satz("res.partner", Kontakt).Remove("x_studio_nachname");
        var ap = Person();
        (ap.Vorname, ap.Nachname) = ("Erik", "Beispiel");

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Name);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Geschrieben, ergebnis.Ausgang);
        var satz = odoo.Satz("res.partner", Kontakt);
        Assert.Equal("Beispiel", satz["name"]);
        Assert.Equal("Erika", satz["x_studio_vorname"]);
    }

    // ---------- Der richtige Kontakt ----------

    [Fact]
    public async Task UnbekannterKontaktUndUnbekannteFirmaWerdenGemeldet()
    {
        var odoo = Odoo();

        Assert.Equal(AnsprechpartnerSchreibAusgang.KontaktFehlt,
            (await Schreiben(odoo, Person(odooId: 99999), AnsprechpartnerOdooFeld.Alle)).Ausgang);
        Assert.Equal(AnsprechpartnerSchreibAusgang.FirmaFehlt,
            (await Schreiben(odoo, Person(), AnsprechpartnerOdooFeld.Alle, firma: 88888)).Ausgang);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
        Assert.Equal(0, odoo.Anzahl("res.partner.create"));
    }

    [Fact]
    public async Task KontaktAnAndererFirmaBleibtUnberuehrt()
    {
        var odoo = Odoo();
        odoo.Neu("res.partner", 4200, new() { ["name"] = "Ganz Andere Firma AG", ["is_company"] = true, ["active"] = true });
        odoo.Satz("res.partner", Kontakt)["parent_id"] = 4200;
        var ap = Person();
        ap.Email = "neu@beispiel.example";

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Email);

        Assert.Equal(AnsprechpartnerSchreibAusgang.AndererKontakt, ergebnis.Ausgang);
        Assert.Equal("erika.muster@beispiel.example", odoo.Satz("res.partner", Kontakt)["email"]);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
    }

    [Fact]
    public async Task TestdatenbankMitAndererFirmaUnterDerNummerBleibtUnberuehrt()
    {
        // Die Testdatenbank ist eine ältere Kopie: Unter derselben Nummer steht dort eine andere Firma
        var odoo = Odoo();
        odoo.Satz("res.partner", Firma)["name"] = "Ganz Andere Firma AG";
        var ap = Person();
        ap.Email = "neu@beispiel.example";

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Email, firmaPruefen: true);

        Assert.Equal(AnsprechpartnerSchreibAusgang.AndereFirma, ergebnis.Ausgang);
        Assert.Equal(0, odoo.Anzahl("res.partner.write"));
        Assert.Equal(0, odoo.Anzahl("res.partner.create"));
    }

    // ---------- Neu anlegen ----------

    [Fact]
    public async Task NeuerAnsprechpartnerEntstehtUnterDerFirma()
    {
        var odoo = Odoo(mitKontakt: false);
        var ap = Person(odooId: null);
        (ap.Titel, ap.TelefonMobil, ap.Notiz) = ("Dr.", "0170 1234567", "nur vormittags");

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Angelegt, ergebnis.Ausgang);
        var satz = odoo.Satz("res.partner", ergebnis.OdooId!.Value);
        Assert.Equal("Dr. Muster", satz["name"]);
        Assert.Equal("Erika", satz["x_studio_vorname"]);
        Assert.Equal("Muster", satz["x_studio_nachname"]);
        Assert.Equal(2, satz["x_studio_anrede"]);
        Assert.Equal("Einkauf", satz["function"]);
        Assert.Equal("erika.muster@beispiel.example", satz["email"]);
        Assert.Equal("+49 30 1234-50", satz["phone"]);
        Assert.Equal(Firma, satz["parent_id"]);
        Assert.Equal("contact", satz["type"]);
        Assert.Equal(true, satz["active"]);
        // Mobilnummer und Notiz kennt Odoo nicht — sie gehen nirgends hin
        Assert.DoesNotContain(satz.Values, w => w is "0170 1234567" or "nur vormittags");
        Assert.Equal(1, odoo.Anzahl("res.partner.create"));
    }

    [Fact]
    public async Task VorhandenePersonWirdVerknuepftStattDoppeltAngelegt()
    {
        // In Odoo gibt es die Person schon (gleiche E-Mail-Adresse), hier wurde sie neu angelegt
        var odoo = Odoo();
        var ap = Person(odooId: null);
        ap.Position = "Leitung Einkauf";

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Verknuepft, ergebnis.Ausgang);
        Assert.Equal(Kontakt, ergebnis.OdooId);
        Assert.Equal("Leitung Einkauf", odoo.Satz("res.partner", Kontakt)["function"]);
        Assert.Equal(0, odoo.Anzahl("res.partner.create"));
    }

    [Fact]
    public async Task ZweimalAnlegenErgibtNurEinenKontakt()
    {
        // Probebetrieb: Die Nummer aus der Testdatenbank wird hier nicht gespeichert — der zweite Versuch findet den Kontakt wieder
        var odoo = Odoo(mitKontakt: false);
        var ap = Person(odooId: null);

        var erster = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle, firmaPruefen: true);
        var zweiter = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle, firmaPruefen: true);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Angelegt, erster.Ausgang);
        Assert.Equal(AnsprechpartnerSchreibAusgang.Verknuepft, zweiter.Ausgang);
        Assert.Equal(erster.OdooId, zweiter.OdooId);
        Assert.Equal(1, odoo.Anzahl("res.partner.create"));
    }

    [Fact]
    public async Task SchonVergebenerKontaktWirdNichtEinZweitesMalVerknuepft()
    {
        // Zwei Personen teilen sich ein Postfach: Der Odoo-Kontakt gehört hier schon der anderen
        var odoo = Odoo();
        var ap = Person(odooId: null);
        (ap.Vorname, ap.Nachname) = ("Max", "Beispiel");

        var ergebnis = await Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Alle, vergeben: [Kontakt]);

        Assert.Equal(AnsprechpartnerSchreibAusgang.Angelegt, ergebnis.Ausgang);
        Assert.NotEqual(Kontakt, ergebnis.OdooId);
        Assert.Equal("Muster", odoo.Satz("res.partner", Kontakt)["name"]);
    }

    [Fact]
    public async Task OdooFehlerKommtAlsAusnahmeOhneZuSchreiben()
    {
        var odoo = Odoo();
        odoo.Fehler = aufruf => aufruf == "res.partner.write" ? "odoo.exceptions.AccessError" : null;
        var ap = Person();
        ap.Email = "neu@beispiel.example";

        var fehler = await Assert.ThrowsAsync<OdooFehlerException>(() => Schreiben(odoo, ap, AnsprechpartnerOdooFeld.Email));

        Assert.Equal("odoo.exceptions.AccessError", fehler.Art);
        Assert.Equal("erika.muster@beispiel.example", odoo.Satz("res.partner", Kontakt)["email"]);
    }

    // ---------- Lesen und Rundlauf mit der Import-Regel ----------

    [Theory]
    [InlineData("Herr", Anrede.Herr)]
    [InlineData("Mr.", Anrede.Herr)]
    [InlineData("Frau", Anrede.Frau)]
    [InlineData("Ms.", Anrede.Frau)]
    [InlineData("Mrs.", Anrede.Frau)]
    public void AnredeAusDerBezeichnung(string bezeichnung, Anrede erwartet)
    {
        var person = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["id"] = 1, ["name"] = "Muster", ["active"] = true, ["x_studio_anrede"] = new object[] { 5, bezeichnung },
        });

        Assert.Equal(erwartet, AnsprechpartnerOdoo.Lesen(person, 1).Anrede);
    }

    [Fact]
    public void LesenNimmtZusatzfelderSonstDasLetzteWortAlsNachnamen()
    {
        var mitFeldern = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["id"] = 1, ["name"] = "Dr. Muster", ["x_studio_vorname"] = "Erika", ["x_studio_nachname"] = "Muster",
            ["function"] = false, ["email"] = false, ["phone"] = false, ["active"] = true, ["x_studio_anrede"] = false,
        });
        var nurName = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
        {
            ["id"] = 2, ["name"] = "Max von Beispiel", ["active"] = false, ["x_title_custom"] = "Mister",
        });

        Assert.Equal(new AnsprechpartnerOdooWerte("Erika", "Muster", Anrede.Keine, null, null, null, true, "Dr. Muster"),
            AnsprechpartnerOdoo.Lesen(mitFeldern, 1));
        Assert.Equal(new AnsprechpartnerOdooWerte("Max von", "Beispiel", Anrede.Herr, null, null, null, false, "Max von Beispiel"),
            AnsprechpartnerOdoo.Lesen(nurName, 2));
    }

    [Fact]
    public async Task Rundlauf_NurDerTitelGeaendert_BleibtOffenBisErImOdooNamenSteht()
    {
        var odoo = Odoo();
        var ap = Person();
        ap.Titel = "Dr.";
        ap.OdooOffen = AnsprechpartnerOdooFeld.Name;

        // Vor- und Nachname stimmen schon — der Titel fehlt in Odoo aber noch
        Assert.False(AnsprechpartnerRegeln.AusOdoo(ap, await ImportStand(odoo)));
        Assert.Equal(AnsprechpartnerOdooFeld.Name, ap.OdooOffen);
        Assert.Equal("Dr.", ap.Titel);

        await Schreiben(odoo, ap, ap.OdooOffen);

        Assert.Equal("Dr. Muster", odoo.Satz("res.partner", Kontakt)["name"]);
        Assert.True(AnsprechpartnerRegeln.AusOdoo(ap, await ImportStand(odoo)));
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, ap.OdooOffen);
    }

    [Fact]
    public async Task Rundlauf_NachDemSchreibenNimmtDerImportDieMarkierungWeg()
    {
        var odoo = Odoo();
        var ap = Person();
        (ap.Anrede, ap.Titel, ap.Nachname, ap.Email, ap.Aktiv) = (Anrede.Herr, "Dr.", "Muster-Beispiel", "neu@beispiel.example", false);
        ap.OdooOffen = AnsprechpartnerOdooFeld.Name | AnsprechpartnerOdooFeld.Anrede | AnsprechpartnerOdooFeld.Email | AnsprechpartnerOdooFeld.Aktiv;
        ap.OdooHinweis = "In Odoo steht es noch nicht: …";

        // Vor dem Schreiben: Der Import lässt die hier geänderten Felder stehen
        Assert.False(AnsprechpartnerRegeln.AusOdoo(ap, await ImportStand(odoo)));
        Assert.Equal("neu@beispiel.example", ap.Email);

        await Schreiben(odoo, ap, ap.OdooOffen);

        // Nach dem Schreiben führt Odoo dieselben Werte — die Markierung fällt weg
        Assert.True(AnsprechpartnerRegeln.AusOdoo(ap, await ImportStand(odoo)));
        Assert.Equal(AnsprechpartnerOdooFeld.Keine, ap.OdooOffen);
        Assert.Null(ap.OdooHinweis);
        Assert.Equal((Anrede.Herr, "Dr.", "Erika", "Muster-Beispiel", "neu@beispiel.example", false),
            (ap.Anrede, ap.Titel, ap.Vorname, ap.Nachname, ap.Email, ap.Aktiv));
    }

    /// <summary>Liest den Kontakt so, wie es der Odoo-Import tut.</summary>
    private static async Task<AnsprechpartnerOdooWerte> ImportStand(NachgestelltesOdoo odoo)
    {
        var personen = await odoo.AusfuehrenAsync("res.partner", "search_read",
            [new object[] { new object[] { "id", "=", Kontakt } }],
            new Dictionary<string, object>
            {
                ["fields"] = AnsprechpartnerOdoo.LeseFelder.Where(f => odoo.Schema["res.partner"].ContainsKey(f)).ToArray(),
            });
        return AnsprechpartnerOdoo.Lesen(personen[0], Kontakt);
    }
}
