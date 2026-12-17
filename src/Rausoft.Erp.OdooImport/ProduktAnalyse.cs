using System.Globalization;
using System.Text.Json;
using static Rausoft.Erp.OdooImport.OdooJson;

namespace Rausoft.Erp.OdooImport;

/// <summary>Wo ein Odoo-Produkt heute noch vorkommt — danach ordnet der Bericht.</summary>
public enum ProduktLage
{
    /// <summary>Steht in mindestens einem laufenden Abo.</summary>
    Laufend,
    /// <summary>In keinem laufenden Abo, aber in einem offenen Angebot.</summary>
    NurAngebot,
    /// <summary>Nur in früheren, beendeten oder stornierten Aufträgen.</summary>
    NurFrueher,
    /// <summary>In keiner Auftragszeile — Kandidat für eine Produktleiche.</summary>
    NieVerwendet,
}

/// <summary>
/// Liest den Produktstamm aus Odoo und zeigt, wie er wirklich benutzt wird — Grundlage für den
/// eigenen Produktkatalog (MP 15.12.2026: in Odoo gibt es „Produktleichen“ und unsauber
/// angelegte Produkte wie das SaaS, bei dem Stufe und Stammdatenanzahl einzeln gesucht werden;
/// World-Check ist über eine Auswahl besser gelöst). Nur lesend. Der Bericht nennt
/// Produktnamen, Auswahlwerte und Zahlen — keine Preise, keine Kunden.
/// </summary>
public class ProduktAnalyse(IOdooAufruf odoo, TextWriter? ausgabe = null)
{
    private const int Seite = 1000;

    private readonly TextWriter _aus = ausgabe ?? Console.Out;

    public static ProduktLage Einordnen(int inLaufendenAbos, int inOffenenAngeboten, int zeilenGesamt) =>
        inLaufendenAbos > 0 ? ProduktLage.Laufend
        : inOffenenAngeboten > 0 ? ProduktLage.NurAngebot
        : zeilenGesamt > 0 ? ProduktLage.NurFrueher
        : ProduktLage.NieVerwendet;

    /// <summary>Auftrag ist ein laufendes Abo (bestätigt und „in Bearbeitung“).</summary>
    public static bool IstLaufendesAbo(string? status, string? aboStatus) =>
        status == "sale" && aboStatus == "3_progress";

    /// <summary>Auftrag ist noch Angebot (Entwurf oder gesendet).</summary>
    public static bool IstOffenesAngebot(string? status) => status is "draft" or "sent";

    private sealed class Nutzung
    {
        public int Zeilen;
        public int Laufend;
        public int Angebote;
        public int AbweichenderText;
        public decimal? MengeMin;
        public decimal? MengeMax;
        public string? Zuletzt;
    }

    private sealed record Variante(int Id, int ProduktId, string Name, bool Aktiv);

    private sealed record Produkt(
        int Id, string Name, bool Aktiv, bool Verkaufbar, bool? Wiederkehrend, string? Art, string? Kategorie, string? Nummer);

