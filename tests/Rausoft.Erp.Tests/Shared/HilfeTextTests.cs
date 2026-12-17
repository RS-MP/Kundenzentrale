using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Tests.Shared;

public class HilfeTextTests
{
    private const string Beispiel = """
        # Kundenzentrale — Kurzanleitung

        Stand heute.

        > **Testphase:** Bitte ausprobieren.

        ## Kunden finden

        - Suche nach Firma.

        ## Rechnungslauf (Schattenlauf)

        Text zum Lauf.

        ### Gutschrift und Storno

        Unterabschnitt bleibt im Abschnitt.

        ---

        ## Kunden finden

        Zweiter Abschnitt mit gleichem Namen.
        """;

    [Fact]
    public void Zerlegt_in_Titel_Einleitung_und_Abschnitte()
    {
        var (titel, einleitung, abschnitte) = HilfeText.Zerlegen(Beispiel);

        Assert.Equal("Kundenzentrale — Kurzanleitung", titel);
        Assert.Contains("Stand heute.", einleitung);
        // Zitatzeichen fallen weg, der Hinweis bleibt
        Assert.Contains("**Testphase:** Bitte ausprobieren.", einleitung);
        Assert.DoesNotContain(">", einleitung);

        Assert.Equal(new[] { "Kunden finden", "Rechnungslauf (Schattenlauf)", "Kunden finden" }, abschnitte.Select(a => a.Titel));
        Assert.Equal(new[] { "kunden-finden", "rechnungslauf-schattenlauf", "kunden-finden-2" }, abschnitte.Select(a => a.Anker));
        Assert.Contains("### Gutschrift und Storno", abschnitte[1].Text);
        Assert.DoesNotContain("---", abschnitte[1].Text);
    }

    [Fact]
    public void Umbrochene_Zeilen_fliessen_wieder_zusammen()
    {
        var text = HilfeText.Fliessen(
        [
            "Ein Absatz, der im Editor", "umbrochen ist.", "",
            "- Erster Punkt mit", "  Fortsetzung", "- Zweiter Punkt", "1. Nummeriert", "   weiter", "",
            "### Überschrift", "Text danach", "",
            "| A | B |", "|---|---|", "| 1 | 2 |", "```", "Code", "bleibt", "```",
        ]);
        Assert.Equal(new[]
        {
            "Ein Absatz, der im Editor umbrochen ist.", "",
            "- Erster Punkt mit Fortsetzung", "- Zweiter Punkt", "1. Nummeriert weiter", "",
            "### Überschrift", "Text danach", "",
            "| A | B |", "|---|---|", "| 1 | 2 |", "```", "Code", "bleibt", "```",
        }, text.Split('\n'));
    }

    [Theory]
    [InlineData("Gutschrift und Storno", "gutschrift-und-storno")]
    [InlineData("Abos (zum Durchspielen)", "abos-zum-durchspielen")]
    [InlineData("Vertrauliche Verträge", "vertrauliche-vertraege")]
    [InlineData("A · Angebot und Bestellung (Vertrieb)", "a-angebot-und-bestellung-vertrieb")]
    public void Anker_aus_der_Ueberschrift(string ueberschrift, string anker) => Assert.Equal(anker, HilfeText.Anker(ueberschrift));

    /// <summary>Die „?“-Verweise in den Seitenköpfen zeigen auf Abschnitte, die es in der Anleitung wirklich gibt.</summary>
    [Theory]
    [InlineData("rechnungslauf-schattenlauf")]
    [InlineData("abos-zum-durchspielen")]
    [InlineData("verkaufschancen")]
    [InlineData("tickets-support")]
    [InlineData("zahlungen-buchhaltung")]
    public void Verweise_der_Seiten_treffen_einen_Abschnitt_der_Anleitung(string anker)
    {
        var anleitung = File.ReadAllText(Path.Combine(Projektordner(), "ANLEITUNG-ANWENDER.md"));
        Assert.Contains(HilfeText.Zerlegen(anleitung).Abschnitte, a => a.Anker == anker);
    }

    private static string Projektordner()
    {
        var ordner = new DirectoryInfo(AppContext.BaseDirectory);
        while (ordner is not null && !File.Exists(Path.Combine(ordner.FullName, "Rausoft.Erp.slnx")))
            ordner = ordner.Parent;
        return ordner?.FullName ?? throw new InvalidOperationException("Projektordner nicht gefunden.");
    }
}
