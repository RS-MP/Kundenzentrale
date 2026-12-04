using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Tests.Contracts;

/// <summary>
/// „Das bekommt der Kunde“ (MP 03.12.2026): Lizenzvertrag, AVV und World-Check-Datenvertrag mit
/// einem Klick — den Datenvertrag nur, wenn World-Check im Angebot steht. Entscheidend ist, was
/// NICHT passieren darf: Ein Kunde ohne World-Check bekommt den Datenvertrag nicht vorgeschlagen.
/// Erfundene Daten.
/// </summary>
public class VertragsPaketTests
{
    private static readonly DateOnly Tag = new(2026, 12, 3);

    private static readonly List<VorlageAuswahl> Vorlagen =
    [
        new(11, "Lizenzbedingungen", 3, "LV", Tag, VorlageId: 1, Regel: VertragsPaket.Immer),
        new(21, "AVV", 1, "AVV", Tag, VorlageId: 2, Regel: VertragsPaket.AnlageZu, AnlageZuVorlageId: 1, IstPdf: true),
        new(31, "Datenvertrag World-Check", 2, "SV", Tag, VorlageId: 3, Regel: VertragsPaket.BeiProdukt, ProduktStichwort: "World-Check"),
        new(41, "NDA", 1, "NDA", Tag, VorlageId: 4),
    ];

    [Fact]
    public void OhneWorldCheckImAngebotGibtEsNurLizenzvertragUndAvv() =>
        Assert.Equal([11, 21], VertragsPaket.Vorbelegt(Vorlagen, ["ID.prove SaaS", "Wartungsvertrag"]).Order());

    [Theory]
    [InlineData("World-Check-Anbindung")]
    [InlineData("ID.prove WorldCheck One (10.000 Prüfungen)")]
    [InlineData("world check daten")]
    public void MitWorldCheckImAngebotKommtDerDatenvertragDazu(string produkt) =>
        Assert.Equal([11, 21, 31], VertragsPaket.Vorbelegt(Vorlagen, ["ID.prove SaaS", produkt]).Order());

    [Fact]
    public void OhneAngebotBleibtEsBeimImmerUndSeinerAnlage() =>
        Assert.Equal([11, 21], VertragsPaket.Vorbelegt(Vorlagen, []).Order());

    [Fact]
    public void EineAnlageFolgtNurIhremVertrag()
    {
        // Der AVV hängt am Datenvertrag statt am Lizenzvertrag: ohne World-Check kein AVV
        var vorlagen = Vorlagen.Select(v => v.VorlageId == 2 ? v with { AnlageZuVorlageId = 3 } : v).ToList();

        Assert.Equal([11], VertragsPaket.Vorbelegt(vorlagen, ["ID.prove SaaS"]).Order());
        Assert.Equal([11, 21, 31], VertragsPaket.Vorbelegt(vorlagen, ["World-Check"]).Order());
    }

    [Fact]
    public void MehrereStichwoerterUndZuKurzeWerdenRichtigGelesen()
    {
        Assert.Equal(["World-Check", "Refinitiv"], VertragsPaket.Stichwoerter(" World-Check ; Refinitiv;; a "));
        Assert.Equal("Refinitiv Datenpaket", VertragsPaket.TrefferProdukt("World-Check; Refinitiv", ["SaaS", "Refinitiv Datenpaket"]));
        // Ohne brauchbares Stichwort passt nichts — sonst bekäme jeder Kunde den Vertrag
        Assert.Null(VertragsPaket.TrefferProdukt("", ["World-Check"]));
        Assert.Null(VertragsPaket.TrefferProdukt("-", ["World-Check"]));
    }

    [Fact]
    public void DerGrundStehtAnDerZeile()
    {
        Assert.Equal("gehört immer dazu", VertragsPaket.Grund(Vorlagen[0], Vorlagen, []));
        Assert.Equal("Anlage zu „Lizenzbedingungen“", VertragsPaket.Grund(Vorlagen[1], Vorlagen, []));
        Assert.Equal("im Angebot: World-Check-Anbindung", VertragsPaket.Grund(Vorlagen[2], Vorlagen, ["World-Check-Anbindung"]));
        Assert.Equal("nicht im Angebot (World-Check)", VertragsPaket.Grund(Vorlagen[2], Vorlagen, ["ID.prove SaaS"]));
        Assert.Equal("", VertragsPaket.Grund(Vorlagen[3], Vorlagen, []));
    }

    /// <summary>
    /// In der Ablage heißen die Dateien nach der Kundennummer — an der Mail muss der Kunde
    /// Lizenzvertrag, AVV und Datenvertrag am Namen unterscheiden können.
    /// </summary>
    [Theory]
    [InlineData("AVV", "25774-1.pdf", "AVV.pdf")]
    [InlineData("LV ID.prove_Lizenzbedingungen_V1.6_DE", "25774.pdf", "LV ID.prove_Lizenzbedingungen_V1.6_DE.pdf")]
    [InlineData("Datenvertrag: World-Check / Daten?", "25774-2.pdf", "Datenvertrag World-Check  Daten.pdf")]
    [InlineData("Angebot.pdf", "x.pdf", "Angebot.pdf")]
    [InlineData("  ", "25774.pdf", "25774.pdf")]
    [InlineData(null, "25774.pdf", "25774.pdf")]
    public void AnhaengeHeissenWieIhrDokument(string? titel, string dateiname, string erwartet) =>
        Assert.Equal(erwartet, MailAnhangName.Fuer(titel, dateiname));

    [Fact]
    public void GleicheNamenInEinerMailBekommenEineNummer() =>
        Assert.Equal(["AVV.pdf", "Vertrag.pdf", "AVV (2).pdf", "avv (3).pdf"],
            MailAnhangName.Eindeutig(["AVV.pdf", "Vertrag.pdf", "AVV.pdf", "avv.pdf"]));
}