    public async Task AusfuehrenAsync()
    {
        _aus.WriteLine("Produkte in Odoo — Auswertung (nur lesend, ohne Preise und ohne Kundennamen)");
        _aus.WriteLine();

        var produkte = await ProdukteAsync();
        if (produkte is null)
        {
            _aus.WriteLine("Ergebnis: Der Produktstamm (product.template) ist nicht lesbar — dem Odoo-Benutzer der " +
                           "Kundenzentrale fehlt vermutlich das Leserecht.");
            return;
        }
        var varianten = await VariantenAsync();
        var auswahl = await AuswahlAsync();
        var (nutzung, auftraegeGelesen) = await NutzungAsync(varianten);
        var preisregeln = await PreisregelnAsync();

        var jeProdukt = produkte.Select(p =>
        {
            var eigene = varianten.Where(v => v.ProduktId == p.Id).ToList();
            var summe = Summe(eigene.Select(v => nutzung.GetValueOrDefault(v.Id)).OfType<Nutzung>());
            return (Produkt: p, Varianten: eigene, Summe: summe,
                Lage: Einordnen(summe.Laufend, summe.Angebote, summe.Zeilen));
        }).ToList();

        _aus.WriteLine($"Produkte: {produkte.Count} (davon archiviert {produkte.Count(p => !p.Aktiv)}), " +
                       $"Varianten: {varianten.Count}, ausgewertete Auftragszeilen: {nutzung.Values.Sum(n => n.Zeilen)}");
        if (!auftraegeGelesen)
            _aus.WriteLine("Hinweis: Aufträge waren nicht lesbar — die Einordnung nach Verwendung fehlt.");
        _aus.WriteLine(preisregeln is null
            ? "Preisregeln (Preislisten): nicht lesbar"
            : $"Preisregeln (Preislisten): {preisregeln.Values.Sum()} an {preisregeln.Count} Produkten — Preise selbst werden hier nicht ausgegeben");

        Abschnitt("In laufenden Abos", ProduktLage.Laufend);
        Abschnitt("Nur in offenen Angeboten", ProduktLage.NurAngebot);
        Abschnitt("Nur in früheren Aufträgen", ProduktLage.NurFrueher);
        Abschnitt("In keinem Auftrag — Kandidaten für Produktleichen", ProduktLage.NieVerwendet);

        _aus.WriteLine();
        _aus.WriteLine("Ergebnis: Diese Ausgabe an die Entwicklung geben — daraus entsteht die Zuordnung der " +
                       "Odoo-Produkte zum Produktkatalog der Kundenzentrale.");

        void Abschnitt(string titel, ProduktLage lage)
        {
            var liste = jeProdukt.Where(j => j.Lage == lage)
                .OrderByDescending(j => j.Summe.Laufend).ThenByDescending(j => j.Summe.Zeilen).ThenBy(j => j.Produkt.Name)
                .ToList();
            _aus.WriteLine();
            _aus.WriteLine($"== {titel}: {liste.Count} ==");
            foreach (var j in liste)
            {
                var p = j.Produkt;
                var merkmale = new List<string>();
                if (p.Kategorie is not null) merkmale.Add(p.Kategorie);
                if (p.Wiederkehrend is { } w) merkmale.Add(w ? "wiederkehrend" : "einmalig");
                if (p.Art is not null) merkmale.Add(p.Art);
                if (!p.Aktiv) merkmale.Add("ARCHIVIERT");
                if (!p.Verkaufbar) merkmale.Add("nicht verkaufbar");
                if (preisregeln?.GetValueOrDefault(p.Id) is > 0 and var regeln) merkmale.Add($"{regeln} Preisregel(n)");
                _aus.WriteLine($"[{p.Id}] {p.Name}{(p.Nummer is null ? "" : $" ({p.Nummer})")} — {string.Join(", ", merkmale)}");
                if (j.Summe.Zeilen > 0)
                    _aus.WriteLine("    " + NutzungText(j.Summe));
                foreach (var (attribut, werte) in auswahl.GetValueOrDefault(p.Id) ?? [])
                    _aus.WriteLine($"    Auswahl „{attribut}“: {string.Join(" | ", werte)}");
                if (j.Varianten.Count > 1)
                    foreach (var v in j.Varianten.OrderBy(v => v.Name))
                    {
                        var n = nutzung.GetValueOrDefault(v.Id);
                        _aus.WriteLine($"      · {v.Name}{(v.Aktiv ? "" : " (archiviert)")}: " +
                                       (n is null ? "nie verwendet" : NutzungText(n)));
                    }
            }
        }
    }

    private static string NutzungText(Nutzung n)
    {
        var teile = new List<string>
        {
            $"{n.Laufend} in laufenden Abos",
            $"{n.Angebote} in offenen Angeboten",
            $"{n.Zeilen} Zeilen gesamt",
        };
        if (n.Zuletzt is not null) teile.Add($"zuletzt {n.Zuletzt}");
        if (n.MengeMin is { } min && n.MengeMax is { } max)
            teile.Add(min == max ? $"Menge immer {Menge(min)}" : $"Menge {Menge(min)} bis {Menge(max)}");
        if (n.AbweichenderText > 0) teile.Add($"{n.AbweichenderText}× mit eigenem Text statt Produktnamen");
        return string.Join(", ", teile);
    }

    private static string Menge(decimal menge) => menge.ToString("0.##", CultureInfo.GetCultureInfo("de-DE"));

