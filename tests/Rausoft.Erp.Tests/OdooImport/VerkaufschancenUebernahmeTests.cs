using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

/// <summary>
/// Einmalige Übernahme der offenen Verkaufschancen aus Odoo (MP 15.12.2026): gelesen werden
/// Stufen, offene Chancen, Verkäufer und geplante Aktivitäten. Alle Daten sind erfunden.
/// </summary>
public class VerkaufschancenUebernahmeTests
{
    private static NachgestelltesOdoo Odoo()
    {
        var odoo = new NachgestelltesOdoo();
        odoo.Neu("res.partner", 100, new() { ["name"] = "Muster GmbH", ["is_company"] = true, ["email"] = "info@muster.example" });
        odoo.Neu("res.partner", 101, new() { ["name"] = "Dana Kontakt", ["parent_id"] = 100, ["email"] = "dana@muster.example", ["phone"] = "0123 456" });
        odoo.Neu("res.partner", 102, new() { ["name"] = "Privatperson ohne Firma" });

        // Offene Chance mit Kontakt einer Firma, Stufe „Angebot“, Verkäuferin Dana Beispiel
        odoo.Neu("crm.lead", 501, new()
        {
            ["name"] = "Infomappe – Muster GmbH", ["type"] = "opportunity", ["partner_id"] = 101, ["stage_id"] = 3, ["user_id"] = 2,
        });
        // In der gewonnenen Stufe: wird nicht übernommen
        odoo.Neu("crm.lead", 502, new() { ["name"] = "Schon gewonnen", ["type"] = "opportunity", ["partner_id"] = 100, ["stage_id"] = 4 });
        // Unqualifizierter Lead: gehört noch nicht in die Pipeline
        odoo.Neu("crm.lead", 503, new() { ["name"] = "Nur ein Lead", ["type"] = "lead", ["partner_name"] = "Irgendwer AG" });
        // Ohne Kontakt in Odoo: Firma und Ansprechpartner stehen nur als Text an der Chance
        odoo.Neu("crm.lead", 504, new()
        {
            ["name"] = "Messekontakt", ["type"] = "opportunity", ["partner_name"] = "Neu & Co. KG", ["contact_name"] = "Mika Neu",
            ["email_from"] = "Mika Neu <mika@neu.example>", ["stage_id"] = 1,
        });
        odoo.Neu("crm.lead", 505, new() { ["name"] = "Privat", ["type"] = "opportunity", ["partner_id"] = 102 });

        odoo.Neu("mail.activity", 9001, new()
        {
            ["res_model"] = "crm.lead", ["res_id"] = 501, ["activity_type_id"] = 16, ["summary"] = "Nachfassen",
            ["date_deadline"] = "2026-12-20", ["user_id"] = 2, ["note"] = "<p>Angebot besprechen</p>",
        });
        // Aktivität an einem anderen Modell: gehört nicht dazu
        odoo.Neu("mail.activity", 9002, new() { ["res_model"] = "res.partner", ["res_id"] = 501, ["activity_type_id"] = 4 });
        return odoo;
    }

    [Fact]
    public async Task Lesen_LiefertStufenChancenUndAktivitaeten()
    {
        var pipeline = await VerkaufschancenUebernahme.LesenAsync(Odoo());

        Assert.Equal(["Testversion/Checkliste", "Infomappe", "Angebot", "Gewonnen"], pipeline.Stufen.Select(s => s.Name));
        Assert.True(pipeline.Stufen.Single(s => s.Name == "Gewonnen").Gewonnen);
        Assert.Equal(5, pipeline.Chancen.Count);

        var chance = pipeline.Chancen.Single(c => c.Id == 501);
        Assert.Equal(100, chance.FirmaOdooId);
        Assert.Equal("Muster GmbH", chance.Firma);
        Assert.Equal("Dana Kontakt", chance.Kontakt);
        Assert.Equal("dana@muster.example", chance.Email);
        Assert.Equal("0123 456", chance.Telefon);
        Assert.Equal(3, chance.StufeId);
        Assert.Equal("Dana Beispiel", pipeline.Benutzer[chance.BenutzerId!.Value].Name);

        var aktivitaet = Assert.Single(pipeline.Aktivitaeten);
        Assert.Equal((9001, 501, "Nachfassen", new DateOnly(2026, 12, 20)),
            (aktivitaet.Id, aktivitaet.LeadId, aktivitaet.Titel, aktivitaet.Faellig!.Value));
        Assert.Equal("Testversion nachfassen", aktivitaet.Art);
    }

