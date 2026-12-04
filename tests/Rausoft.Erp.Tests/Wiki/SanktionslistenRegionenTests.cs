using Rausoft.Erp.Domain.Wiki;

namespace Rausoft.Erp.Tests.Wiki;

/// <summary>
/// Regionen des Sanktionslisten-Katalogs: jedes Land muss wählbar sein, die
/// häufigen stehen in fester Reihenfolge oben, kein Code doppelt.
/// </summary>
public class SanktionslistenRegionenTests
{
    [Fact]
    public void UkraineIstWaehlbarUndBevorzugt()
    {
        Assert.True(SanktionslistenRegionen.IstBekannt("UA"));
        Assert.Equal("Ukraine", SanktionslistenRegionen.Name("UA"));
        Assert.Contains(SanktionslistenRegionen.Alle, r => r.Code == "UA" && r.Bevorzugt);
    }

    [Fact]
    public void JederCodeNurEinmal()
    {
        var doppelt = SanktionslistenRegionen.Alle.GroupBy(r => r.Code).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(doppelt);
    }

    [Fact]
    public void BevorzugteZuerstInFesterReihenfolgeDannAlphabetisch()
    {
        var alle = SanktionslistenRegionen.Alle;
        Assert.Equal(["DE", "EU", "UN", "US"], alle.Take(4).Select(r => r.Code));
        var ersteWeitere = alle.ToList().FindIndex(r => !r.Bevorzugt);
        Assert.Equal(SanktionslistenRegionen.Bevorzugt.Length, ersteWeitere);
        Assert.All(alle.Skip(ersteWeitere), r => Assert.False(r.Bevorzugt));
        // Umlaute sortieren deutsch: Ägypten vor Albanien, Österreich ist bevorzugt und fehlt unten
        var weitere = alle.Skip(ersteWeitere).Select(r => r.Name).ToList();
        Assert.True(weitere.IndexOf("Ägypten") < weitere.IndexOf("Albanien"));
        Assert.DoesNotContain("Österreich", weitere);
        Assert.True(SanktionslistenRegionen.Rang("DE") < SanktionslistenRegionen.Rang("UA"));
        Assert.True(SanktionslistenRegionen.Rang("UA") < SanktionslistenRegionen.Rang("IT"));
    }

    [Fact]
    public void AlleLaenderSindDabei()
    {
        foreach (var code in new[] { "IT", "ES", "RU", "BY", "IR", "KP", "SY", "TR", "IL", "IN", "BR", "ZA", "XK" })
            Assert.True(SanktionslistenRegionen.IstBekannt(code), code);
        Assert.True(SanktionslistenRegionen.Alle.Count > 240);
    }

    [Fact]
    public void UnbekannterCodeBleibtLesbar()
    {
        Assert.False(SanktionslistenRegionen.IstBekannt("ZZ"));
        Assert.False(SanktionslistenRegionen.IstBekannt(null));
        Assert.Equal("ZZ", SanktionslistenRegionen.Name("ZZ"));
        Assert.Equal(int.MaxValue, SanktionslistenRegionen.Rang("ZZ"));
    }
}
