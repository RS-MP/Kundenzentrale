using System.Globalization;
using System.Text.Json;
using static Rausoft.Erp.OdooImport.OdooJson;

namespace Rausoft.Erp.OdooImport;

/// <summary>Ein Feld in Odoo, das nach Mahnwesen aussieht.</summary>
/// <param name="Gespeichert">Berechnete, nicht gespeicherte Felder lassen sich oft nicht suchen oder zählen.</param>
/// <param name="Relation">Zielmodell bei Verweisfeldern — dort stehen die Mahnstufen.</param>
public record MahnFeld(
    string Modell, string Name, string Bezeichnung, string Typ, bool Gespeichert, string? Relation,
    IReadOnlyList<(string Wert, string Text)> Auswahl);

/// <summary>
/// Prüft nur lesend, ob und wie dieses Odoo den Mahnstatus hergibt — Grundlage für die
/// Zahlungswarnung in der Kundenakte (MP 03.12.2026: gewarnt wird frühestens nach 30 Tagen
/// Verzug oder sobald die Buchhaltung gemahnt hat; die Mahnungen kommen aus Odoo).
/// Der Bericht nennt nur Feldnamen, Mahnstufen und Zahlen — keine Kunden, keine Beträge.
/// </summary>
public class MahnAnalyse(IOdooAufruf odoo, TextWriter? ausgabe = null)
{
    public const int VerzugTage = 30;

    private static readonly string[] Stichwoerter = ["followup", "follow_up", "follow-up", "dunning", "mahn", "reminder", "zahlungserinnerung"];
    private static readonly string[] Modelle = ["res.partner", "account.move", "account.move.line"];
    /// <summary>Verweise auf diese Modelle sind keine Mahnstufen (zuständiger Benutzer, Kontakt …).</summary>
    private static readonly string[] KeineStufen = ["res.users", "res.partner", "res.company", "mail.template", "mail.activity.type"];

    private readonly TextWriter _aus = ausgabe ?? Console.Out;

