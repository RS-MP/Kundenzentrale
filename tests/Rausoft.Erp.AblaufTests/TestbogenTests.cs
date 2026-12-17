using System.Net;
using System.Net.Http.Json;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.AblaufTests;

/// <summary>
/// Das Testdrehbuch als Formular, über die Schnittstelle: Schritt abhaken, Problem mit Bemerkung und
/// Bildschirmfoto melden, als Admin auswerten und abhaken — und dass eine neue Meldung des
/// Mitarbeiters die Rückmeldung wieder öffnet.
/// </summary>
[Collection(AblaufSammlung.Name)]
public class TestbogenTests(Testumgebung t)
{
    /// <summary>Kopf einer PNG-Datei — geprüft wird die Bildart am Anfang des Inhalts.</summary>
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 73, 72, 68, 82];

    [Fact]
    public async Task Schritt_melden_Bild_anhaengen_auswerten_und_erledigen()
    {
        // --- Das Drehbuch kommt mit der Anwendung und ist als Formular lesbar ---
        var hilfe = await t.HoleAsync<HilfeInhalt>("api/hilfe/testdrehbuch");
        var drehbuch = Drehbuch.Lesen(hilfe.Markdown);
        Assert.Contains(drehbuch.AlleSchritte, s => s.Nr == "S3");

        // --- Abhaken und Problem melden ---
        var kundeId = await t.KundeAnlegenAsync("Testbogen Beispiel GmbH");
        var gewaehlt = await t.SendeAsync<TestbogenKundeGesetzt>(HttpMethod.Put, "api/testbogen/kunde", new TestbogenKundeSetzen(kundeId));
        Assert.StartsWith("Testbogen Beispiel GmbH (9", gewaehlt.Testkunde);
        Assert.Empty(gewaehlt.TestkundeAuchBei);
        await t.AbgelehntAsync(HttpMethod.Put, "api/testbogen/kunde", new TestbogenKundeSetzen(-1));
        Assert.Null((await t.HoleAsync<TestbogenDto>("api/testbogen")).EinleitungGelesenAm);
        await t.SendeAsync(HttpMethod.Post, "api/testbogen/einleitung-gelesen");
        await t.SendeAsync(HttpMethod.Put, "api/testbogen/schritte/S1", new TestbogenSchrittSetzen(TestbogenStand.Passt, null));
        var s3 = await t.SendeAsync<TestbogenEintragDto>(HttpMethod.Put, "api/testbogen/schritte/S3",
            new TestbogenSchrittSetzen(TestbogenStand.Problem, "Die Signatur kommt ohne Logo an."));
        Assert.Equal(TestbogenStand.Problem, s3.Status);

        // Einen Schritt, den es im Drehbuch nicht gibt, nimmt der Bogen nicht an
        var unbekannt = await t.Api.PutAsJsonAsync("api/testbogen/schritte/Z99", new TestbogenSchrittSetzen(TestbogenStand.Passt, null));
        Assert.Equal(HttpStatusCode.NotFound, unbekannt.StatusCode);
        await t.AbgelehntAsync(HttpMethod.Put, "api/testbogen/schritte/S2", new TestbogenSchrittSetzen("fertig", null));

        // --- Bildschirmfoto: nur echte Bilder ---
        var mitBild = await t.SendeAsync<TestbogenEintragDto>(HttpMethod.Post, "api/testbogen/schritte/S3/bilder",
            new TestbogenBildNeu(@"..\..\signatur.exe", Convert.ToBase64String(Png)));
        var bild = Assert.Single(mitBild.Bilder);
        Assert.Equal("signatur.png", bild.Dateiname);
        var keinBild = await t.AbgelehntAsync(HttpMethod.Post, "api/testbogen/schritte/S3/bilder",
            new TestbogenBildNeu("seite.png", Convert.ToBase64String("<html><script>alert(1)</script>"u8.ToArray())));
        Assert.Contains("Nur Bilder", keinBild);
        var inhalt = await t.HoleAsync<TestbogenBildInhalt>($"api/testbogen/bilder/{bild.Id}");
        Assert.Equal("image/png", inhalt.Inhaltstyp);
        Assert.Equal(Png, Convert.FromBase64String(inhalt.InhaltBase64));

        // --- Der Bogen merkt sich alles ---
        var bogen = await t.HoleAsync<TestbogenDto>("api/testbogen");
        Assert.Equal(kundeId, bogen.TestkundeId);
        Assert.StartsWith("Testbogen Beispiel GmbH", bogen.Testkunde);
        Assert.NotNull(bogen.EinleitungGelesenAm);
        Assert.Equal(2, bogen.Eintraege.Count);
        Assert.True(bogen.DarfAuswerten);
        Assert.Equal(1, bogen.OffeneRueckmeldungen);

        // --- Auswertung: nur was eine Rückmeldung ist (S1 „passt“ ohne Bemerkung gehört nicht dazu) ---
        var auswertung = await t.HoleAsync<TestbogenAuswertung>("api/testbogen/rueckmeldungen");
        var meldung = Assert.Single(auswertung.Rueckmeldungen);
        Assert.Equal("S3", meldung.Schritt);
        Assert.Equal("Die Signatur kommt ohne Logo an.", meldung.Bemerkung);
        Assert.Single(meldung.Bilder);
        var fortschritt = Assert.Single(auswertung.Fortschritt);
        Assert.Equal((1, 1), (fortschritt.Passt, fortschritt.Probleme));

        await t.SendeAsync(HttpMethod.Put, $"api/testbogen/rueckmeldungen/{meldung.Id}", new TestbogenErledigen(true, "Logo muss per Internetadresse eingebunden sein."));
        bogen = await t.HoleAsync<TestbogenDto>("api/testbogen");
        Assert.Equal(0, bogen.OffeneRueckmeldungen);
        var erledigt = bogen.Eintraege.Single(e => e.Schritt == "S3");
        Assert.NotNull(erledigt.ErledigtAm);
        Assert.Equal("Logo muss per Internetadresse eingebunden sein.", erledigt.Antwort);

        // --- Meldet sich der Mitarbeiter erneut, ist die Rückmeldung wieder offen; die Antwort bleibt stehen ---
        await t.SendeAsync(HttpMethod.Put, "api/testbogen/schritte/S3",
            new TestbogenSchrittSetzen(TestbogenStand.Problem, "Auch mit Internetadresse fehlt das Logo."));
        bogen = await t.HoleAsync<TestbogenDto>("api/testbogen");
        Assert.Equal(1, bogen.OffeneRueckmeldungen);
        Assert.Null(bogen.Eintraege.Single(e => e.Schritt == "S3").ErledigtAm);
        Assert.NotNull(bogen.Eintraege.Single(e => e.Schritt == "S3").Antwort);

        // --- Bild wieder entfernen ---
        await t.SendeAsync(HttpMethod.Delete, $"api/testbogen/bilder/{bild.Id}");
        Assert.Equal(HttpStatusCode.NotFound, (await t.Api.GetAsync($"api/testbogen/bilder/{bild.Id}")).StatusCode);
    }
}
