using Rausoft.Erp.Domain.Vertrieb;

namespace Rausoft.Erp.Tests.Vertrieb;

/// <summary>
/// Regeln der Pipeline (MP 15.12.2026): Eine Verkaufschance darf ohne Kunden beginnen, ein Verlust
/// braucht einen Grund, und ein in Odoo bestätigter Auftrag führt nur zu einem Hinweis.
/// </summary>
public class VerkaufschancenRegelnTests
{
    [Fact]
    public void ChanceDarfOhneKundenBeginnen_AberNichtOhneFirmaUndKontakt()
    {
        Assert.Null(VerkaufschancenRegeln.Pruefen("Infomappe", null, "Muster GmbH", null, null));
        Assert.Null(VerkaufschancenRegeln.Pruefen("Infomappe", null, " ", "Dana Beispiel", null));
        Assert.Null(VerkaufschancenRegeln.Pruefen("Infomappe", 12, null, null, null));
        Assert.NotNull(VerkaufschancenRegeln.Pruefen("Infomappe", null, " ", null, null));
    }

    [Fact]
    public void TitelUndNotizHabenGrenzen()
    {
        Assert.NotNull(VerkaufschancenRegeln.Pruefen("  ", 12, null, null, null));
        Assert.NotNull(VerkaufschancenRegeln.Pruefen(new string('x', 301), 12, null, null, null));
        Assert.NotNull(VerkaufschancenRegeln.Pruefen("Titel", 12, null, null, new string('x', 4001)));
    }

    [Fact]
    public void VerlustBrauchtEinenGrund_GewinnNicht()
    {
        Assert.Null(VerkaufschancenRegeln.AbschlussPruefen(VerkaufschanceStatus.Offen, gewonnen: true, null));
        Assert.NotNull(VerkaufschancenRegeln.AbschlussPruefen(VerkaufschanceStatus.Offen, gewonnen: false, "  "));
        Assert.Null(VerkaufschancenRegeln.AbschlussPruefen(VerkaufschanceStatus.Offen, gewonnen: false, "anderer Anbieter"));
    }

    [Fact]
    public void AbgeschlosseneChanceMussErstWiederGeoeffnetWerden()
    {
        Assert.NotNull(VerkaufschancenRegeln.AbschlussPruefen(VerkaufschanceStatus.Gewonnen, gewonnen: false, "Grund"));
        Assert.NotNull(VerkaufschancenRegeln.AbschlussPruefen(VerkaufschanceStatus.Verloren, gewonnen: true, null));
    }

