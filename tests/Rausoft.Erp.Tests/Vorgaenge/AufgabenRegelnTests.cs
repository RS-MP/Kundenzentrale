using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Vorgaenge;

/// <summary>
/// Auftrag und Bearbeitung sind getrennt (Entscheidung 04.12.2026): Den Auftrag ändert und löscht
/// nur, wer ihn angelegt hat (oder ein Admin); der Zuständige erledigt, verschiebt, gibt weiter
/// oder zurück; Kollegen desselben Bereichs müssen erst übernehmen; alle anderen schreiben nur Notizen.
/// </summary>
public class AufgabenRegelnTests
{
    private const int Ersteller = 5, Zustaendiger = 7, Kollege = 8, Fremder = 9, Technik = 1, Vertrieb = 2;

    /// <summary>Von 5 angelegt, liegt bei 7 (Bereich Technik).</summary>
    private static readonly AufgabenLage Vergeben = new(null, null, Ersteller, Zustaendiger, null, Technik);
    /// <summary>Von 5 angelegt, unbesetzt im Pool Technik.</summary>
    private static readonly AufgabenLage ImPool = new(null, null, Ersteller, null, Technik, null);

    private static AufgabenBetrachter Wer(int? id, int? bereich = null, bool admin = false) => new(id, bereich, admin);

    [Fact]
    public void AuftragAendertNurErstellerOderAdmin()
    {
        Assert.True(AufgabenRegeln.DarfAuftragAendern(Vergeben, Wer(Ersteller, Vertrieb)));
        Assert.True(AufgabenRegeln.DarfAuftragAendern(Vergeben, Wer(Fremder, Vertrieb, admin: true)));
        Assert.False(AufgabenRegeln.DarfAuftragAendern(Vergeben, Wer(Zustaendiger, Technik)));
        Assert.False(AufgabenRegeln.DarfAuftragAendern(Vergeben, Wer(Kollege, Technik)));
        Assert.False(AufgabenRegeln.DarfAuftragAendern(Vergeben, Wer(null)));
    }

