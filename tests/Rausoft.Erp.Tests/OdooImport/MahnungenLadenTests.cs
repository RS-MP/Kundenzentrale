using System.Text.Json;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.OdooImport;

/// <summary>
/// „Gemahnt“ für die Zahlungswarnung der Kundenakte: Der Tag der letzten Mahnung kommt aus dem
/// Feld <c>last_reminder</c> der Odoo-Rechnung. Kennt eine Odoo-Datenbank das Feld nicht, darf
/// der Abgleich nicht scheitern — dann zählt nur der Verzug. Erfundene Daten.
/// </summary>
public class MahnungenLadenTests
{
    private sealed class Odoo(object felder, object rechnungen) : IOdooAufruf
    {
        public List<string> Aufrufe { get; } = [];

        public Task<JsonElement> AusfuehrenAsync(string modell, string methode, object[] args, Dictionary<string, object>? kwargs = null)
        {
            Aufrufe.Add($"{modell}.{methode}");
            return Task.FromResult(JsonSerializer.SerializeToElement(methode == "fields_get" ? felder : rechnungen));
        }
    }

    [Fact]
    public async Task LiestDenTagDerLetztenMahnungJeRechnung()
    {
        var odoo = new Odoo(
            new Dictionary<string, object> { ["last_reminder"] = new { type = "date" } },
            new object[]
            {
                new { name = "RE/2026/0001", last_reminder = "2026-11-24" },
                new { name = "RE/2026/0002", last_reminder = "2026-11-30 09:15:00" },
                new { name = "RE/2026/0003", last_reminder = false },
            });

        var mahnungen = await OffenePosten.MahnungenLadenAsync(odoo);

        Assert.Equal(new DateOnly(2026, 11, 24), mahnungen["RE/2026/0001"]);
        Assert.Equal(new DateOnly(2026, 11, 30), mahnungen["RE/2026/0002"]);
        Assert.False(mahnungen.ContainsKey("RE/2026/0003"));
        // nur gelesen
        Assert.Equal(["account.move.fields_get", "account.move.search_read"], odoo.Aufrufe);
    }

    [Fact]
    public async Task OhneDasFeldBleibtEsLeerUndEsWirdNichtDanachGefragt()
    {
        var odoo = new Odoo(new Dictionary<string, object>(), Array.Empty<object>());

        Assert.Empty(await OffenePosten.MahnungenLadenAsync(odoo));
        Assert.Equal(["account.move.fields_get"], odoo.Aufrufe);
    }
}
