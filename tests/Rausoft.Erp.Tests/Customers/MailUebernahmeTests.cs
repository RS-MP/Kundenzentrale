using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Customers;

/// <summary>
/// Regeln für die Übernahme einer Outlook-Mail in den Verlauf. Alle Adressen sind erfunden.
/// </summary>
public class MailUebernahmeTests
{
    private static readonly string[] Eigene = ["firma.example"];

    [Theory]
    [InlineData(" <abc123@mail.kunde.example> ", "abc123@mail.kunde.example")]
    [InlineData("abc123@mail.kunde.example", "abc123@mail.kunde.example")]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    [InlineData("mit\u0007steuerzeichen", null)]
    public void KennungOhneKlammernOderGarNicht(string? roh, string? erwartet) =>
        Assert.Equal(erwartet, MailUebernahme.Kennung(roh));

    [Fact]
    public void ZuLangeKennungZaehltNicht() =>
        Assert.Null(MailUebernahme.Kennung(new string('a', MailUebernahme.MaxKennung + 1)));

    [Theory]
    [InlineData("kollege@firma.example", AktivitaetsRichtung.Ausgehend)]
    [InlineData("Kollege@FIRMA.example", AktivitaetsRichtung.Ausgehend)]
    [InlineData("erika@kunde.example", AktivitaetsRichtung.Eingehend)]
    [InlineData("unsinn", AktivitaetsRichtung.Eingehend)]
    [InlineData(null, AktivitaetsRichtung.Eingehend)]
    public void EigeneAdresseAlsAbsenderIstEineGesendeteMail(string? absender, AktivitaetsRichtung erwartet) =>
        Assert.Equal(erwartet, MailUebernahme.Richtung(absender, Eigene));

    [Theory]
    [InlineData("AW: Angebot", "AW: Angebot")]
    [InlineData("  Zeile\r\nzwei  ", "Zeile zwei")]
    [InlineData("", "(ohne Betreff)")]
    [InlineData(null, "(ohne Betreff)")]
    public void BetreffEinzeiligUndNieLeer(string? roh, string erwartet) =>
        Assert.Equal(erwartet, MailUebernahme.Betreff(roh));

    [Fact]
    public void BetreffWirdAufDieSpaltenlaengeGekuerzt() =>
        Assert.Equal(300, MailUebernahme.Betreff(new string('x', 500)).Length);

    [Theory]
    [InlineData("Erika Beispiel", "Erika@Kunde.Example", "Erika Beispiel <erika@kunde.example>")]
    [InlineData("", "erika@kunde.example", "erika@kunde.example")]
    [InlineData("erika@kunde.example", "erika@kunde.example", "erika@kunde.example")]
    [InlineData("Böse <script>", "erika@kunde.example", "Böse script <erika@kunde.example>")]
    [InlineData("Nur Name", "kaputt", "Nur Name")]
    [InlineData("", "", null)]
    public void AbsenderMitNameUndAdresse(string name, string adresse, string? erwartet) =>
        Assert.Equal(erwartet, MailUebernahme.AbsenderText(name, adresse));

    [Fact]
    public void EmpfaengerOhneDoppelteUndOhneUnsinn()
    {
        Assert.Equal("a@kunde.example; b@kunde.example; Cc: c@kunde.example",
            MailUebernahme.EmpfaengerText(["A@kunde.example", "b@kunde.example", "a@kunde.example", "unsinn"], ["c@kunde.example", "b@kunde.example"]));
        Assert.Equal("Cc: c@kunde.example", MailUebernahme.EmpfaengerText([], ["c@kunde.example"]));
        Assert.Null(MailUebernahme.EmpfaengerText(null, ["unsinn"]));
    }

    [Fact]
    public void TextWirdAufgeraeumtAberNichtVeraendert()
    {
        var text = MailUebernahme.Text("\r\n\r\nGuten Tag,\r\n\r\n\r\n\r\n\r\n\r\nviele Grüße\u0000\u0007\r\n  ");

        Assert.Equal("Guten Tag,\n\n\nviele Grüße", text);
        Assert.Equal("", MailUebernahme.Text(null));
    }

    [Fact]
    public void SehrLangerTextWirdGekuerztUndSagtDas()
    {
        var text = MailUebernahme.Text(new string('x', MailUebernahme.MaxTextZeichen + 50));

        Assert.StartsWith(new string('x', MailUebernahme.MaxTextZeichen), text);
        Assert.EndsWith("[… Text gekürzt — die Mail war länger]", text);
    }