    /// <summary>Technischer Name oder Bezeichnung nennt das Mahnwesen.</summary>
    public static bool IstMahnFeld(string name, string? bezeichnung) =>
        Stichwoerter.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)
                              || (bezeichnung?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false));

    public async Task AusfuehrenAsync()
    {
        _aus.WriteLine("Mahnstatus in Odoo — Prüfung (nur lesend, ohne Kundennamen und Beträge)");
        _aus.WriteLine();

        var gefunden = new List<MahnFeld>();
        foreach (var modell in Modelle)
        {
            var felder = await FelderAsync(modell);
            if (felder is null)
            {
                _aus.WriteLine($"{modell}: nicht lesbar (Modell fehlt oder kein Leserecht)");
                continue;
            }
            var treffer = felder.Where(f => IstMahnFeld(f.Name, f.Bezeichnung)).OrderBy(f => f.Name).ToList();
            _aus.WriteLine($"{modell}: {(treffer.Count == 0 ? "kein Mahnfeld" : treffer.Count + " Mahnfeld(er)")}");
            foreach (var feld in treffer)
            {
                _aus.WriteLine($"  {feld.Name} — „{feld.Bezeichnung}“ ({feld.Typ}" +
                               $"{(feld.Relation is null ? "" : " → " + feld.Relation)}" +
                               $"{(feld.Gespeichert ? "" : ", berechnet")})");
                await FuellgradAsync(feld);
            }
            gefunden.AddRange(treffer);
        }

        // Mahnstufen: die Modelle, auf die die gefundenen Verweisfelder zeigen
        foreach (var stufenModell in gefunden.Select(f => f.Relation).OfType<string>().Distinct().Where(m => !KeineStufen.Contains(m)))
        {
            await StufenAsync(stufenModell);
        }

        await VerzugAsync();

        _aus.WriteLine();
        _aus.WriteLine(gefunden.Count == 0
            ? "Ergebnis: Kein Mahnfeld gefunden. Der Mahnstatus lässt sich so nicht aus Odoo lesen — " +
              "entweder fehlt das Mahn-Modul, oder dem Odoo-Benutzer der Kundenzentrale fehlt das Leserecht darauf."
            : "Ergebnis: Mahnfelder vorhanden — diese Ausgabe an die Entwicklung geben, damit die Warnung " +
              "in der Kundenakte die richtigen Felder liest.");
    }

    private async Task<List<MahnFeld>?> FelderAsync(string modell)
    {
        try
        {
            var felder = await odoo.AusfuehrenAsync(modell, "fields_get", [],
                new Dictionary<string, object> { ["attributes"] = new[] { "string", "type", "store", "relation", "selection" } });
            if (felder.ValueKind != JsonValueKind.Object)
                return null;
            return felder.EnumerateObject().Select(f => new MahnFeld(
                modell, f.Name, Text(f.Value, "string") ?? f.Name, Text(f.Value, "type") ?? "?",
                // fehlt die Angabe, gilt das Feld als gespeichert (Odoo-Standard)
                !f.Value.TryGetProperty("store", out var gespeichert) || gespeichert.ValueKind != JsonValueKind.False,
                Text(f.Value, "relation"), Auswahl(f.Value))).ToList();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static List<(string, string)> Auswahl(JsonElement feld) =>
        feld.TryGetProperty("selection", out var auswahl) && auswahl.ValueKind == JsonValueKind.Array
            ? auswahl.EnumerateArray()
                .Where(a => a.ValueKind == JsonValueKind.Array && a.GetArrayLength() == 2 && a[0].ValueKind == JsonValueKind.String)
                .Select(a => (a[0].GetString()!, a[1].ValueKind == JsonValueKind.String ? a[1].GetString()! : a[0].GetString()!))
                .ToList()
            : [];

    /// <summary>Wie viele Datensätze tragen das Feld — bei Rechnungen nur offene, bei Buchungszeilen nur offene Forderungen.</summary>
    private async Task FuellgradAsync(MahnFeld feld)
    {
        object[] rahmen = feld.Modell switch
        {
            "account.move" => OffenePosten.Filter(),
            "account.move.line" =>
            [
                new object[] { "parent_state", "=", "posted" },
                new object[] { "account_type", "=", "asset_receivable" },
                new object[] { "reconciled", "=", false },
            ],
            _ => [],
        };
        var worin = feld.Modell switch
        {
            "account.move" => "offene Rechnungen",
            "account.move.line" => "offene Forderungszeilen",
            _ => "Kontakte",
        };
        if (feld.Auswahl.Count > 0)
        {
            foreach (var (wert, text) in feld.Auswahl)
            {
                var anzahl = await ZaehlenAsync(feld.Modell, [.. rahmen, new object[] { feld.Name, "=", wert }]);
                _aus.WriteLine($"      {wert} („{text}“): {Anzahl(anzahl)} {worin}");
            }
            return;
        }
        var gefuellt = await ZaehlenAsync(feld.Modell, [.. rahmen, new object[] { feld.Name, "!=", false }]);
        _aus.WriteLine($"      gefüllt bei: {Anzahl(gefuellt)} {worin}");
    }

    private async Task StufenAsync(string modell)
    {
        _aus.WriteLine();
        var felder = await FelderAsync(modell);
        if (felder is null)
        {
            _aus.WriteLine($"Mahnstufen ({modell}): nicht lesbar");
            return;
        }
        var namen = felder.Select(f => f.Name).ToHashSet();
        string[] lesen = new[] { "name", "delay", "sequence" }.Where(namen.Contains).ToArray();
        try
        {
            var stufen = await odoo.AusfuehrenAsync(modell, "search_read", [Array.Empty<object>()],
                new Dictionary<string, object> { ["fields"] = lesen, ["limit"] = 30 });
            _aus.WriteLine($"Mahnstufen ({modell}):");
            foreach (var stufe in stufen.EnumerateArray())
            {
                var tage = Zahl(stufe, "delay");
                _aus.WriteLine($"  [{Zahl(stufe, "id")}] {Text(stufe, "name") ?? "(ohne Namen)"}" +
                               $"{(tage is null ? "" : $" — nach {tage} Tagen")}");
            }
        }
        catch (InvalidOperationException)
        {
            _aus.WriteLine($"Mahnstufen ({modell}): nicht lesbar");
        }
    }

    /// <summary>Was die 30-Tage-Regel allein heute treffen würde — unabhängig vom Mahnwesen.</summary>
    private async Task VerzugAsync()
    {
        _aus.WriteLine();
        var offen = await ZaehlenAsync("account.move", OffenePosten.Filter());
        _aus.WriteLine($"Offene Ausgangsrechnungen: {Anzahl(offen)}");
        var grenze = DateTime.Today.AddDays(-VerzugTage).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        object[] ueberfaellig = [.. OffenePosten.Filter(), new object[] { "invoice_date_due", "<", grenze }];
        try
        {
            var rechnungen = await odoo.AusfuehrenAsync("account.move", "search_read", [ueberfaellig],
                new Dictionary<string, object>
                {
                    ["fields"] = new[] { "commercial_partner_id" },
                    ["limit"] = OffenePosten.MaxRechnungen,
                });
            var kunden = rechnungen.EnumerateArray().Select(r => Many2OneId(r, "commercial_partner_id")).Distinct().Count();
            _aus.WriteLine($"  davon mehr als {VerzugTage} Tage über Fälligkeit: {rechnungen.GetArrayLength()} Rechnungen bei {kunden} Kunden");
        }
        catch (InvalidOperationException)
        {
            _aus.WriteLine($"  davon mehr als {VerzugTage} Tage über Fälligkeit: nicht ermittelbar");
        }
    }

    private async Task<int?> ZaehlenAsync(string modell, object[] bedingungen)
    {
        try
        {
            var anzahl = await odoo.AusfuehrenAsync(modell, "search_count", [bedingungen]);
            return anzahl.ValueKind == JsonValueKind.Number ? anzahl.GetInt32() : null;
        }
        catch (InvalidOperationException)
        {
            // berechnetes Feld ohne Suche, fehlendes Recht oder unbekanntes Feld — für den Bericht kein Abbruch
            return null;
        }
    }

    private static string Anzahl(int? anzahl) => anzahl?.ToString(CultureInfo.InvariantCulture) ?? "nicht zählbar";
}
