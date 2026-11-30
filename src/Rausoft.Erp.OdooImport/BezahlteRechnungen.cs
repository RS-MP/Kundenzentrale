using System.Globalization;
using System.Text.Json;
using Rausoft.Erp.Domain.Zahlungen;

namespace Rausoft.Erp.OdooImport;

/// <summary>
/// Schon bezahlte Ausgangsrechnungen aus Odoo und die Zahlungen, die an ihnen stehen (MP
/// 27.11.2026: „In der Liste gibt es auch Rechnungen, die in Odoo bereits bezahlt markiert sind.
/// Können wir das nicht auch gleich auslesen?“). Nur lesend. Die Entscheidung, ob ein Eingang
/// damit erledigt ist, trifft <see cref="ZahlungsZuordnung.BezahltPruefen"/>.
/// </summary>
public static class BezahlteRechnungen
{
    public const int MaxRechnungen = 5000;
    private const int MaxZahlungen = 2000;

    /// <param name="seit">Rechnungsdatum ab hier — ältere Rechnungen bezahlt niemand mehr heute.</param>
    public static object[] Filter(DateOnly seit) =>
    [
        new object[] { "move_type", "=", "out_invoice" },
        new object[] { "state", "=", "posted" },
        // „in_payment“: Zahlung registriert, Bankabgleich in Odoo steht noch aus
        new object[] { "payment_state", "in", new[] { "paid", "in_payment" } },
        new object[] { "invoice_date", ">=", seit.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) },
    ];

    public static async Task<List<BezahlteRechnung>> LadenAsync(IOdooAufruf odoo, DateOnly seit)
    {
        var rechnungen = await odoo.AusfuehrenAsync("account.move", "search_read", [Filter(seit)],
            new Dictionary<string, object>
            {
                ["fields"] = new[] { "id", "name", "partner_id", "commercial_partner_id", "amount_total", "currency_id", "payment_reference" },
                ["order"] = "invoice_date desc, id desc",
                ["limit"] = MaxRechnungen,
            });
        if (rechnungen.ValueKind != JsonValueKind.Array)
            return [];
        return rechnungen.EnumerateArray()
            .Where(r => OdooJson.Text(r, "name") is not null && OdooJson.Zahl(r, "id") is not null)
            .Select(r => new BezahlteRechnung(
                OdooJson.Zahl(r, "id")!.Value,
                OdooJson.Text(r, "name")!,
                OdooJson.Many2OneLabel(r, "commercial_partner_id") ?? OdooJson.Many2OneLabel(r, "partner_id"),
                OdooJson.Many2OneId(r, "commercial_partner_id") ?? OdooJson.Many2OneId(r, "partner_id"),
                OdooJson.Dezimal(r, "amount_total"),
                OffenePosten.Waehrung(OdooJson.Many2OneLabel(r, "currency_id")),
                OdooJson.Text(r, "payment_reference")))
            .ToList();
    }

    /// <summary>
    /// Was an den Rechnungen ausgeglichen wurde: je Rechnung Betrag und Tag jeder Zahlung
    /// (oder Verrechnung, z. B. einer Gutschrift). Gelesen wird der Ausgleich selbst
    /// (account.partial.reconcile) — den gibt es in jeder Odoo-Fassung, gleich auf welchem Weg
    /// die Zahlung gebucht wurde. Zwei Aufrufe für alle Rechnungen zusammen.
    /// </summary>
    /// <returns>Nummer des Belegs → Zahlungen; Rechnungen ohne lesbaren Ausgleich fehlen.</returns>
    public static async Task<Dictionary<int, List<OdooZahlung>>> ZahlungenAsync(IOdooAufruf odoo, IReadOnlyCollection<int> rechnungIds)
    {
        var ergebnis = new Dictionary<int, List<OdooZahlung>>();
        if (rechnungIds.Count == 0)
            return ergebnis;
        var ausgleiche = await odoo.AusfuehrenAsync("account.partial.reconcile", "search_read",
            [new object[] { new object[] { "debit_move_id.move_id", "in", rechnungIds.ToArray() } }],
            new Dictionary<string, object> { ["fields"] = new[] { "debit_move_id", "amount", "max_date" }, ["limit"] = MaxZahlungen });
        if (ausgleiche.ValueKind != JsonValueKind.Array || ausgleiche.GetArrayLength() == 0)
            return ergebnis;

        // Der Ausgleich nennt die Buchungszeile der Rechnung, nicht die Rechnung — die Zeilen nachschlagen
        var zeilenIds = ausgleiche.EnumerateArray().Select(a => OdooJson.Many2OneId(a, "debit_move_id")).OfType<int>().Distinct().ToArray();
        if (zeilenIds.Length == 0)
            return ergebnis;
        var zeilen = await odoo.AusfuehrenAsync("account.move.line", "read", [zeilenIds],
            new Dictionary<string, object> { ["fields"] = new[] { "move_id" } });
        var rechnungJeZeile = zeilen.ValueKind == JsonValueKind.Array
            ? zeilen.EnumerateArray()
                .Select(z => (Zeile: OdooJson.Zahl(z, "id"), Rechnung: OdooJson.Many2OneId(z, "move_id")))
                .Where(z => z.Zeile is not null && z.Rechnung is not null)
                .ToDictionary(z => z.Zeile!.Value, z => z.Rechnung!.Value)
            : [];

        foreach (var a in ausgleiche.EnumerateArray())
        {
            if (OdooJson.Many2OneId(a, "debit_move_id") is not { } zeile || !rechnungJeZeile.TryGetValue(zeile, out var rechnung)
                || !rechnungIds.Contains(rechnung) || OffeneVerkaeufe.Tag(OdooJson.Text(a, "max_date")) is not { } tag)
                continue;
            (ergebnis.TryGetValue(rechnung, out var liste) ? liste : ergebnis[rechnung] = []).Add(new OdooZahlung(OdooJson.Dezimal(a, "amount"), tag));
        }
        return ergebnis;
    }
}
