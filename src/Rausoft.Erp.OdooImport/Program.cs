using System.Text.Json;
using Rausoft.Erp.OdooImport;

// Ziel-Instanz: --db "<Connection String>" und --schluessel "<Ordner>" richten das
// Tool auf eine bestimmte Instanz (z. B. das Testsystem); ohne Optionen gelten die
// Umgebungsvariablen KUNDENZENTRALE_DB / KUNDENZENTRALE_SCHLUESSEL bzw. der Standard.
ImportUmgebung.DbOption = Option("--db");
ImportUmgebung.SchluesselOption = Option("--schluessel");
Console.WriteLine($"Kundenzentrale-Datenbank: {ImportUmgebung.ZielText()}");

// Modus "produktiv-reset": Geschäftsdaten der Testphase löschen, Administration und
// Wiki bleiben (DEPLOYMENT.md). Ohne --ausfuehren nur Vorschau; das Löschen verlangt
// zusätzlich --bestaetigen <Datenbankname>. Braucht kein Odoo.
if (args.Contains("produktiv-reset"))
{
    return await new ProduktivReset(args.Contains("--ausfuehren"), Option("--bestaetigen")).AusfuehrenAsync();
}

// Modus "vertragsscan": Bestand der Vertragsdateien aus dem Ablageverzeichnis
// erfassen (braucht kein Odoo, nur DB + Dateizugriff). --dry-run = nur Bericht.
if (args.Contains("vertragsscan"))
{
    await new VertragsBestandScanner(dryRun: args.Contains("--dry-run")).AusfuehrenAsync();
    return 0;
}

// Zugangsdaten: bevorzugt aus der Kundenzentrale (Administration →
// Odoo-Anbindung; API-Key verschlüsselt), ersatzweise aus Umgebungsvariablen —
// nie aus Dateien. Modus "zugangstest" prüft nur die Auflösung.
var zugang = await OdooZugang.ErmittelnAsync(ausgabe: args.Contains("zugangstest"));
if (args.Contains("zugangstest"))
{
    if (zugang is null)
        return 1;
    // Anmeldung wirklich versuchen — zeigt, ob der hinterlegte Key bei Odoo gültig ist
    try
    {
        var testUid = await new OdooClient(zugang.Url, zugang.Db, zugang.Benutzer, zugang.ApiKey).AnmeldenAsync();
        Console.WriteLine($"  Anmeldung:   erfolgreich (uid {testUid})");
        return 0;
    }
    catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException)
    {
        Console.WriteLine($"  Anmeldung:   FEHLGESCHLAGEN — {ex.Message}");
        return 1;
    }
}
if (zugang is null)
{
    Console.Error.WriteLine("Odoo-Zugangsdaten unvollständig. In der Kundenzentrale unter " +
        "Administration → Odoo-Anbindung pflegen (oder Umgebungsvariablen ODOO_URL, " +
        "ODOO_DB, ODOO_BENUTZER, ODOO_API_KEY setzen). Diagnose: Modus 'zugangstest'.");
    return 1;
}
var benutzer = zugang.Benutzer;
var odoo = new OdooClient(zugang.Url, zugang.Db, benutzer, zugang.ApiKey);

