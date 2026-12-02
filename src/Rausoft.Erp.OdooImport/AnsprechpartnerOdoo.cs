using System.Text.Json;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.OdooImport;

public enum AnsprechpartnerSchreibAusgang
{
    /// <summary>Der vorhandene Kontakt wurde geändert.</summary>
    Geschrieben,
    /// <summary>Odoo führt die Angaben bereits — nichts zu tun.</summary>
    SchonEingetragen,
    /// <summary>Ein neuer Kontakt unter der Firma wurde angelegt.</summary>
    Angelegt,
    /// <summary>Unter der Firma gab es die Person schon (gleiche E-Mail-Adresse oder gleicher Name) — sie wurde verknüpft statt doppelt angelegt.</summary>
    Verknuepft,
    /// <summary>Die Firma gibt es in dieser Datenbank nicht (z. B. Testdatenbank älter als der Kunde).</summary>
    FirmaFehlt,
    /// <summary>Unter der Nummer der Firma steht in dieser Datenbank eine andere Firma (Testdatenbank).</summary>
    AndereFirma,
    /// <summary>Den Kontakt gibt es in dieser Datenbank nicht (mehr).</summary>
    KontaktFehlt,
    /// <summary>Der Kontakt hängt in Odoo an einer anderen Firma — er wird nicht angefasst.</summary>
    AndererKontakt,
}

/// <param name="OdooId">Nummer des Kontakts in der Datenbank, in die geschrieben wurde.</param>
/// <param name="NichtGeschrieben">Felder, die sich in dieser Datenbank nicht schreiben ließen (z. B. Anrede nicht zuordenbar).</param>
public record AnsprechpartnerSchreibErgebnis(
    AnsprechpartnerSchreibAusgang Ausgang, int? OdooId = null,
    AnsprechpartnerOdooFeld NichtGeschrieben = AnsprechpartnerOdooFeld.Keine, IReadOnlyList<string>? Hinweise = null)
{
    public bool Erfolg => Ausgang is AnsprechpartnerSchreibAusgang.Geschrieben or AnsprechpartnerSchreibAusgang.SchonEingetragen
        or AnsprechpartnerSchreibAusgang.Angelegt or AnsprechpartnerSchreibAusgang.Verknuepft;
}

/// <summary>
/// Ansprechpartner aus Odoo lesen (für den Import) und nach Odoo schreiben (aus der Kundenakte):
/// einen vorhandenen Kontakt ändern oder einen neuen unter der Firma anlegen. Geschrieben werden
/// nur die Felder, die hier geändert wurden, und nur, wo Odoo etwas anderes führt. Vor dem Anlegen
/// wird unter der Firma nachgesehen, damit keine Person doppelt entsteht. Keine festen
/// Odoo-Nummern: Anreden und Zusatzfelder werden in der jeweiligen Datenbank nachgeschlagen.
/// </summary>
public static class AnsprechpartnerOdoo
{
    private const string Modell = "res.partner";
    public const string VornameFeld = "x_studio_vorname";
    public const string NachnameFeld = "x_studio_nachname";
    public const string AnredeFeld = "x_studio_anrede";
    private const string AnredeAltFeld = "x_title_custom";

    /// <summary>Felder einer Person, die der Import aus Odoo liest.</summary>
    public static readonly string[] LeseFelder =
        ["name", "active", "function", "email", "phone", AnredeFeld, AnredeAltFeld, VornameFeld, NachnameFeld];

    // ---------- Lesen ----------

    /// <summary>
    /// Die Angaben einer Odoo-Person, so wie die Kundenzentrale sie führt (Zuordnung abgestimmt
    /// 2026-08-13): Namen aus den Zusatzfeldern, sonst letztes Wort des Namensfelds = Nachname.
    /// </summary>
    public static AnsprechpartnerOdooWerte Lesen(JsonElement person, int odooId)
    {
        var (vorname, nachname) = Namen(person);
        return new(
            Kuerzen(vorname, AnsprechpartnerRegeln.MaxName),
            Kuerzen(nachname, AnsprechpartnerRegeln.MaxName) ?? $"(ohne Name, Odoo {odooId})",
            Anrede(person),
            Kuerzen(OdooJson.Text(person, "function"), AnsprechpartnerRegeln.MaxPosition),
            Kuerzen(OdooJson.Text(person, "email"), AnsprechpartnerRegeln.MaxEmail),
            Kuerzen(OdooJson.Text(person, "phone"), AnsprechpartnerRegeln.MaxTelefon),
            !person.TryGetProperty("active", out var aktiv) || aktiv.ValueKind != JsonValueKind.False,
            OdooJson.Text(person, "name"));
    }

