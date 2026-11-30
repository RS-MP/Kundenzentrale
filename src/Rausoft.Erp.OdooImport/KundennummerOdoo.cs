using System.Globalization;
using System.Text.Json;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.OdooImport;

/// <summary>Was Odoo zu einem Kontakt und seiner Kundennummer weiß.</summary>
/// <param name="Gefunden">Den Kontakt gibt es in dieser Datenbank.</param>
/// <param name="Nummer">Eingetragene KundenNr, <c>null</c> = leer.</param>
public record OdooKundennummer(bool Gefunden, string? Name, string? Nummer);

public enum KundennummerSchreibAusgang
{
    /// <summary>Die Nummer wurde eingetragen.</summary>
    Geschrieben,
    /// <summary>Odoo führt die Nummer bereits — nichts zu tun.</summary>
    SchonEingetragen,
    /// <summary>Den Kontakt gibt es in dieser Datenbank nicht (z. B. Testdatenbank älter als der Kontakt).</summary>
    KontaktFehlt,
    /// <summary>Unter der Nummer des Kontakts steht in dieser Datenbank eine andere Firma.</summary>
    AndererKontakt,
    /// <summary>Odoo führt für den Kontakt schon eine andere Kundennummer — sie wird nicht überschrieben.</summary>
    AndereNummer,
    /// <summary>Das Feld für die Kundennummer gibt es in dieser Datenbank nicht oder es ist nicht beschreibbar.</summary>
    FeldFehlt,
}

public record KundennummerSchreibErgebnis(KundennummerSchreibAusgang Ausgang, string? VorhandeneNummer = null);

/// <summary>
/// Kundennummer am Odoo-Kontakt lesen und eintragen (Feld <see cref="Kundennummern.OdooFeld"/>).
/// Geschrieben wird nur in ein leeres Feld: Eine in Odoo schon gepflegte Nummer bleibt stehen.
/// </summary>
public static class KundennummerOdoo
{
    private const string Modell = "res.partner";

    public static async Task<OdooKundennummer> LesenAsync(IOdooAufruf odoo, int partnerId)
    {
        var treffer = await odoo.AusfuehrenAsync(Modell, "search_read",
            [new object[] { new object[] { "id", "=", partnerId } }],
            new Dictionary<string, object>
            {
                ["fields"] = new[] { "id", "name", Kundennummern.OdooFeld },
                ["limit"] = 1,
                // auch in Odoo archivierte Kontakte finden
                ["context"] = new Dictionary<string, object> { ["active_test"] = false },
            });
        if (treffer.ValueKind != JsonValueKind.Array || treffer.GetArrayLength() == 0)
            return new(false, null, null);
        var satz = treffer[0];
        return new(true, OdooJson.Text(satz, "name"), NummerText(satz));
    }

    /// <summary>
    /// Trägt die Nummer ein. <paramref name="namePruefen"/>: In einer Testdatenbank kann unter
    /// derselben Nummer ein anderer Kontakt stehen (sie ist eine ältere Kopie) — dann nur
    /// schreiben, wenn auch der Firmenname stimmt.
    /// </summary>
    public static async Task<KundennummerSchreibErgebnis> EintragenAsync(
        IOdooAufruf odoo, int partnerId, string nummer, string firmenname, bool namePruefen)
    {
        var felder = await odoo.AusfuehrenAsync(Modell, "fields_get",
            [new[] { Kundennummern.OdooFeld }],
            new Dictionary<string, object> { ["attributes"] = new[] { "type", "readonly" } });
        if (felder.ValueKind != JsonValueKind.Object || !felder.TryGetProperty(Kundennummern.OdooFeld, out var feld)
            || OdooJson.Wahr(feld, "readonly"))
            return new(KundennummerSchreibAusgang.FeldFehlt);

        var stand = await LesenAsync(odoo, partnerId);
        if (!stand.Gefunden)
            return new(KundennummerSchreibAusgang.KontaktFehlt);
        if (namePruefen && !GleicherName(stand.Name, firmenname))
            return new(KundennummerSchreibAusgang.AndererKontakt);
        if (stand.Nummer is { } vorhanden)
            return vorhanden.Equals(nummer, StringComparison.OrdinalIgnoreCase)
                ? new(KundennummerSchreibAusgang.SchonEingetragen)
                : new(KundennummerSchreibAusgang.AndereNummer, vorhanden);

        // Als Zahl schreiben, wenn das Feld in Odoo eine Zahl ist — sonst als Text
        object wert = OdooJson.Text(feld, "type") is "integer" or "float"
                      && int.TryParse(nummer, NumberStyles.None, CultureInfo.InvariantCulture, out var zahl)
            ? zahl
            : nummer;
        await odoo.AusfuehrenAsync(Modell, "write",
            [new[] { partnerId }, new Dictionary<string, object?> { [Kundennummern.OdooFeld] = wert }]);
        return new(KundennummerSchreibAusgang.Geschrieben);
    }

    /// <summary>KundenNr als Text; Odoo liefert <c>false</c> für leer, bei Zahlfeldern 0.</summary>
    private static string? NummerText(JsonElement satz)
    {
        if (!satz.TryGetProperty(Kundennummern.OdooFeld, out var wert))
            return null;
        return wert.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(wert.GetString()) ? null : wert.GetString()!.Trim(),
            JsonValueKind.Number when wert.TryGetInt64(out var zahl) && zahl != 0 => zahl.ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static bool GleicherName(string? a, string? b) =>
        string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    private static string Normal(string? text) =>
        string.Join(' ', (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
