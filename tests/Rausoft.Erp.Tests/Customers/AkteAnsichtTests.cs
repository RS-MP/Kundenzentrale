using Rausoft.Erp.Dtos;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// Ansicht der Kundenakte je Benutzer und Zuordnung der Bereiche in der „Lage“. Was auch
/// gespeichert oder eingesandt wird: Es bleibt eine gültige Ansicht, und kein Block geht verloren.
/// </summary>
public class AkteAnsichtTests
{
    [Fact]
    public void OhneEigeneEinstellungGiltDerStandard()
    {
        var stand = AkteAnsicht.AusText(null);

        Assert.Equal(AkteAnsicht.Links, stand.Links);
        Assert.Equal(AkteAnsicht.Rechts, stand.Rechts);
        Assert.Equal(AkteAnsicht.StandardZu, stand.Zu);
    }

    [Fact]
    public void ReihenfolgeUndZugeklapptesUeberstehenSpeichernUndLesen()
    {
        var stand = AkteAnsicht.Bereinigen(["verlauf", "offen"], ["ansprechpartner", "abo", "vertraege", "stammdaten", "merkmale"], ["abo"]);

        var gelesen = AkteAnsicht.AusText(AkteAnsicht.AlsText(stand));

        Assert.Equal(["verlauf", "offen"], gelesen.Links);
        Assert.Equal("ansprechpartner", gelesen.Rechts[0]);
        Assert.Equal(["abo"], gelesen.Zu);
    }

    [Fact]
    public void UnbekanntesFaelltWegFehlendesKommtAnsEnde()
    {
        var stand = AkteAnsicht.Bereinigen(["verlauf", "verlauf", "<script>"], ["merkmale", "lage"], ["lage", "verlauf"]);

        Assert.Equal(["verlauf", "offen"], stand.Links);
        Assert.Equal(["merkmale", "abo", "vertraege", "ansprechpartner", "stammdaten"], stand.Rechts);
        Assert.Equal(["verlauf"], stand.Zu);
    }

    [Fact]
    public void AllesAufgeklapptBleibtAufgeklappt()
    {
        var stand = AkteAnsicht.AusText(AkteAnsicht.AlsText(AkteAnsicht.Bereinigen(null, null, [])));

        Assert.Empty(stand.Zu);
    }

    [Fact]
    public void KaputterTextFuehrtZumStandard() =>
        Assert.Equal(AkteAnsicht.Rechts, AkteAnsicht.AusText("irgendwas").Rechts);

    private static BereichsAufgabe.Bereichsstand Bereich(string name, params MitarbeiterRolle[] rollen) => new(name, rollen);

    [Fact]
    public void BereichDerBuchhaltungIstDortWoDieRolleSitzt()
    {
        var bereiche = new[]
        {
            Bereich("Vertrieb", MitarbeiterRolle.Vertrieb, MitarbeiterRolle.Vertrieb),
            Bereich("Verwaltung", MitarbeiterRolle.Buchhaltung, MitarbeiterRolle.Buchhaltung | MitarbeiterRolle.Compliance),
            Bereich("Technik", MitarbeiterRolle.Support),
        };

        Assert.Equal("Verwaltung", BereichsAufgabe.Fuer(MitarbeiterRolle.Buchhaltung, bereiche, "Buchhaltung"));
        Assert.Equal("Vertrieb", BereichsAufgabe.Fuer(MitarbeiterRolle.Vertrieb, bereiche, "Vertrieb"));
    }

    [Fact]
    public void BeiGleichstandOderOhneRolleEntscheidetDerName()
    {
        var bereiche = new[]
        {
            Bereich("Geschäftsleitung", MitarbeiterRolle.Admin | MitarbeiterRolle.Buchhaltung),
            Bereich("Buchhaltung", MitarbeiterRolle.Buchhaltung),
            Bereich("Vertrieb"),
        };

        Assert.Equal("Buchhaltung", BereichsAufgabe.Fuer(MitarbeiterRolle.Buchhaltung, bereiche, "Buchhaltung"));
        Assert.Equal("Vertrieb", BereichsAufgabe.Fuer(MitarbeiterRolle.Vertrieb, bereiche, "Vertrieb"));
        Assert.Null(BereichsAufgabe.Fuer(MitarbeiterRolle.Support, bereiche, "Technik"));
    }
}
