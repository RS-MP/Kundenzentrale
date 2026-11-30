using Rausoft.Erp.Domain.Vorgaenge;

namespace Rausoft.Erp.Tests.Vorgaenge;

/// <summary>
/// Die Sperre am Kunden, solange ein unterschriebener Vertrag fehlt: Der Text muss zuerst sagen,
/// was nicht erlaubt ist, und dann warum — er steht als Hinweis für alle am Kunden. Erfundene Daten.
/// </summary>
public class FreigabesperreTests
{
    private static Freigabesperre Sperre(string? vertrag, params string[] gesperrt) =>
        new(1, 7, "Neue Bestellung S09999", "Unterschriebenen World-Check-Vertrag erfassen", gesperrt, vertrag);

    [Fact]
    public void TextNenntZuerstWasNichtErlaubtIstUndDannDenVertrag()
    {
        var s = Sperre("V-2026-0001", "World-Check-Daten freischalten");

        Assert.Equal("Noch nicht erlaubt: „World-Check-Daten freischalten“ — der unterschriebene Vertrag V-2026-0001 liegt noch nicht vor.", s.Text);
        Assert.Equal("Gesperrt: World-Check-Daten freischalten", s.Kurz);
    }

    [Fact]
    public void OhneZugeordnetenVertragSagtDerTextAuchDas()
    {
        var s = Sperre(null, "World-Check-Daten freischalten");

        Assert.StartsWith("Noch nicht erlaubt: „World-Check-Daten freischalten“", s.Text);
        Assert.Contains("noch kein Vertrag zugeordnet", s.Text);
    }

    [Fact]
    public void MehrereWartendeSchritteStehenAlleImText()
    {
        var s = Sperre("V-2026-0001", "World-Check-Daten freischalten", "Kunden über die Freischaltung informieren");

        Assert.Contains("„World-Check-Daten freischalten“, „Kunden über die Freischaltung informieren“", s.Text);
        Assert.Equal("Gesperrt: World-Check-Daten freischalten +1", s.Kurz);
    }

    [Fact]
    public void WartetNichtsDaraufBleibtDerOffeneSchrittSelbstDerHinweis()
    {
        var s = Sperre("V-2026-0001");

        Assert.StartsWith("Noch offen: „Unterschriebenen World-Check-Vertrag erfassen“", s.Text);
        Assert.Equal("Unterschrift fehlt", s.Kurz);
    }

    [Fact]
    public void AbzeichenFasstMehrereSperrenZusammen()
    {
        Assert.Null(Freigabesperre.Abzeichen([]));
        Assert.Equal("Gesperrt: World-Check-Daten freischalten",
            Freigabesperre.Abzeichen([Sperre("V-2026-0001", "World-Check-Daten freischalten")]));
        Assert.Equal("Gesperrt: World-Check-Daten freischalten · 2 Sperren",
            Freigabesperre.Abzeichen([Sperre("V-2026-0001", "World-Check-Daten freischalten"), Sperre("V-2026-0002")]));
    }
}
