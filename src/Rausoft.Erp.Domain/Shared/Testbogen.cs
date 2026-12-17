namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// Der ausgefüllte Testbogen eines Mitarbeiters: Das Testdrehbuch (TESTDREHBUCH.md) wird in der
/// Kundenzentrale als Formular gezeigt — je Schritt hakt der Mitarbeiter ab, meldet ein Problem
/// oder einen Wunsch und kann Bildschirmfotos anhängen. Je Mitarbeiter gibt es genau einen Bogen.
/// </summary>
public class Testbogen
{
    public int Id { get; set; }

    public int MitarbeiterId { get; set; }
    public Mitarbeiter? Mitarbeiter { get; set; }

    /// <summary>Mit welchem Kunden getestet wird — damit nicht zwei denselben nehmen. Aus dem Bestand gewählt.</summary>
    public int? TestkundeId { get; set; }

    /// <summary>Name und Nummer des Testkunden zum Zeitpunkt der Wahl — für die Auswertung.</summary>
    public string? Testkunde { get; set; }

    public DateTime BegonnenAm { get; set; }

    /// <summary>„Gelesen und verstanden“ an der Einleitung — danach steht sie im Formular zugeklappt.</summary>
    public DateTime? EinleitungGelesenAm { get; set; }

    public List<TestbogenEintrag> Eintraege { get; set; } = [];
}

/// <summary>Was der Mitarbeiter zu einem Schritt des Drehbuchs festgehalten hat.</summary>
public class TestbogenEintrag
{
    public int Id { get; set; }

    public int TestbogenId { get; set; }
    public Testbogen? Testbogen { get; set; }

    /// <summary>Nummer des Schritts im Drehbuch, z. B. „A3“ — die Nummern bleiben dort stabil.</summary>
    public required string Schritt { get; set; }

    public TestbogenStatus Status { get; set; }

    /// <summary>Was anders war, was fehlt, was gewünscht wird.</summary>
    public string? Bemerkung { get; set; }

    public DateTime GeaendertAm { get; set; }

    /// <summary>Von einem Admin als bearbeitet abgehakt; eine neue Rückmeldung des Mitarbeiters öffnet sie wieder.</summary>
    public DateTime? ErledigtAm { get; set; }

    public int? ErledigtVonId { get; set; }
    public Mitarbeiter? ErledigtVon { get; set; }

    /// <summary>Antwort an den Mitarbeiter, z. B. „behoben“ oder „bleibt so, weil …“.</summary>
    public string? Antwort { get; set; }

    public List<TestbogenBild> Bilder { get; set; } = [];
}

/// <summary>
/// Bildschirmfoto zu einem Schritt. Liegt in der Datenbank (wenige, kleine Dateien, kein Kundenbezug
/// in der Ablage). Kann Kundendaten zeigen — lesen dürfen es nur der Mitarbeiter selbst und Admins.
/// </summary>
public class TestbogenBild
{
    public int Id { get; set; }

    public int TestbogenEintragId { get; set; }
    public TestbogenEintrag? Eintrag { get; set; }

    /// <summary>Bereinigter Dateiname (<see cref="Dateinamen.Sicher"/>).</summary>
    public required string Dateiname { get; set; }

    /// <summary>Aus dem Inhalt erkannt (<see cref="TestbogenRegeln.Bildart"/>), nie vom Browser übernommen.</summary>
    public required string Inhaltstyp { get; set; }

    public long Groesse { get; set; }

    public byte[] Inhalt { get; set; } = [];

    public DateTime ErstelltAm { get; set; }
}

public enum TestbogenStatus
{
    Offen = 0,
    /// <summary>Alles war wie beschrieben bzw. die Einrichtung ist erledigt.</summary>
    Passt = 1,
    Problem = 2,
    Wunsch = 3,
    /// <summary>Betrifft den Mitarbeiter nicht (andere Rolle) oder ließ sich nicht prüfen.</summary>
    Uebersprungen = 4,
}

/// <summary>Regeln des Testbogens — ohne Datenbank prüfbar.</summary>
public static class TestbogenRegeln
{
    public const int MaxBildBytes = 5 * 1024 * 1024;
    public const int MaxBilderJeSchritt = 6;
    public const int MaxBemerkung = 4000;

    /// <summary>
    /// Erkennt die Bildart am Anfang der Datei. Nur PNG, JPEG, GIF und WebP — alles andere (auch SVG,
    /// das Skripte tragen kann) wird abgewiesen.
    /// </summary>
    public static string? Bildart(ReadOnlySpan<byte> inhalt)
    {
        if (inhalt.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return "image/png";
        if (inhalt.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            return "image/jpeg";
        if (inhalt.StartsWith("GIF87a"u8) || inhalt.StartsWith("GIF89a"u8))
            return "image/gif";
        if (inhalt.Length >= 12 && inhalt[..4].SequenceEqual("RIFF"u8) && inhalt.Slice(8, 4).SequenceEqual("WEBP"u8))
            return "image/webp";
        return null;
    }

    /// <summary>Zählt ein Eintrag als Rückmeldung, die sich ein Admin ansehen soll?</summary>
    public static bool IstRueckmeldung(TestbogenStatus status, string? bemerkung, int bilder) =>
        status is TestbogenStatus.Problem or TestbogenStatus.Wunsch || !string.IsNullOrWhiteSpace(bemerkung) || bilder > 0;
}