    [Theory]
    [InlineData("Angebot 4711.pdf", "Angebot 4711.pdf")]
    [InlineData(@"..\..\Windows\boese.exe", "boese.exe")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData(@"C:\Temp\a<b>c:d|e?.txt", "a_b_c_d_e_.txt")]
    [InlineData("..", "anhang")]
    [InlineData("", "anhang")]
    [InlineData(null, "anhang")]
    [InlineData("CON.txt", "_CON.txt")]
    [InlineData("nul", "_nul")]
    [InlineData("zeile\r\numbruch.pdf", "zeile__umbruch.pdf")]
    public void DateinamenVerlierenPfadUndVerboteneZeichen(string? roh, string erwartet) =>
        Assert.Equal(erwartet, MailUebernahme.SichererDateiname(roh));

    [Fact]
    public void LangerDateinameBehaeltSeineEndung()
    {
        var name = MailUebernahme.SichererDateiname(new string('a', 300) + ".pdf");

        Assert.Equal(120, name.Length);
        Assert.EndsWith(".pdf", name);
    }

    [Fact]
    public void AblagepfadBleibtUnterDemKundenordner()
    {
        var pfad = MailUebernahme.RelativerPfad("25757", new DateTime(2026, 12, 4, 15, 32, 0), "a1b2c3d4", @"..\..\boese.exe");

        Assert.Equal(Path.Combine("25757", "Outlook", "20261204-1532_a1b2c3d4_boese.exe"), pfad);
        // Auch eine unsinnige Kundennummer führt nicht aus dem Ordner heraus
        Assert.DoesNotContain("..", MailUebernahme.RelativerPfad(@"..\..", DateTime.UnixEpoch, "x", "a.pdf"));
    }

    [Fact]
    public void AnhaengeHabenGrenzen()
    {
        Assert.Null(MailUebernahme.AnhaengeFehler([]));
        Assert.Null(MailUebernahme.AnhaengeFehler([MailUebernahme.MaxAnhangBytes, 1000]));
        Assert.Contains("größer als 15 MB", MailUebernahme.AnhaengeFehler([MailUebernahme.MaxAnhangBytes + 1]));
        Assert.Contains("zusammen größer als 18 MB", MailUebernahme.AnhaengeFehler([10 * 1024 * 1024, 9 * 1024 * 1024]));
        Assert.Contains("Zu viele", MailUebernahme.AnhaengeFehler(Enumerable.Repeat(1L, MailUebernahme.MaxAnhaenge + 1).ToList()));
    }

    [Fact]
    public void AusgelasseneAnhaengeStehenAlsHinweisImEintrag()
    {
        Assert.Null(MailUebernahme.AusgelassenText(null));
        Assert.Null(MailUebernahme.AusgelassenText(["", "  "]));
        Assert.Equal("Nicht übernommene Anhänge (liegen nur in Outlook): Video.mp4, zwei zeilen.pdf",
            MailUebernahme.AusgelassenText(["Video.mp4", "zwei\nzeilen.pdf"]));
    }

    [Fact]
    public void SchwedischerOutlookKopfBeginntDasZitat()
    {
        var text = "I scheduled at 10.\n\nDaniel\nFrån: Erika Beispiel <erika@firma.example>\nSkickat: den 4 december 2026 16:23\nTill: Daniel <daniel@kunde.example>\nÄmne: AW: Manual\nHi Daniel,";

        Assert.Equal(text.IndexOf("Från:", StringComparison.Ordinal), MailZitat.Beginn(text));
    }

    [Fact]
    public void ZeitpunktDerMailZaehltAusserErIstUnsinn()
    {
        var jetzt = new DateTime(2026, 12, 4, 14, 0, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc),
            MailUebernahme.Zeitpunkt(new DateTimeOffset(2026, 12, 1, 9, 30, 0, TimeSpan.FromHours(1)), jetzt));
        Assert.Equal(jetzt, MailUebernahme.Zeitpunkt(null, jetzt));
        Assert.Equal(jetzt, MailUebernahme.Zeitpunkt(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), jetzt));
        Assert.Equal(jetzt, MailUebernahme.Zeitpunkt(new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero), jetzt));
    }
}