    private static (string? Vorname, string? Nachname) Namen(JsonElement person)
    {
        var vorname = OdooJson.Text(person, VornameFeld);
        var nachname = OdooJson.Text(person, NachnameFeld);
        if (nachname is not null)
            return (vorname, nachname);

        // Fallback: Namensfeld splitten — letztes Wort = Nachname (abgestimmt)
        var name = OdooJson.Text(person, "name");
        if (name is null)
            return (vorname, null);
        var teile = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return teile.Length <= 1
            ? (vorname, name)
            : (vorname ?? string.Join(' ', teile[..^1]), teile[^1]);
    }

    private static Anrede Anrede(JsonElement person)
    {
        if (OdooJson.Many2OneLabel(person, AnredeFeld) is { } anrede)
            return AnredeAusBezeichnung(anrede)
                   // bisherige Regel für alles Übrige: „Mr…“ = Herr, sonst Frau
                   ?? (anrede.StartsWith("Mr", StringComparison.OrdinalIgnoreCase)
                       ? Domain.Customers.Anrede.Herr
                       : Domain.Customers.Anrede.Frau);

        return OdooJson.Text(person, AnredeAltFeld) switch
        {
            "Mister" => Domain.Customers.Anrede.Herr,
            "Madam" or "Frau" => Domain.Customers.Anrede.Frau,
            _ => Domain.Customers.Anrede.Keine,
        };
    }

    /// <summary>
    /// Anrede aus der Bezeichnung in Odoo — je nach Sprache des Odoo-Benutzers „Herr“/„Frau“ oder
    /// „Mr.“/„Ms.“. <c>null</c> = nicht eindeutig.
    /// </summary>
    public static Anrede? AnredeAusBezeichnung(string? bezeichnung) =>
        OdooPersonenRegeln.Falten(bezeichnung).Trim().TrimEnd('.') switch
        {
            "herr" or "mr" or "mister" => Domain.Customers.Anrede.Herr,
            "frau" or "ms" or "mrs" or "miss" or "madam" => Domain.Customers.Anrede.Frau,
            _ => null,
        };

    // ---------- Schreiben ----------