    private static Nutzung Summe(IEnumerable<Nutzung> teile)
    {
        var summe = new Nutzung();
        foreach (var t in teile)
        {
            summe.Zeilen += t.Zeilen;
            summe.Laufend += t.Laufend;
            summe.Angebote += t.Angebote;
            summe.AbweichenderText += t.AbweichenderText;
            if (t.MengeMin is { } min) summe.MengeMin = summe.MengeMin is { } a ? Math.Min(a, min) : min;
            if (t.MengeMax is { } max) summe.MengeMax = summe.MengeMax is { } b ? Math.Max(b, max) : max;
            if (t.Zuletzt is not null && string.CompareOrdinal(t.Zuletzt, summe.Zuletzt) > 0) summe.Zuletzt = t.Zuletzt;
        }
        return summe;
    }

    // ---- Lesen ----

    private async Task<List<Produkt>?> ProdukteAsync()
    {
        var felder = await FeldnamenAsync("product.template");
        if (felder is null)
            return null;
        // Je nach Odoo-Version heißen oder fehlen einzelne Felder — nur lesen, was es gibt
        string[] lesen = new[] { "name", "active", "sale_ok", "recurring_invoice", "type", "categ_id", "default_code" }
            .Where(felder.Contains).ToArray();
        var zeilen = await AllesAsync("product.template", [], lesen);
        return zeilen?.Select(z => new Produkt(
            Zahl(z, "id") ?? 0, Text(z, "name") ?? "(ohne Namen)",
            !felder.Contains("active") || Wahr(z, "active"),
            !felder.Contains("sale_ok") || Wahr(z, "sale_ok"),
            felder.Contains("recurring_invoice") ? Wahr(z, "recurring_invoice") : null,
            Text(z, "type"), Many2OneLabel(z, "categ_id"), Text(z, "default_code"))).ToList();
    }

    private async Task<List<Variante>> VariantenAsync()
    {
        var felder = await FeldnamenAsync("product.product");
        if (felder is null)
            return [];
        var zeilen = await AllesAsync("product.product", [],
            felder.Contains("active") ? ["display_name", "product_tmpl_id", "active"] : ["display_name", "product_tmpl_id"]);
        return zeilen?.Select(z => new Variante(
            Zahl(z, "id") ?? 0, Many2OneId(z, "product_tmpl_id") ?? 0, Text(z, "display_name") ?? "(ohne Namen)",
            !felder.Contains("active") || Wahr(z, "active"))).ToList() ?? [];
    }

    /// <summary>Auswahl (Attribute mit ihren Werten) je Produkt — so ist World-Check in Odoo gelöst.</summary>
    private async Task<Dictionary<int, List<(string Attribut, List<string> Werte)>>> AuswahlAsync()
    {
        var ergebnis = new Dictionary<int, List<(string, List<string>)>>();
        var zeilen = await AllesAsync("product.template.attribute.line", [], ["product_tmpl_id", "attribute_id", "value_ids"]);
        var werte = await AllesAsync("product.attribute.value", [], ["name"]);
        if (zeilen is null || werte is null)
            return ergebnis;
        var namen = werte.ToDictionary(w => Zahl(w, "id") ?? 0, w => Text(w, "name") ?? "?");
        foreach (var z in zeilen)
        {
            if (Many2OneId(z, "product_tmpl_id") is not { } produktId)
                continue;
            (ergebnis.TryGetValue(produktId, out var liste) ? liste : ergebnis[produktId] = []).Add((
                Many2OneLabel(z, "attribute_id") ?? "?",
                Ids(z, "value_ids").Select(id => namen.GetValueOrDefault(id, "?")).ToList()));
        }
        return ergebnis;
    }