// Modus "import": Kontakte übernehmen (mit --dry-run nur Vorschau).
// Modus "abos": Abonnements + Lizenzen übernehmen, Laufzeiten anreichern.
// Modus "chatter": Chatter-Analyse (nur lesen) — ohne --kunde Gesamtüberblick,
//   mit --kunde <KundenNr|Odoo-ID|Name> Chronologie eines Beispielkunden mit
//   Filterentscheidung; --ausgabe <Datei> schreibt den Bericht zusätzlich als Datei.
// Ohne Argumente läuft die Analyse (Verbindungstest + Datenprofil).
// Modus "chatter-import": Chatter in die Kunden-Timeline übernehmen — alle Nachrichten mit
//   Stufe aus ChatterFilter, Anhänge als Verweis auf Odoo. --dry-run = nur Bericht,
//   --kunde <KundenNr|Odoo-ID> = nur ein Kunde, --anhaenge-laden = Dateien zusätzlich in die Dokumentablage (Archiv).
// Modus "anhangtest <ir.attachment-Id>": Diagnose, ob ein Odoo-Anhang per RPC lesbar ist
// (Metadaten + Inhalt); schreibt keine Datei.
if (args.Contains("anhangtest"))
{
    if (!int.TryParse(Option("anhangtest"), out var anhangId))
    {
        Console.Error.WriteLine("Aufruf: anhangtest <ir.attachment-Id>");
        return 1;
    }
    var meta = await odoo.AusfuehrenAsync("ir.attachment", "read", [new[] { anhangId }],
        new Dictionary<string, object> { ["fields"] = new[] { "name", "mimetype", "file_size", "res_model", "res_id", "type" } });
    Console.WriteLine($"Metadaten: {meta.GetRawText()}");
    try
    {
        var bytes = await ChatterImporter.AnhangInhaltLadenAsync(odoo, anhangId);
        Console.WriteLine($"Inhalt: {bytes.Length} Bytes" +
            (bytes.Length >= 4 ? $", Anfang {Convert.ToHexString(bytes[..4])}" : ""));
        return 0;
    }
    catch (InvalidOperationException ex)
    {
        Console.WriteLine($"Inhalt NICHT lesbar: {ex.Message}");
        return 1;
    }
}
// Modus "mahn-analyse": prüft, ob und über welche Felder Odoo den Mahnstatus hergibt
// (für die Zahlungswarnung in der Kundenakte) — nur lesen, ohne Kundennamen und Beträge.
if (args.Contains("mahn-analyse"))
{
    await new MahnAnalyse(odoo).AusfuehrenAsync();
    return 0;
}
// Modus "produkt-analyse": Produktstamm mit Auswahlwerten und tatsächlicher Verwendung
// (laufende Abos, offene Angebote, nie verwendet) — nur lesen, ohne Preise und Kundennamen.
// --ausgabe <Datei> schreibt den Bericht zusätzlich als Datei.
if (args.Contains("produkt-analyse"))
{
    if (Option("--ausgabe") is { } datei)
    {
        await using var bericht = new StringWriter();
        await new ProduktAnalyse(odoo, bericht).AusfuehrenAsync();
        Console.Write(bericht.ToString());
        await File.WriteAllTextAsync(datei, bericht.ToString());
    }
    else
        await new ProduktAnalyse(odoo).AusfuehrenAsync();
    return 0;
}
// Modus "anfragen-analyse": zählt, was Odoo zu früheren Website-Anfragen enthält
// (Verkaufschancen mit Formular- und Herkunftsfeldern) — nur lesen.
if (args.Contains("anfragen-analyse"))
{
    await new AnfragenAnalyse(odoo).AusfuehrenAsync();
    return 0;
}
// Modus "anfragen-import": übernimmt die als Website-Anfrage erkennbaren Verkaufschancen
// in die Kundenzentrale (Odoo nur lesen); mit --dry-run wird nichts gespeichert.
if (args.Contains("anfragen-import"))
{
    await new AnfragenImporter(odoo, dryRun: args.Contains("--dry-run")).AusfuehrenAsync();
    return 0;
}
// Modus "chancen-import": übernimmt die offenen Verkaufschancen mit Stufe, Verkäufer und
// geplanten Aktivitäten in die Pipeline (Odoo nur lesen); mit --dry-run wird nichts gespeichert.
if (args.Contains("chancen-import"))
{
    await new VerkaufschancenImporter(odoo, dryRun: args.Contains("--dry-run")).AusfuehrenAsync();
    return 0;
}
if (args.Contains("chatter-import"))
{
    await new ChatterImporter(odoo, dryRun: args.Contains("--dry-run"), nurKunde: Option("--kunde"),
        anhaengeLaden: args.Contains("--anhaenge-laden")).AusfuehrenAsync();
    return 0;
}
if (args.Contains("chatter"))
{
    await new ChatterAnalyse(odoo, Option("--kunde"), Option("--ausgabe")).AusfuehrenAsync();
    return 0;
}
if (args.Contains("import"))
{
    await new OdooImporter(odoo, dryRun: args.Contains("--dry-run")).AusfuehrenAsync();
    return 0;
}
if (args.Contains("abos"))
{
    await new AboImporter(odoo, dryRun: args.Contains("--dry-run")).AusfuehrenAsync();
    return 0;
}

// Schritt 1: Verbindung + Version
var version = await odoo.VersionAsync();
Console.WriteLine($"Odoo erreichbar: Version {version.GetValueOrDefault("server_version")}");

var uid = await odoo.AnmeldenAsync();
Console.WriteLine($"Angemeldet als uid {uid} ({benutzer})");

// Schritt 2: Überblick über die Kontakte (res.partner)
var firmenAnzahl = await odoo.AusfuehrenAsync("res.partner", "search_count",
    [new object[] { new object[] { "is_company", "=", true } }]);
Console.WriteLine($"Firmen (is_company=true): {firmenAnzahl.GetInt32()}");

