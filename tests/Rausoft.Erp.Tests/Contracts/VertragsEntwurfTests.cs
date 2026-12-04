using Rausoft.Erp.Domain.Contracts;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Contracts;

/// <summary>
/// Entwurf neu erzeugen und verwerfen (MP 03.12.2026). Entscheidend ist, was NICHT gehen darf:
/// Ein unterschriebener oder aktiver Vertrag ist ein Beleg und bleibt, und aus dem Kunden Archiv
/// registrierte Dateien wandern nie nach „Verworfen“. Erfundene Daten.
/// </summary>
public class VertragsEntwurfTests
{
    private static VertragsEntwurf.Lage Lage(
        VertragsStatus status = VertragsStatus.Entwurf, bool unterschrieben = false, int ausVorlage = 2, int gesamt = 2,
        bool ersteller = true, bool admin = false) =>
        new(status, unterschrieben, ausVorlage, gesamt, ersteller, admin);

    [Fact]
    public void EinFrischerEntwurfLaesstSichNeuErzeugenUndVerwerfen()
    {
        Assert.Null(VertragsEntwurf.NeuErzeugenSperre(Lage()));
        Assert.Null(VertragsEntwurf.VerwerfenSperre(Lage()));
    }

    [Theory]
    [InlineData(VertragsStatus.Aktiv, "aktiv")]
    [InlineData(VertragsStatus.Gekuendigt, "gekündigt")]
    [InlineData(VertragsStatus.Beendet, "beendet")]
    public void NurEinEntwurfIstNochFormbar(VertragsStatus status, string wort)
    {
        Assert.Contains(wort, VertragsEntwurf.NeuErzeugenSperre(Lage(status)));
        Assert.Contains(wort, VertragsEntwurf.VerwerfenSperre(Lage(status, admin: true)));
    }

    [Fact]
    public void MitUnterschriftIstSchlussAuchFuerAdmins()
    {
        var lage = Lage(unterschrieben: true, admin: true);
        Assert.Contains("Unterschrift", VertragsEntwurf.NeuErzeugenSperre(lage));
        Assert.Contains("Unterschrift", VertragsEntwurf.VerwerfenSperre(lage));
    }

    [Fact]
    public void OhneDokumentAusVorlageGibtEsNichtsNeuZuErzeugen() =>
        Assert.NotNull(VertragsEntwurf.NeuErzeugenSperre(Lage(ausVorlage: 0, gesamt: 1)));

    [Fact]
    public void NeuErzeugenDarfJederAuchWerDenEntwurfNichtErstelltHat() =>
        Assert.Null(VertragsEntwurf.NeuErzeugenSperre(Lage(ersteller: false)));

    [Fact]
    public void VerwerfenDarfNurErstellerOderAdmin()
    {
        Assert.NotNull(VertragsEntwurf.VerwerfenSperre(Lage(ersteller: false)));
        Assert.Null(VertragsEntwurf.VerwerfenSperre(Lage(ersteller: false, admin: true)));
    }

    /// <summary>Liegt eine von Hand registrierte Datei in der Akte, bleibt nur das Löschen durch den Admin.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(0, 1)]
    [InlineData(0, 0)]
    public void GemischteOderLeereAktenWerdenNichtVerworfen(int ausVorlage, int gesamt) =>
        Assert.Contains("vollständig aus Vorlagen", VertragsEntwurf.VerwerfenSperre(Lage(ausVorlage: ausVorlage, gesamt: gesamt, admin: true)));

    [Fact]
    public void VerworfeneDateiWandertInDenUnterordnerMitDerNummerVorn() =>
        Assert.Equal(
            Path.Combine("X:", "Ablage", "Erzeugt", "Verworfen", "V01224_Lizenzvertrag Muster GmbH.pdf"),
            VertragsEntwurf.VerworfenPfad(Path.Combine("X:", "Ablage", "Erzeugt", "Lizenzvertrag Muster GmbH.pdf"), "V01224"));

    /// <summary>Ein unverändertes PDF noch einmal abzulegen, ergäbe nur dieselbe Datei doppelt in der Akte.</summary>
    [Theory]
    [InlineData(true, 21, 21, true)]    // AVV als fertiges PDF, Vorlage unverändert
    [InlineData(true, 21, 22, false)]   // die Vorlage hat einen neuen Stand: neue Fassung
    [InlineData(false, 11, 11, false)]  // Word-Vorlage: immer neu füllen — dafür ist „Neu erzeugen“ da
    public void NurEinUnveraendertesPdfBleibtBeimNeuErzeugenWieEsIst(bool istPdf, int bisher, int gueltig, bool bleibt) =>
        Assert.Equal(bleibt, VertragsEntwurf.BleibtWieEsIst(istPdf, bisher, gueltig));

    // --- Welche Dokumente an einer Mail hingen ------------------------------------------------

    [Fact]
    public void DokumentIdsStehenMitTrennernAnBeidenEnden() =>
        Assert.Equal(";12;13;", Ausgangsmail.DokumentIdsText([12, 13, 12, 0, -4]));

    /// <summary>Die Trenner an beiden Enden verhindern, dass „;1;“ in „;12;13;“ gefunden wird.</summary>
    [Fact]
    public void EineKurzeIdTrifftKeineLaengere() =>
        Assert.DoesNotContain(";1;", Ausgangsmail.DokumentIdsText([12, 13])!);

    [Fact]
    public void OhneDokumenteWirdNichtsGespeichert()
    {
        Assert.Null(Ausgangsmail.DokumentIdsText(null));
        Assert.Null(Ausgangsmail.DokumentIdsText([]));
    }

    [Fact]
    public void DieSpeicherformPasstImmerInDieSpalte() =>
        Assert.True(Ausgangsmail.DokumentIdsText(Enumerable.Range(99_999_000, 100))!.Length <= 400);
}