    /// <summary>Verwendung je Variante aus allen Auftragszeilen, eingeordnet nach dem Zustand des Auftrags.</summary>
    private async Task<(Dictionary<int, Nutzung> Nutzung, bool Gelesen)> NutzungAsync(List<Variante> varianten)
    {
        var nutzung = new Dictionary<int, Nutzung>();
        var auftragsFelder = await FeldnamenAsync("sale.order");
        if (auftragsFelder is null)
            return (nutzung, false);
        string[] lesen = new[] { "state", "subscription_state", "date_order" }.Where(auftragsFelder.Contains).ToArray();
        var auftraege = await AllesAsync("sale.order", [], lesen);
        var zeilen = await AllesAsync("sale.order.line",
            [new object[] { "display_type", "=", false }], ["order_id", "product_id", "product_uom_qty", "name"]);
        if (auftraege is null || zeilen is null)
            return (nutzung, false);

        var nachId = auftraege.ToDictionary(a => Zahl(a, "id") ?? 0);
        var namen = varianten.ToDictionary(v => v.Id, v => v.Name);
        foreach (var z in zeilen)
        {
            if (Many2OneId(z, "product_id") is not { } varianteId)
                continue;
            var n = nutzung.TryGetValue(varianteId, out var vorhanden) ? vorhanden : nutzung[varianteId] = new Nutzung();
            n.Zeilen++;
            if (Many2OneId(z, "order_id") is { } auftragId && nachId.TryGetValue(auftragId, out var auftrag))
            {
                var status = Text(auftrag, "state");
                if (IstLaufendesAbo(status, Text(auftrag, "subscription_state"))) n.Laufend++;
                else if (IstOffenesAngebot(status)) n.Angebote++;
                var datum = Text(auftrag, "date_order") is { Length: >= 10 } d ? d[..10] : null;
                if (datum is not null && string.CompareOrdinal(datum, n.Zuletzt) > 0) n.Zuletzt = datum;
            }
            if (z.TryGetProperty("product_uom_qty", out var m) && m.ValueKind == JsonValueKind.Number)
            {
                var menge = m.GetDecimal();
                n.MengeMin = n.MengeMin is { } a ? Math.Min(a, menge) : menge;
                n.MengeMax = n.MengeMax is { } b ? Math.Max(b, menge) : menge;
            }
            // Erste Zeile des Positionstexts ist sonst der Produktname — weicht sie ab, wurde von Hand getextet
            var text = (Text(z, "name") ?? "").Split('\n')[0].Trim();
            if (text.Length > 0 && namen.TryGetValue(varianteId, out var name)
                && !text.Contains(OhneNummer(name), StringComparison.OrdinalIgnoreCase)
                && !name.Contains(text, StringComparison.OrdinalIgnoreCase))
                n.AbweichenderText++;
        }
        return (nutzung, true);
    }

    /// <summary>Anzeigename ohne vorangestellte Artikelnummer: „[A-1] Lizenz“ → „Lizenz“.</summary>
    public static string OhneNummer(string anzeigename)
    {
        var ende = anzeigename.StartsWith('[') ? anzeigename.IndexOf("] ", StringComparison.Ordinal) : -1;
        return ende > 0 ? anzeigename[(ende + 2)..] : anzeigename;
    }

    /// <summary>Anzahl Preisregeln je Produkt — nur ob es welche gibt, nie der Preis.</summary>
    private async Task<Dictionary<int, int>?> PreisregelnAsync()
    {
        var zeilen = await AllesAsync("product.pricelist.item", [], ["product_tmpl_id"]);
        return zeilen?.Select(z => Many2OneId(z, "product_tmpl_id")).OfType<int>()
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
    }

    private async Task<HashSet<string>?> FeldnamenAsync(string modell)
    {
        try
        {
            var felder = await odoo.AusfuehrenAsync(modell, "fields_get", [],
                new Dictionary<string, object> { ["attributes"] = new[] { "type" } });
            return felder.ValueKind == JsonValueKind.Object
                ? felder.EnumerateObject().Select(f => f.Name).ToHashSet()
                : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Alle Datensätze seitenweise, auch archivierte; <c>null</c>, wenn Modell oder Feld nicht lesbar ist.</summary>
    private async Task<List<JsonElement>?> AllesAsync(string modell, object[] bedingungen, string[] felder)
    {
        var alle = new List<JsonElement>();
        try
        {
            for (var versatz = 0; ; versatz += Seite)
            {
                var batch = await odoo.AusfuehrenAsync(modell, "search_read", [bedingungen],
                    new Dictionary<string, object>
                    {
                        ["fields"] = felder,
                        ["limit"] = Seite,
                        ["offset"] = versatz,
                        ["order"] = "id",
                        ["context"] = new Dictionary<string, object> { ["active_test"] = false },
                    });
                alle.AddRange(batch.EnumerateArray());
                if (batch.GetArrayLength() < Seite)
                    return alle;
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
