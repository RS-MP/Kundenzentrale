using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.Tests.Shared;

/// <summary>Das Testdrehbuch als Formular: Lesen der Markdown-Datei und die Regeln des Testbogens.</summary>
public class DrehbuchTests
{
    private const string Beispiel = """
        # Testdrehbuch

        Einleitung mit **Wichtigem**.

        ## S · Einrichten: mein Arbeitsplatz (alle)

        **Beginnt auf der Seite:** `meine-einstellungen`

        Text vor der Tabelle,
        im Editor umbrochen.

        | Nr. | Schritt | Das muss zu sehen sein | Erklärung |
        |---|---|---|---|
        | S1 | **Meine Einstellungen** öffnen | Name stimmt | Ändern kann das ein Admin. |
        | S2 | Signatur speichern | „Gespeichert.“ | |

        Text nach der Tabelle.

        ## B · Rechnungslauf (Buchhaltung)

        | Nr. | Schritt | Das muss zu sehen sein | ok? |
        |---|---|---|---|
        | B1 | Menü **Rechnungslauf** | Die Vorschau | |

        ## Was dieses Drehbuch nicht abdeckt

        - Versand.
        """;

    [Fact]
    public void Liest_Kapitel_Schritte_und_Anhang()
    {
        var d = Drehbuch.Lesen(Beispiel);

        Assert.Equal("Testdrehbuch", d.Titel);
        Assert.Contains("**Wichtigem**", d.Einleitung);
        Assert.Equal(new[] { "S", "B" }, d.Kapitel.Select(k => k.Kennung));

        var s = d.Kapitel[0];
        Assert.Equal("Einrichten: mein Arbeitsplatz", s.Titel);
        Assert.Equal("alle", s.Rollen);
        Assert.Equal("meine-einstellungen", s.Seite);
        Assert.Equal("Text vor der Tabelle, im Editor umbrochen.", s.Einleitung);
        Assert.Equal("Text nach der Tabelle.", s.Nachsatz);
        Assert.Equal(new[] { "S1", "S2" }, s.Schritte.Select(x => x.Nr));
        Assert.Equal("**Meine Einstellungen** öffnen", s.Schritte[0].Aufgabe);
        Assert.Equal("Name stimmt", s.Schritte[0].Erwartung);
        Assert.Equal("Ändern kann das ein Admin.", s.Schritte[0].Erklaerung);
        Assert.Equal("", s.Schritte[1].Erklaerung);

        Assert.Null(d.Kapitel[1].Seite);
        Assert.Equal("Buchhaltung", d.Kapitel[1].Rollen);

        Assert.Equal("Was dieses Drehbuch nicht abdeckt", Assert.Single(d.Anhang).Titel);
    }

    [Fact]
    public void Kapitel_betrifft_nur_die_genannten_Rollen()
    {
        var d = Drehbuch.Lesen(Beispiel);

        Assert.True(d.Kapitel[0].Betrifft([]));
        Assert.False(d.Kapitel[1].Betrifft(["Vertrieb"]));
        Assert.True(d.Kapitel[1].Betrifft(["Vertrieb", "Buchhaltung"]));
        Assert.True(d.Kapitel[1].Betrifft(["Admin"]));
    }

    /// <summary>Das echte Drehbuch muss als Formular lesbar bleiben — sonst fehlen im Formular still Schritte.</summary>
    [Fact]
    public void Das_echte_Drehbuch_ist_vollstaendig_lesbar()
    {
        var ordner = new DirectoryInfo(AppContext.BaseDirectory);
        while (ordner is not null && !File.Exists(Path.Combine(ordner.FullName, "TESTDREHBUCH.md")))
            ordner = ordner.Parent;
        Assert.NotNull(ordner);
        var text = File.ReadAllText(Path.Combine(ordner.FullName, "TESTDREHBUCH.md"));

        var d = Drehbuch.Lesen(text);
        var schritte = d.AlleSchritte.ToList();

        // Jede Tabellenzeile mit Schrittnummer ist ein Schritt geworden
        var zeilen = text.Split('\n').Count(z => System.Text.RegularExpressions.Regex.IsMatch(z, @"^\| [A-Z]{1,2}\d+ \|"));
        Assert.Equal(zeilen, schritte.Count);
        Assert.True(schritte.Count > 100);

        Assert.Empty(schritte.GroupBy(s => s.Nr).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.Empty(schritte.Where(s => s.Aufgabe.Length == 0 || s.Erwartung.Length == 0).Select(s => s.Nr));
        Assert.Empty(schritte.Where(s => s.Erklaerung.Length == 0).Select(s => s.Nr));
        // Die Nummer beginnt mit der Kennung ihres Kapitels
        Assert.Empty(d.Kapitel.SelectMany(k => k.Schritte.Where(s => !s.Nr.StartsWith(k.Kennung)).Select(s => s.Nr)));
        Assert.Empty(d.Kapitel.Where(k => k.Seite is null || k.Rollen is null).Select(k => k.Kennung));
        Assert.Equal(new[] { "S", "M", "T", "V", "W", "A", "B", "C", "D", "E", "F", "G", "H" }, d.Kapitel.Select(k => k.Kennung));
    }

    [Fact]
    public void Bildart_wird_am_Inhalt_erkannt()
    {
        Assert.Equal("image/png", TestbogenRegeln.Bildart([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0]));
        Assert.Equal("image/jpeg", TestbogenRegeln.Bildart([0xFF, 0xD8, 0xFF, 0xE0, 0]));
        Assert.Equal("image/gif", TestbogenRegeln.Bildart("GIF89a.."u8));
        Assert.Equal("image/webp", TestbogenRegeln.Bildart("RIFF....WEBPVP8 "u8));
        // SVG kann Skripte tragen, eine HTML-Seite erst recht — beides ist kein Bild
        Assert.Null(TestbogenRegeln.Bildart("<svg xmlns='http://www.w3.org/2000/svg'>"u8));
        Assert.Null(TestbogenRegeln.Bildart("<html><script>"u8));
        Assert.Null(TestbogenRegeln.Bildart([]));
    }

    [Fact]
    public void Rueckmeldung_ist_was_sich_ein_Admin_ansehen_soll()
    {
        Assert.False(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Passt, null, 0));
        Assert.False(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Uebersprungen, " ", 0));
        Assert.True(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Problem, null, 0));
        Assert.True(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Wunsch, null, 0));
        Assert.True(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Passt, "Text unklar", 0));
        Assert.True(TestbogenRegeln.IstRueckmeldung(TestbogenStatus.Passt, null, 1));
    }
}