    [Fact]
    public void LoeschenNurErstellerOderAdmin_ZustaendigerGibtZurueck()
    {
        Assert.True(AufgabenRegeln.DarfLoeschen(Vergeben, Wer(Ersteller, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfLoeschen(Vergeben, Wer(Zustaendiger, Technik)));
        Assert.True(AufgabenRegeln.DarfZurueckgeben(Vergeben, Wer(Zustaendiger, Technik)));
        Assert.False(AufgabenRegeln.DarfZurueckgeben(Vergeben, Wer(Ersteller, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfZurueckgeben(Vergeben, Wer(Kollege, Technik)));
        // Liegt sie schon beim Ersteller, gibt es nichts zurückzugeben
        Assert.False(AufgabenRegeln.DarfZurueckgeben(Vergeben with { ZustaendigId = Ersteller }, Wer(Ersteller, Vertrieb)));
    }

    [Fact]
    public void TerminUndWeitergabe_ErstellerUndZustaendiger()
    {
        Assert.True(AufgabenRegeln.DarfSteuern(Vergeben, Wer(Ersteller, Vertrieb)));
        Assert.True(AufgabenRegeln.DarfSteuern(Vergeben, Wer(Zustaendiger, Technik)));
        Assert.False(AufgabenRegeln.DarfSteuern(Vergeben, Wer(Kollege, Technik)));
        Assert.False(AufgabenRegeln.DarfSteuern(Vergeben, Wer(Fremder, Vertrieb)));
    }

    [Fact]
    public void ErledigenNichtDurchDritte_VertretungUebernimmtErst()
    {
        Assert.True(AufgabenRegeln.DarfErledigen(Vergeben, Wer(Zustaendiger, Technik)));
        Assert.True(AufgabenRegeln.DarfErledigen(Vergeben, Wer(Ersteller, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfErledigen(Vergeben, Wer(Kollege, Technik)));
        Assert.True(AufgabenRegeln.DarfUebernehmen(Vergeben, Wer(Kollege, Technik)));
        Assert.False(AufgabenRegeln.DarfUebernehmen(Vergeben, Wer(Fremder, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfUebernehmen(Vergeben, Wer(Zustaendiger, Technik))); // liegt schon bei ihm
        Assert.True(AufgabenRegeln.DarfUebernehmen(Vergeben, Wer(Ersteller, Vertrieb)));    // holt sie zurück
        Assert.True(AufgabenRegeln.DarfUebernehmen(Vergeben, Wer(Fremder, Vertrieb, admin: true)));
    }

    [Fact]
    public void Pool_JederAusDemBereichIstZustaendig()
    {
        Assert.True(AufgabenRegeln.DarfErledigen(ImPool, Wer(Kollege, Technik)));
        Assert.True(AufgabenRegeln.DarfUebernehmen(ImPool, Wer(Kollege, Technik)));
        Assert.True(AufgabenRegeln.DarfSteuern(ImPool, Wer(Kollege, Technik)));
        Assert.False(AufgabenRegeln.DarfErledigen(ImPool, Wer(Fremder, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfUebernehmen(ImPool, Wer(Fremder, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfUebernehmen(ImPool, Wer(Fremder, null)));
        Assert.False(AufgabenRegeln.DarfAuftragAendern(ImPool, Wer(Kollege, Technik)));
    }

    [Fact]
    public void NotizDarfJeder()
    {
        Assert.True(AufgabenRegeln.DarfNotiz(Vergeben, Wer(Fremder, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfNotiz(Vergeben, Wer(null)));
    }

    [Fact]
    public void AutomatischeAufgabeOhneErsteller_GehoertDemZustaendigen()
    {
        var nachfassen = new AufgabenLage(null, null, null, Zustaendiger, null, Vertrieb);
        Assert.True(AufgabenRegeln.DarfAuftragAendern(nachfassen, Wer(Zustaendiger, Vertrieb)));
        Assert.True(AufgabenRegeln.DarfLoeschen(nachfassen, Wer(Zustaendiger, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfZurueckgeben(nachfassen, Wer(Zustaendiger, Vertrieb)));
        Assert.False(AufgabenRegeln.DarfLoeschen(nachfassen, Wer(Fremder, Vertrieb)));
    }

    [Fact]
    public void OdooAufgabe_NichtAenderbar_AberVonJedemErledigbar()
    {
        var odoo = new AufgabenLage(null, 4711, null, Zustaendiger, null, Technik);
        var admin = Wer(Fremder, Vertrieb, admin: true);
        Assert.False(AufgabenRegeln.DarfAuftragAendern(odoo, admin));
        Assert.False(AufgabenRegeln.DarfSteuern(odoo, Wer(Zustaendiger, Technik)));
        Assert.False(AufgabenRegeln.DarfLoeschen(odoo, admin));
        Assert.False(AufgabenRegeln.DarfNotiz(odoo, admin));
        Assert.True(AufgabenRegeln.DarfErledigen(odoo, Wer(Fremder, Vertrieb)));
        Assert.True(AufgabenRegeln.DarfUebernehmen(odoo, Wer(Fremder, Vertrieb)));
    }

    [Fact]
    public void Vorgangsschritt_LaeuftUeberDenVorgang()
    {
        var schritt = new AufgabenLage(12, null, Ersteller, Zustaendiger, null, Technik);
        var admin = Wer(Ersteller, Technik, admin: true);
        Assert.False(AufgabenRegeln.DarfAuftragAendern(schritt, admin));
        Assert.False(AufgabenRegeln.DarfErledigen(schritt, admin));
        Assert.False(AufgabenRegeln.DarfUebernehmen(schritt, admin));
        Assert.False(AufgabenRegeln.DarfLoeschen(schritt, admin));
    }
}