    [Fact]
    public void VorgangGehoertZurGewonnenenChanceDesselbenKunden()
    {
        // Beim Gewinnen und an einer schon gewonnenen Chance
        Assert.Null(VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Offen, gewinntGerade: true, 12, 12));
        Assert.Null(VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Gewonnen, gewinntGerade: false, 12, 12));

        // Nicht an einer offenen (ohne zu gewinnen) oder verlorenen
        Assert.NotNull(VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Offen, gewinntGerade: false, 12, 12));
        Assert.NotNull(VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Verloren, gewinntGerade: true, 12, 12));
    }

    [Fact]
    public void VorgangBrauchtEinenKunden_UndZwarDenselben()
    {
        Assert.Contains("Kunden zugeordnet", VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Offen, true, null, 12));
        Assert.Contains("anderen Kunden", VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Offen, true, 12, 13));
        // Der Vorgang wurde inzwischen gelöscht
        Assert.Contains("gibt es nicht", VerkaufschancenRegeln.VorgangPruefen(VerkaufschanceStatus.Gewonnen, false, 12, null));
    }

    [Fact]
    public void LageText_EineChanceMitStufeUndTitel_MehrereAlsZahl()
    {
        Assert.Null(VerkaufschancenRegeln.LageText([]));
        Assert.Equal("Verkaufschance (Angebot): Infomappe – Muster GmbH",
            VerkaufschancenRegeln.LageText([("Infomappe – Muster GmbH", "Angebot")]));
        Assert.Equal("2 Verkaufschancen offen", VerkaufschancenRegeln.LageText([("A", "Neu"), ("B", "Angebot")]));
        Assert.EndsWith("…", VerkaufschancenRegeln.LageText([(new string('x', 200), "Neu")]));
    }

    [Fact]
    public void Zurueckgestellt_NurOffeneMitDatumInDerZukunft()
    {
        var heute = new DateOnly(2026, 12, 15);
        Assert.True(VerkaufschancenRegeln.IstZurueckgestellt(VerkaufschanceStatus.Offen, heute.AddDays(1), heute));
        // Am Tag selbst ist die Chance wieder da
        Assert.False(VerkaufschancenRegeln.IstZurueckgestellt(VerkaufschanceStatus.Offen, heute, heute));
        Assert.False(VerkaufschancenRegeln.IstZurueckgestellt(VerkaufschanceStatus.Offen, null, heute));
        Assert.False(VerkaufschancenRegeln.IstZurueckgestellt(VerkaufschanceStatus.Verloren, heute.AddDays(30), heute));
    }

    [Fact]
    public void ZurueckstellenBrauchtDatumInDerZukunftUndGrund()
    {
        var heute = new DateOnly(2026, 12, 15);
        Assert.Null(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Offen, heute.AddDays(28), "Budgetrunde im Februar", heute));
        Assert.NotNull(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Offen, null, "Grund", heute));
        Assert.NotNull(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Offen, heute, "Grund", heute));
        Assert.NotNull(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Offen, heute.AddDays(28), "  ", heute));
        Assert.NotNull(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Offen, heute.AddDays(800), "Grund", heute));
        Assert.NotNull(VerkaufschancenRegeln.ZurueckstellenPruefen(VerkaufschanceStatus.Gewonnen, heute.AddDays(28), "Grund", heute));
    }

    [Fact]
    public void AutomatischGehtEsNurNachVorn()
    {
        // Infomappe (2) gesendet, Chance steht in „Neu“ (1): rückt vor
        Assert.True(VerkaufschancenRegeln.RuecktVor(VerkaufschanceStatus.Offen, 1, 2, zielAktiv: true));
        // Steht schon in „Angebot“ (3) und bekommt noch einmal die Infomappe: bleibt
        Assert.False(VerkaufschancenRegeln.RuecktVor(VerkaufschanceStatus.Offen, 3, 2, zielAktiv: true));
        Assert.False(VerkaufschancenRegeln.RuecktVor(VerkaufschanceStatus.Offen, 2, 2, zielAktiv: true));
        // Ausgeblendete Stufe und abgeschlossene Chance: nichts
        Assert.False(VerkaufschancenRegeln.RuecktVor(VerkaufschanceStatus.Offen, 1, 2, zielAktiv: false));
        Assert.False(VerkaufschancenRegeln.RuecktVor(VerkaufschanceStatus.Gewonnen, 1, 2, zielAktiv: true));
    }

    [Fact]
    public void MailAusDerAkte_TrifftNurDieEinzigeOffeneChance()
    {
        Assert.Equal(7, VerkaufschancenRegeln.EinzigeOffene([7]));
        // Zwei offene Chancen: nicht zu entscheiden, welche gemeint ist
        Assert.Null(VerkaufschancenRegeln.EinzigeOffene([7, 9]));
        Assert.Null(VerkaufschancenRegeln.EinzigeOffene([]));
    }

    [Fact]
    public void ErstesAngebotSeitDemAnlegen_OhneStornierteUndAeltere()
    {
        var angelegt = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);
        var treffer = VerkaufschancenRegeln.ErstesAngebotSeit(angelegt,
        [
            ("S01100", new DateOnly(2026, 3, 1), "sale"),     // früheres Geschäft
            ("S01305", new DateOnly(2026, 11, 12), "cancel"), // storniert
            ("S01320", new DateOnly(2026, 12, 2), "sent"),
            ("S01310", new DateOnly(2026, 11, 25), "draft"),
            ("S01330", null, "draft"),
        ]);
        Assert.Equal(("S01310", new DateOnly(2026, 11, 25)), treffer);
        Assert.Null(VerkaufschancenRegeln.ErstesAngebotSeit(angelegt, [("S01100", new DateOnly(2026, 3, 1), "sale")]));
    }

    [Fact]
    public void KundeWirdNurBeiEindeutigerAdresseVonSelbstZugeordnet()
    {
        // Zwei Ansprechpartner desselben Kunden mit dieser Adresse: eindeutig
        Assert.Equal(12, VerkaufschancenRegeln.EindeutigerKunde([12, 12]));
        // Die Adresse steht bei zwei Kunden (z. B. Berater): nicht raten
        Assert.Null(VerkaufschancenRegeln.EindeutigerKunde([12, 13]));
        Assert.Null(VerkaufschancenRegeln.EindeutigerKunde([]));
    }

    [Fact]
    public void AnredeOhneKunde_IstNeutral()
    {
        Assert.Equal("Guten Tag Dana Beispiel", VerkaufschancenRegeln.AnredeOhneKunde(" Dana Beispiel "));
        // Ohne Namen bleibt es bei „Sehr geehrte Damen und Herren“ (Rückfall der Mailregeln)
        Assert.Null(VerkaufschancenRegeln.AnredeOhneKunde("  "));
    }

    [Fact]
    public void TitelVorschlag_AusFormularUndFirma()
    {
        Assert.Equal("Infomappe – Muster GmbH", VerkaufschancenRegeln.TitelVorschlag("Infomappe", "Muster GmbH", "Dana Beispiel"));
        Assert.Equal("Dana Beispiel", VerkaufschancenRegeln.TitelVorschlag(null, " ", "Dana Beispiel"));
        Assert.Equal("Infomappe", VerkaufschancenRegeln.TitelVorschlag("Infomappe", null, null));
        Assert.Equal("Verkaufschance", VerkaufschancenRegeln.TitelVorschlag(null, null, null));
    }

    [Fact]
    public void Anzeige_KundeVorFirmaVorKontakt()
    {
        Assert.Equal("Kunde AG", VerkaufschancenRegeln.Anzeige("Kunde AG", "Firma laut Formular", "Dana"));
        Assert.Equal("Firma laut Formular", VerkaufschancenRegeln.Anzeige(null, "Firma laut Formular", "Dana"));
        Assert.Equal("Dana", VerkaufschancenRegeln.Anzeige(null, "", "Dana"));
        Assert.Equal("ohne Firma", VerkaufschancenRegeln.Anzeige(null, null, null));
    }

    [Fact]
    public void BestelltHinweis_NurBestaetigteAuftraegeNachDemAnlegen()
    {
        var angelegt = new DateTime(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);

        // Ein Angebot ist noch keine Bestellung; ein älterer Auftrag gehört zu einem früheren Verkauf
        Assert.Null(VerkaufschancenRegeln.BestelltHinweis(angelegt,
        [
            ("S01300", new DateOnly(2026, 11, 20), false),
            ("S01100", new DateOnly(2026, 3, 1), true),
            ("S01250", null, true),
        ]));

        var hinweis = VerkaufschancenRegeln.BestelltHinweis(angelegt,
        [
            ("S01320", new DateOnly(2026, 12, 2), true),
            ("S01310", new DateOnly(2026, 11, 25), true),
        ]);
        Assert.Contains("S01310", hinweis);
        Assert.Contains("25.11.2026", hinweis);
    }

    [Fact]
    public void AufgabenEinerChanceHabenEigenenStrang()
    {
        Assert.Equal("chance:42", VerkaufschancenRegeln.StrangSchluessel(42));
        Assert.Equal("Verkaufschance: Infomappe – Muster GmbH", VerkaufschancenRegeln.Bezug("Infomappe – Muster GmbH"));
        Assert.Equal(300, VerkaufschancenRegeln.Bezug(new string('x', 400)).Length);
    }

    [Theory]
    [InlineData("Neue Buchung, Terminbestätigung", "Neue Buchung: Präsentation ID.prove", true)]
    [InlineData("Neue Buchung, Terminbestätigung", "WG: terminbestätigung für Dienstag", true)]
    [InlineData("Neue Buchung", "AW: Ihre Infomappe", false)]
    [InlineData("", "Neue Buchung", false)]
    [InlineData(null, "Neue Buchung", false)]
    [InlineData("ab", "Fabrik", false)]              // Stichwörter unter drei Zeichen zählen nicht
    [InlineData("Neue Buchung", null, false)]
    public void Eingang_trifft_die_Stichwoerter_der_Stufe(string? stichwoerter, string? betreff, bool trifft) =>
        Assert.Equal(trifft, VerkaufschancenRegeln.EingangTrifft(stichwoerter, betreff));

    [Fact]
    public void Automatik_der_Stufe_wird_geprueft()
    {
        Assert.Null(VerkaufschancenRegeln.AutomatikPruefen("Neue Buchung", "Nachfassen", "Anruf", 5));
        Assert.Null(VerkaufschancenRegeln.AutomatikPruefen(null, null, null, 0));
        Assert.NotNull(VerkaufschancenRegeln.AutomatikPruefen("ab", null, null, 0));
        Assert.NotNull(VerkaufschancenRegeln.AutomatikPruefen(null, "Nachfassen", null, -1));
        Assert.NotNull(VerkaufschancenRegeln.AutomatikPruefen(null, "Nachfassen", null, 366));
        Assert.NotNull(VerkaufschancenRegeln.AutomatikPruefen(null, new string('x', 201), null, 0));
    }

    [Fact]
    public void Hinweis_wenn_ein_eigenes_Angebot_bestellt_ist()
    {
        Assert.Null(VerkaufschancenRegeln.BestelltHinweisEigen([("Probe 3", null)]));
        var hinweis = VerkaufschancenRegeln.BestelltHinweisEigen([("Probe 3", null), ("Probe 4", new DateTime(2026, 12, 17, 10, 0, 0, DateTimeKind.Utc))]);
        Assert.StartsWith("Angebot Probe 4 ist bestellt", hinweis);
    }
}
