using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.AblaufTests;

/// <summary>
/// Startet die echte API im Testprozess — mit Entwicklungs-Anmeldung (Admin), als „Testsystem“
/// (keine Hintergrund-Takte, keine Mails, kein Odoo) und gegen eine Wegwerf-Datenbank in LocalDB,
/// die beim Start aus den Migrationen entsteht und am Ende gelöscht wird. Die echte lokale
/// Entwicklungsdatenbank und der Server bleiben unberührt. Erfundene Kunden und Beträge.
/// </summary>
public sealed class Testumgebung : IDisposable
{
    private const string DbPraefix = "Kundenzentrale_Ablauf_";
    private const string Server = @"Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;Encrypt=False";

    private readonly string _db = DbPraefix + Guid.NewGuid().ToString("N")[..8];
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "kundenzentrale-ablauf-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly WebApplicationFactory<Program> _fabrik;

    private int _kundenZaehler;

    public HttpClient Api { get; }

    public Testumgebung()
    {
        AlteDatenbankenLoeschen();
        Directory.CreateDirectory(Path.Combine(_ordner, "Schluessel"));
        Directory.CreateDirectory(Path.Combine(_ordner, "Ablage"));
        // Die API liest diese Werte schon beim Start — deshalb als Umgebungsvariablen des Testprozesses
        Setze("ASPNETCORE_ENVIRONMENT", "Development");
        Setze("ConnectionStrings__Kundenzentrale", $"{Server};Database={_db}");
        Setze("Entwicklung__AuthDeaktiviert", "true");
        Setze("Instanz__Testsystem", "true");
        Setze("Instanz__SchluesselOrdner", Path.Combine(_ordner, "Schluessel"));
        Setze("Instanz__AblageWurzel", Path.Combine(_ordner, "Ablage"));
        Setze("AltCrm__Verbindung", "");

        _fabrik = new WebApplicationFactory<Program>();
        Api = _fabrik.CreateClient();
        Api.DefaultRequestHeaders.Add("X-Requested-With", "Kundenzentrale");
    }

    private static void Setze(string name, string wert) => Environment.SetEnvironmentVariable(name, wert);

    /// <summary>Legt einen erfundenen Kunden mit Anschrift an.</summary>
    public async Task<int> KundeAnlegenAsync(string name, string land = "DE", string? ustIdNr = null, string? rechnungsMail = null)
    {
        using var bereich = _fabrik.Services.CreateScope();
        var db = bereich.ServiceProvider.GetRequiredService<ErpDbContext>();
        var kunde = new Kunde
        {
            Kundennummer = (90000 + Interlocked.Increment(ref _kundenZaehler)).ToString(),
            Firmenname = name,
            UStIdNr = ustIdNr,
            Adressen = [new Adresse { Strasse = "Teststr. 1", Plz = "70173", Ort = "Teststadt", Land = land }],
        };
        if (rechnungsMail is not null)
            kunde.Ansprechpartner.Add(new Ansprechpartner
            {
                Nachname = "Beispiel", Email = rechnungsMail, Rollen = AnsprechpartnerRolle.Rechnungsempfang, Aktiv = true,
            });
        db.Kunden.Add(kunde);
        await db.SaveChangesAsync();
        return kunde.Id;
    }

    public async Task<T> HoleAsync<T>(string adresse) =>
        await Api.GetFromJsonAsync<T>(adresse) ?? throw new InvalidOperationException($"{adresse}: leere Antwort");

    /// <summary>Sendet und erwartet Erfolg — sonst steht die Antwort der API in der Fehlermeldung.</summary>
    public async Task<HttpResponseMessage> SendeAsync(HttpMethod art, string adresse, object? daten = null)
    {
        var antwort = await RohAsync(art, adresse, daten);
        if (!antwort.IsSuccessStatusCode)
            Assert.Fail($"{art} {adresse}: {(int)antwort.StatusCode} — {await antwort.Content.ReadAsStringAsync()}");
        return antwort;
    }

    public async Task<T> SendeAsync<T>(HttpMethod art, string adresse, object? daten = null) =>
        (await (await SendeAsync(art, adresse, daten)).Content.ReadFromJsonAsync<T>())!;

    /// <summary>Sendet und erwartet eine Ablehnung (400) — gibt deren Text zurück.</summary>
    public async Task<string> AbgelehntAsync(HttpMethod art, string adresse, object? daten = null)
    {
        var antwort = await RohAsync(art, adresse, daten);
        var text = await antwort.Content.ReadAsStringAsync();
        Assert.True((int)antwort.StatusCode == 400, $"{art} {adresse}: erwartet war eine Ablehnung (400), es kam {(int)antwort.StatusCode} — {text}");
        return text;
    }

    private Task<HttpResponseMessage> RohAsync(HttpMethod art, string adresse, object? daten) =>
        Api.SendAsync(new HttpRequestMessage(art, adresse) { Content = daten is null ? null : JsonContent.Create(daten, daten.GetType()) });

    public void Dispose()
    {
        Api.Dispose();
        _fabrik.Dispose();
        Loeschen(_db);
        try { Directory.Delete(_ordner, recursive: true); }
        catch (IOException) { /* Reste im Temp-Ordner stören nicht */ }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Reste abgebrochener Läufe — es gibt immer nur einen Lauf zur selben Zeit.</summary>
    private static void AlteDatenbankenLoeschen()
    {
        var namen = new List<string>();
        using (var verbindung = new SqlConnection(Server + ";Database=master"))
        {
            verbindung.Open();
            using var befehl = verbindung.CreateCommand();
            befehl.CommandText = "SELECT name FROM sys.databases WHERE name LIKE @praefix";
            befehl.Parameters.AddWithValue("@praefix", DbPraefix + "%");
            using var leser = befehl.ExecuteReader();
            while (leser.Read())
                namen.Add(leser.GetString(0));
        }
        namen.ForEach(Loeschen);
    }

    private static void Loeschen(string datenbank)
    {
        // Der Name kommt nur aus dieser Klasse (Präfix + Hex) — trotzdem keine anderen Zeichen zulassen
        if (!datenbank.StartsWith(DbPraefix, StringComparison.Ordinal) || !datenbank.All(z => char.IsAsciiLetterOrDigit(z) || z == '_'))
            return;
        SqlConnection.ClearAllPools();
        using var verbindung = new SqlConnection(Server + ";Database=master");
        verbindung.Open();
        using var befehl = verbindung.CreateCommand();
        befehl.CommandText = $"IF DB_ID('{datenbank}') IS NOT NULL BEGIN ALTER DATABASE [{datenbank}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{datenbank}]; END";
        befehl.ExecuteNonQuery();
    }
}