    [Fact]
    public async Task Lesen_OhneOdooKontakt_GeltenDieTextfelderDerChance()
    {
        var pipeline = await VerkaufschancenUebernahme.LesenAsync(Odoo());

        var chance = pipeline.Chancen.Single(c => c.Id == 504);
        Assert.Null(chance.FirmaOdooId);
        Assert.Equal("Neu & Co. KG", chance.Firma);
        Assert.Equal("Mika Neu", chance.Kontakt);
        Assert.Equal("mika@neu.example", chance.Email);

        // Eine Privatperson ohne Firma ist keine Firma — der Name steht als Kontakt
        var privat = pipeline.Chancen.Single(c => c.Id == 505);
        Assert.Null(privat.FirmaOdooId);
        Assert.Null(privat.Firma);
        Assert.Equal("Privatperson ohne Firma", privat.Kontakt);
    }

    [Fact]
    public async Task Lesen_SchreibtNichtsNachOdoo()
    {
        var odoo = Odoo();
        await VerkaufschancenUebernahme.LesenAsync(odoo);
        Assert.All(odoo.Aufrufe, a => Assert.True(a.EndsWith(".search_read") || a.EndsWith(".fields_get"), a));
    }

    [Fact]
    public async Task UebernommenWirdNurWasInDerPipelineOffenIst()
    {
        var pipeline = await VerkaufschancenUebernahme.LesenAsync(Odoo());
        var stufen = pipeline.Stufen.ToDictionary(s => s.Id);

        var offene = pipeline.Chancen.Where(c => VerkaufschancenUebernahme.IstOffeneChance(c, stufen)).Select(c => c.Id);
        Assert.Equal([501, 504, 505], offene);
    }

    [Theory]
    [InlineData("won", false)]
    [InlineData("lost", false)]
    [InlineData("pending", true)]
    [InlineData(null, true)]
    public void WonStatusNeuererOdooVersionenEntscheidet(string? wonStatus, bool offen)
    {
        var chance = new OdooChance(1, "x", "opportunity", null, null, null, null, null, 1, null, null, null, wonStatus);
        var stufen = new Dictionary<int, OdooStufe> { [1] = new(1, "Neu", 1, false) };
        Assert.Equal(offen, VerkaufschancenUebernahme.IstOffeneChance(chance, stufen));
    }

    [Fact]
    public void Verkaeufer_UeberAnmeldeAdresseSonstUeberDenNamen()
    {
        List<Mitarbeiter> mitarbeiter =
        [
            new() { Id = 1, Anzeigename = "Dana Beispiel", Email = "d.beispiel@firma.example" },
            new() { Id = 2, Anzeigename = "Mika Muster", Email = "m.muster@firma.example" },
        ];
        Assert.Equal(2, VerkaufschancenUebernahme.MitarbeiterZu(new(6, "Anderer Name", "M.Muster@firma.example"), mitarbeiter)?.Id);
        Assert.Equal(1, VerkaufschancenUebernahme.MitarbeiterZu(new(2, "dana beispiel", null), mitarbeiter)?.Id);
        Assert.Null(VerkaufschancenUebernahme.MitarbeiterZu(new(9, "Unbekannt", "fremd@firma.example"), mitarbeiter));
        Assert.Null(VerkaufschancenUebernahme.MitarbeiterZu(null, mitarbeiter));
    }

    [Fact]
    public void StandardStufenWerdenNurErsetzt_SolangeSieUnberuehrtSind()
    {
        List<VerkaufsStufe> Standard() => VerkaufschancenRegeln.StandardStufen
            .Select((name, i) => new VerkaufsStufe { Id = i + 1, Name = name, Reihenfolge = i + 1 }).ToList();

        Assert.True(VerkaufschancenUebernahme.NurUnberuehrteStandardStufen(Standard(), chancenVorhanden: false));
        // Es gibt schon Chancen: die Stufen bleiben, die aus Odoo kommen dazu
        Assert.False(VerkaufschancenUebernahme.NurUnberuehrteStandardStufen(Standard(), chancenVorhanden: true));

        var umbenannt = Standard();
        umbenannt[1].Name = "Erstgespräch";
        Assert.False(VerkaufschancenUebernahme.NurUnberuehrteStandardStufen(umbenannt, chancenVorhanden: false));

        var ausOdoo = Standard();
        ausOdoo[0].OdooId = 1;
        Assert.False(VerkaufschancenUebernahme.NurUnberuehrteStandardStufen(ausOdoo, chancenVorhanden: false));
        Assert.False(VerkaufschancenUebernahme.NurUnberuehrteStandardStufen([], chancenVorhanden: false));
    }

    [Fact]
    public void Titel_NameDerChanceSonstFirmaOderKontakt()
    {
        OdooChance Chance(string? name, string? firma, string? kontakt) =>
            new(1, name, "opportunity", null, firma, kontakt, null, null, null, null, null, null, null);

        Assert.Equal("Infomappe – Muster GmbH", VerkaufschancenUebernahme.Titel(Chance("Infomappe – Muster GmbH", "Muster GmbH", null)));
        Assert.Equal("Muster GmbH", VerkaufschancenUebernahme.Titel(Chance(null, "Muster GmbH", "Dana")));
        Assert.Equal(300, VerkaufschancenUebernahme.Titel(Chance(new string('x', 500), null, null)).Length);
    }
}