var personenAnzahl = await odoo.AusfuehrenAsync("res.partner", "search_count",
    [new object[] { new object[] { "is_company", "=", false } }]);
Console.WriteLine($"Personen/Kontakte:       {personenAnzahl.GetInt32()}");

// Schritt 2b: Wie erkennen wir echte Kunden? Ränge + Abos + Adressstruktur
async Task<int> Zaehlen(string modell, object[] domain)
{
    try
    {
        var n = await odoo.AusfuehrenAsync(modell, "search_count", [domain]);
        return n.GetInt32();
    }
    catch (InvalidOperationException)
    {
        return -1; // Modell/Feld existiert nicht
    }
}

Console.WriteLine($"Firmen mit customer_rank>0 (je als Kunde fakturiert): " +
    await Zaehlen("res.partner", [new object[] { "is_company", "=", true }, new object[] { "customer_rank", ">", 0 }]));
Console.WriteLine($"Firmen mit supplier_rank>0 (Lieferanten):            " +
    await Zaehlen("res.partner", [new object[] { "is_company", "=", true }, new object[] { "supplier_rank", ">", 0 }]));
Console.WriteLine($"Aktive Abos (sale.subscription):                     " +
    await Zaehlen("sale.subscription", []));
Console.WriteLine($"Abo-Aufträge (sale.order mit is_subscription):       " +
    await Zaehlen("sale.order", [new object[] { "is_subscription", "=", true }]));
Console.WriteLine($"Adress-Kinder mit type=invoice:                      " +
    await Zaehlen("res.partner", [new object[] { "type", "=", "invoice" }]));
Console.WriteLine($"Personen mit Firma (parent_id gesetzt):              " +
    await Zaehlen("res.partner", [new object[] { "is_company", "=", false }, new object[] { "parent_id", "!=", false }]));

// Welche res.partner-Felder gibt es in dieser Odoo-Version überhaupt?
// (Odoo 19 hat z. B. 'title' entfernt — wichtig für die Anrede-Zuordnung.)
var felder = await odoo.AusfuehrenAsync("res.partner", "fields_get", [],
    new Dictionary<string, object> { ["attributes"] = new[] { "type" } });
var interessant = new[] { "title", "anrede", "salut", "gender", "function", "mobile", "ref", "vat", "lang", "comment", "user_id", "category", "active", "type", "customer", "child", "kunde", "nummer", "x_" };
var vorhandene = felder.EnumerateObject()
    .Where(p => interessant.Any(i => p.Name.Contains(i, StringComparison.OrdinalIgnoreCase)))
    .Select(p => $"{p.Name} ({p.Value.GetProperty("type").GetString()})")
    .OrderBy(n => n);
Console.WriteLine();
Console.WriteLine("Relevante vorhandene res.partner-Felder: " + string.Join(", ", vorhandene));

// Stichprobe Personen: welche Felder sind für Ansprechpartner gepflegt?
var personen = await odoo.AusfuehrenAsync("res.partner", "search_read",
    [new object[] { new object[] { "is_company", "=", false }, new object[] { "parent_id", "!=", false }, new object[] { "function", "!=", false } }],
    new Dictionary<string, object>
    {
        ["fields"] = new[] { "id", "name", "x_studio_anrede", "x_title_custom", "function", "email", "phone", "parent_id", "type" },
        ["limit"] = 5,
        ["order"] = "id desc",
    });
Console.WriteLine();
Console.WriteLine("Stichprobe Ansprechpartner (mit Funktion, neueste zuerst):");
Console.WriteLine(JsonSerializer.Serialize(personen, new JsonSerializerOptions { WriteIndented = true }));

// Schritt 3: Stichprobe, um die tatsächlich gepflegten Felder zu sehen
var stichprobe = await odoo.AusfuehrenAsync("res.partner", "search_read",
    [new object[] { new object[] { "is_company", "=", true } }],
    new Dictionary<string, object>
    {
        ["fields"] = new[] { "id", "name", "ref", "l10n_de_datev_identifier_customer", "vat", "email", "phone", "street", "zip", "city", "country_id", "category_id", "user_id", "lang", "active" },
        ["limit"] = 5,
        ["order"] = "id",
    });

Console.WriteLine();
Console.WriteLine("Stichprobe (erste 5 Firmen):");
Console.WriteLine(JsonSerializer.Serialize(stichprobe, new JsonSerializerOptions { WriteIndented = true }));

// Anrede-Werteliste (Custom-Feld x_studio_anrede, many2one)
var anreden = await odoo.AusfuehrenAsync("res.partner", "formatted_read_group",
    [
        new object[] { },                    // domain: alle (auch leer, um den Anteil ohne Anrede zu sehen)
        new object[] { "x_studio_anrede" },  // groupby
        new object[] { "__count" },          // aggregates
    ]);