    /// <summary>
    /// Trägt einen Ansprechpartner am Odoo-Kontakt ein bzw. legt ihn unter der Firma an.
    /// </summary>
    /// <param name="felder">Welche Angaben hier geändert wurden; bei einem neuen Kontakt zählen alle.</param>
    /// <param name="firmaPruefen">Testdatenbank: Sie ist eine ältere Kopie — nur schreiben, wenn unter der Nummer auch dieselbe Firma steht.</param>
    /// <param name="vergebeneKontakte">Odoo-Nummern, die hier schon einem anderen Ansprechpartner gehören — sie werden nie verknüpft.</param>
    public static async Task<AnsprechpartnerSchreibErgebnis> SchreibenAsync(
        IOdooAufruf odoo, Ansprechpartner ap, int firmaOdooId, string firmenname, AnsprechpartnerOdooFeld felder,
        bool firmaPruefen, IReadOnlyCollection<int> vergebeneKontakte)
    {
        var hinweise = new List<string>();
        var nichtGeschrieben = AnsprechpartnerOdooFeld.Keine;

        // Firma: Es muss sie in dieser Datenbank geben
        var firma = (await SuchenAsync(odoo, [Bedingung("id", "=", firmaOdooId)], ["id", "name"], 1)).FirstOrDefault();
        if (firma.ValueKind != JsonValueKind.Object)
            return new(AnsprechpartnerSchreibAusgang.FirmaFehlt);
        if (firmaPruefen && !GleicherName(OdooJson.Text(firma, "name"), firmenname))
            return new(AnsprechpartnerSchreibAusgang.AndereFirma);

        // Zusatzfelder dieser Datenbank
        var schema = await odoo.AusfuehrenAsync(Modell, "fields_get",
            [new[] { VornameFeld, NachnameFeld, AnredeFeld }],
            new Dictionary<string, object> { ["attributes"] = new[] { "type", "relation", "readonly" } });
        bool Schreibbar(string feld) =>
            schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty(feld, out var f) && !OdooJson.Wahr(f, "readonly");
        string[] lesen = ["id", "name", "email", "phone", "function", "active", "parent_id",
            .. new[] { VornameFeld, NachnameFeld, AnredeFeld }.Where(f => schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty(f, out _))];

        // Kontakt: der bekannte — oder nachsehen, ob es die Person unter der Firma schon gibt
        JsonElement? kontakt = null;
        var verknuepft = false;
        if (ap.OdooId is { } bekannt)
        {
            var treffer = (await SuchenAsync(odoo, [Bedingung("id", "=", bekannt)], lesen, 1)).FirstOrDefault();
            if (treffer.ValueKind != JsonValueKind.Object)
                return new(AnsprechpartnerSchreibAusgang.KontaktFehlt);
            if (OdooJson.Many2OneId(treffer, "parent_id") != firmaOdooId)
                return new(AnsprechpartnerSchreibAusgang.AndererKontakt);
            kontakt = treffer;
        }
        else
        {
            var kinder = (await SuchenAsync(odoo,
                    [Bedingung("parent_id", "=", firmaOdooId), Bedingung("is_company", "=", false), Bedingung("type", "=", "contact")],
                    lesen, 500))
                .Where(k => !vergebeneKontakte.Contains(k.GetProperty("id").GetInt32()))
                .ToList();
            var werte = new AnsprechpartnerOdooWerte(ap.Vorname, ap.Nachname, ap.Anrede, ap.Position, ap.Email, ap.TelefonFestnetz, ap.Aktiv);
            kontakt = SchonVorhanden(kinder, werte);
            verknuepft = kontakt is not null;
            felder = AnsprechpartnerOdooFeld.Alle;
        }

        // Nur schreiben, was hier geändert wurde und in Odoo anders steht
        var schreiben = new Dictionary<string, object?>();
        var neu = kontakt is null;
        void Text(string feld, string? soll)
        {
            if (neu ? soll is not null : !string.Equals(OdooJson.Text(kontakt!.Value, feld), soll, StringComparison.Ordinal))
                schreiben[feld] = (object?)soll ?? false;
        }
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Name))
        {
            Text("name", AnsprechpartnerRegeln.OdooName(ap));
            if (Schreibbar(VornameFeld))
                Text(VornameFeld, ap.Vorname);
            if (Schreibbar(NachnameFeld))
                Text(NachnameFeld, ap.Nachname);
        }
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Anrede))
        {
            var istId = neu ? null : OdooJson.Many2OneId(kontakt!.Value, AnredeFeld);
            if (!Schreibbar(AnredeFeld))
            {
                if (ap.Anrede != Domain.Customers.Anrede.Keine)
                {
                    nichtGeschrieben |= AnsprechpartnerOdooFeld.Anrede;
                    hinweise.Add("Das Feld für die Anrede gibt es in dieser Odoo-Datenbank nicht oder es ist schreibgeschützt — die Anrede wurde nicht geschrieben.");
                }
            }
            else if (ap.Anrede == Domain.Customers.Anrede.Keine)
            {
                if (istId is not null)
                    schreiben[AnredeFeld] = false;
            }
            else if (await AnredeIdAsync(odoo, schema, ap.Anrede) is { } sollId)
            {
                if (istId != sollId)
                    schreiben[AnredeFeld] = sollId;
            }
            else
            {
                nichtGeschrieben |= AnsprechpartnerOdooFeld.Anrede;
                hinweise.Add("In dieser Odoo-Datenbank ließ sich die Anrede (Herr/Frau) nicht zuordnen — sie wurde nicht geschrieben.");
            }
        }
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Position))
            Text("function", ap.Position);
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Email)
            && (neu || !string.Equals(OdooJson.Text(kontakt!.Value, "email"), ap.Email, StringComparison.OrdinalIgnoreCase)))
            Text("email", ap.Email);
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Telefon))
            Text("phone", ap.TelefonFestnetz);
        if (felder.HasFlag(AnsprechpartnerOdooFeld.Aktiv)
            && (neu ? !ap.Aktiv : OdooJson.Wahr(kontakt!.Value, "active") != ap.Aktiv))
            schreiben["active"] = ap.Aktiv;

        if (neu)
        {
            schreiben["parent_id"] = firmaOdooId;
            schreiben["type"] = "contact";
            var id = Nummer(await odoo.AusfuehrenAsync(Modell, "create", [schreiben]));
            return new(AnsprechpartnerSchreibAusgang.Angelegt, id, nichtGeschrieben, hinweise);
        }

        var kontaktId = kontakt!.Value.GetProperty("id").GetInt32();
        if (schreiben.Count > 0)
            await odoo.AusfuehrenAsync(Modell, "write", [new[] { kontaktId }, schreiben]);
        return new(
            verknuepft ? AnsprechpartnerSchreibAusgang.Verknuepft
            : schreiben.Count > 0 ? AnsprechpartnerSchreibAusgang.Geschrieben
            : AnsprechpartnerSchreibAusgang.SchonEingetragen,
            kontaktId, nichtGeschrieben, hinweise);
    }

    /// <summary>
    /// Gibt es die Person unter der Firma schon? Gleiche E-Mail-Adresse gilt (bei mehreren die
    /// mit gleichem Namen); ohne E-Mail auf einer der beiden Seiten der gleiche Vor- und Nachname.
    /// Mehrdeutiges wird nicht verknüpft.
    /// </summary>
    private static JsonElement? SchonVorhanden(List<JsonElement> kinder, AnsprechpartnerOdooWerte gesucht)
    {
        var personen = kinder.Select(k => (Satz: k, Werte: Lesen(k, k.GetProperty("id").GetInt32()))).ToList();
        bool GleicherMensch(AnsprechpartnerOdooWerte w) =>
            string.Equals(w.Vorname ?? "", gesucht.Vorname ?? "", StringComparison.OrdinalIgnoreCase)
            && string.Equals(w.Nachname, gesucht.Nachname, StringComparison.OrdinalIgnoreCase);

        if (gesucht.Email is { } email)
        {
            var gleicheMail = personen.Where(p => string.Equals(p.Werte.Email, email, StringComparison.OrdinalIgnoreCase)).ToList();
            if (gleicheMail.Count > 0)
            {
                var mitNamen = gleicheMail.Where(p => GleicherMensch(p.Werte)).ToList();
                return mitNamen.Count >= 1 ? mitNamen[0].Satz : gleicheMail.Count == 1 ? gleicheMail[0].Satz : null;
            }
        }
        var gleicherName = personen.Where(p => GleicherMensch(p.Werte) && (p.Werte.Email is null || gesucht.Email is null)).ToList();
        return gleicherName.Count == 1 ? gleicherName[0].Satz : null;
    }

    /// <summary>Nummer der Anrede in dieser Datenbank — nachgeschlagen über ihre Bezeichnung.</summary>
    private static async Task<int?> AnredeIdAsync(IOdooAufruf odoo, JsonElement schema, Anrede anrede)
    {
        if (OdooJson.Text(schema.GetProperty(AnredeFeld), "relation") is not { } anredeModell)
            return null;
        var anreden = await odoo.AusfuehrenAsync(anredeModell, "search_read", [Array.Empty<object>()],
            new Dictionary<string, object> { ["fields"] = new[] { "id", "display_name" }, ["limit"] = 50, ["order"] = "id" });
        if (anreden.ValueKind != JsonValueKind.Array)
            return null;
        var passend = anreden.EnumerateArray()
            .Where(a => AnredeAusBezeichnung(OdooJson.Text(a, "display_name")) == anrede)
            .Select(a => a.GetProperty("id").GetInt32()).ToList();
        return passend.Count == 1 ? passend[0] : null;
    }

    private static async Task<List<JsonElement>> SuchenAsync(IOdooAufruf odoo, object[] bedingungen, string[] felder, int limit)
    {
        var treffer = await odoo.AusfuehrenAsync(Modell, "search_read", [bedingungen],
            new Dictionary<string, object>
            {
                ["fields"] = felder,
                ["limit"] = limit,
                ["order"] = "id",
                // auch in Odoo archivierte Kontakte finden
                ["context"] = new Dictionary<string, object> { ["active_test"] = false },
            });
        return treffer.ValueKind == JsonValueKind.Array ? [.. treffer.EnumerateArray()] : [];
    }

    private static object[] Bedingung(string feld, string vergleich, object wert) => [feld, vergleich, wert];

    /// <summary>Odoo liefert die Nummer eines neuen Datensatzes als Zahl oder als Liste mit einer Zahl.</summary>
    private static int Nummer(JsonElement ergebnis) => ergebnis.ValueKind switch
    {
        JsonValueKind.Number => ergebnis.GetInt32(),
        JsonValueKind.Array when ergebnis.GetArrayLength() > 0 && ergebnis[0].ValueKind == JsonValueKind.Number => ergebnis[0].GetInt32(),
        _ => throw new JsonException("Odoo hat keine Nummer geliefert."),
    };

    private static bool GleicherName(string? a, string? b) =>
        string.Equals(Normal(a), Normal(b), StringComparison.OrdinalIgnoreCase);

    private static string Normal(string? text) =>
        string.Join(' ', (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string? Kuerzen(string? text, int max) =>
        text is null ? null : text.Length <= max ? text : text[..max];
}