Console.WriteLine();
Console.WriteLine("Anrede-Verteilung (x_studio_anrede):");
foreach (var gruppe in anreden.EnumerateArray())
{
    var wert = gruppe.GetProperty("x_studio_anrede");
    var anzeige = wert.ValueKind == JsonValueKind.Array ? wert[1].GetString() : "(leer)";
    Console.WriteLine($"  {anzeige}: {gruppe.GetProperty("__count").GetInt32()}");
}

// Namensstruktur der Personen: nur Nachname oder "Vorname Nachname"?
Console.WriteLine();
Console.WriteLine($"Personen mit Leerzeichen im Namen (vermutlich Vor+Nachname): " +
    await Zaehlen("res.partner", [new object[] { "is_company", "=", false }, new object[] { "name", "like", "% %" }]));
Console.WriteLine($"Archivierte Firmen (active=false):  " +
    await Zaehlen("res.partner", [new object[] { "is_company", "=", true }, new object[] { "active", "=", false }]));
Console.WriteLine($"Firmen mit x_title_custom gesetzt:  " +
    await Zaehlen("res.partner", [new object[] { "x_title_custom", "!=", false }]));

var titel = await odoo.AusfuehrenAsync("res.partner", "formatted_read_group",
    [
        new object[] { new object[] { "x_title_custom", "!=", false } },
        new object[] { "x_title_custom" },
        new object[] { "__count" },
    ]);
Console.WriteLine();
Console.WriteLine("Werte in x_title_custom:");
foreach (var gruppe in titel.EnumerateArray())
{
    var wert = gruppe.GetProperty("x_title_custom");
    var anzeige = wert.ValueKind == JsonValueKind.Array ? wert[1].GetString() : wert.ToString();
    Console.WriteLine($"  {anzeige}: {gruppe.GetProperty("__count").GetInt32()}");
}

// Profil der rausoft-Studio-Felder: Füllgrade
Console.WriteLine();
Console.WriteLine("Füllgrade der Studio-Felder (Anzahl != leer):");
string[] studioFelder =
[
    "x_studio_kundenr", "x_studio_vorname", "x_studio_nachname", "x_studio_titel",
    "x_studio_name_komplett", "x_studio_hosting", "x_studio_vertriebspartner",
    "x_studio_e_mail_rechnungen", "x_studio_hauptansprechpartner",
    "x_studio_technischer_ansprechpartner", "x_studio_lizenzen", "x_studio_wartung",
    "x_studio_sanktionslisten", "x_studio_blocked", "x_studio_firmenname",
];
foreach (var feld in studioFelder)
{
    Console.WriteLine($"  {feld}: {await Zaehlen("res.partner", [new object[] { feld, "!=", false }])}");
}

// Werteverteilungen für Auswahlfelder
foreach (var feld in new[] { "x_studio_hosting", "x_studio_vertriebspartner" })
{
    var gruppen = await odoo.AusfuehrenAsync("res.partner", "formatted_read_group",
        [
            new object[] { new object[] { feld, "!=", false } },
            new object[] { feld },
            new object[] { "__count" },
        ]);
    Console.WriteLine();
    Console.WriteLine($"Werte in {feld}:");
    foreach (var gruppe in gruppen.EnumerateArray())
    {
        var wert = gruppe.GetProperty(feld);
        var anzeige = wert.ValueKind == JsonValueKind.Array ? wert[1].GetString() : wert.ToString();
        Console.WriteLine($"  {anzeige}: {gruppe.GetProperty("__count").GetInt32()}");
    }
}

// Stichprobe Kundennummern-Format
var kundenNummern = await odoo.AusfuehrenAsync("res.partner", "search_read",
    [new object[] { new object[] { "x_studio_kundenr", "!=", false } }],
    new Dictionary<string, object>
    {
        ["fields"] = new[] { "id", "name", "x_studio_kundenr" },
        ["limit"] = 10,
        ["order"] = "id",
    });
Console.WriteLine();
Console.WriteLine("Stichprobe KundenNr:");
foreach (var k in kundenNummern.EnumerateArray())
{
    Console.WriteLine($"  {k.GetProperty("x_studio_kundenr")} — {k.GetProperty("name")}");
}

Console.WriteLine();
Console.WriteLine("Verbindungstest erfolgreich. Nächster Schritt: Feld-Zuordnung festlegen, dann Import.");
return 0;

// Wert hinter einer Option, z. B. --kunde 12345
string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
