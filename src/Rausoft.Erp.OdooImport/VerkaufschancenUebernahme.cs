using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;
using static Rausoft.Erp.OdooImport.OdooJson;

namespace Rausoft.Erp.OdooImport;

public record OdooStufe(int Id, string Name, int Reihenfolge, bool Gewonnen);

public record OdooBenutzer(int Id, string Name, string? Login);

/// <summary>Offene Verkaufschance aus Odoo (crm.lead), Kontaktangaben schon zusammengeführt.</summary>
public record OdooChance(
    int Id,
    string? Name,
    /// <summary>„lead“ (noch nicht qualifiziert) oder „opportunity“; leer, wenn Odoo das Feld nicht kennt.</summary>
    string? Typ,
    /// <summary>Firma des Kontakts in Odoo (res.partner) — darüber findet sich der Kunde.</summary>
    int? FirmaOdooId,
    string? Firma,
    string? Kontakt,
    string? Email,
    string? Telefon,
    int? StufeId,
    int? BenutzerId,
    DateTime? AngelegtUtc,
    DateTime? StufeSeitUtc,
    string? WonStatus);

/// <summary>Geplante Aktivität an einer Verkaufschance (mail.activity).</summary>
public record OdooChanceAktivitaet(
    int Id, int LeadId, string? Art, string? Titel, string? Notiz, DateOnly? Faellig, int? BenutzerId, string? BenutzerName);

public record OdooPipeline(
    List<OdooStufe> Stufen, List<OdooChance> Chancen, List<OdooChanceAktivitaet> Aktivitaeten, Dictionary<int, OdooBenutzer> Benutzer);

/// <summary>
/// Einmalige Übernahme der offenen Verkaufschancen aus Odoo in die Pipeline der Kundenzentrale
/// (ANFORDERUNGEN.md, „Umstellung von Angebot, Abo und Rechnung“, MP 15.12.2026): Stufen,
/// Verkäufer und geplante Aktivitäten. Odoo wird nur gelesen.
/// </summary>
public static class VerkaufschancenUebernahme
{
    private const int Seitengroesse = 500;

    /// <summary>
    /// Übernommen wird, was in Odoo in der Pipeline offen ist: aktive Verkaufschancen (verlorene
    /// sind archiviert und kommen gar nicht erst), nicht gewonnen, kein unqualifizierter Lead.
    /// </summary>
    public static bool IstOffeneChance(OdooChance c, IReadOnlyDictionary<int, OdooStufe> stufen) =>
        c.Typ != "lead"
        && !string.Equals(c.WonStatus, "won", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(c.WonStatus, "lost", StringComparison.OrdinalIgnoreCase)
        && !(c.StufeId is { } s && stufen.TryGetValue(s, out var stufe) && stufe.Gewonnen);

    /// <summary>Mitarbeiter zum Odoo-Benutzer: über die Anmelde-Adresse, ersatzweise über den Namen.</summary>
    public static Mitarbeiter? MitarbeiterZu(OdooBenutzer? benutzer, IReadOnlyCollection<Mitarbeiter> mitarbeiter) =>
        benutzer is null ? null : mitarbeiter.FirstOrDefault(m =>
            (benutzer.Login is not null && m.Email.Equals(benutzer.Login, StringComparison.OrdinalIgnoreCase))
            || m.Anzeigename.Equals(benutzer.Name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Die Standard-Stufen stehen noch unberührt da (nichts umbenannt, nichts aus Odoo, keine
    /// Chance) — dann ersetzen die Stufen aus Odoo sie, statt sich daneben zu stellen.
    /// </summary>
    public static bool NurUnberuehrteStandardStufen(IReadOnlyCollection<VerkaufsStufe> stufen, bool chancenVorhanden) =>
        !chancenVorhanden && stufen.Count > 0 && stufen.All(s => s.OdooId is null)
        && stufen.Select(s => s.Name).Order().SequenceEqual(VerkaufschancenRegeln.StandardStufen.Order());

    public static string Titel(OdooChance c) =>
        c.Name is { Length: > 0 } name
            ? (name.Length <= VerkaufschancenRegeln.MaxTitel ? name : name[..VerkaufschancenRegeln.MaxTitel])
            : VerkaufschancenRegeln.TitelVorschlag(null, c.Firma, c.Kontakt);

    // ---- Lesen aus Odoo ----

    public static async Task<OdooPipeline> LesenAsync(IOdooAufruf odoo)
    {
        var stufen = (await SuchenAsync(odoo, "crm.stage", [], ["name", "sequence", "is_won"]))
            .Select(s => new OdooStufe(s.GetProperty("id").GetInt32(), Text(s, "name") ?? "?", Zahl(s, "sequence") ?? 0, Wahr(s, "is_won")))
            .OrderBy(s => s.Reihenfolge).ThenBy(s => s.Id).ToList();

        // Ohne active_test = false liefert Odoo nur aktive — verlorene Verkaufschancen sind archiviert
        var leads = await SuchenAsync(odoo, "crm.lead", [],
        [
            "name", "type", "partner_id", "partner_name", "contact_name", "email_from", "phone",
            "stage_id", "user_id", "create_date", "date_last_stage_update", "won_status",
        ]);

        var partnerIds = leads.Select(l => Many2OneId(l, "partner_id")).OfType<int>().Distinct().ToList();
        var partner = new Dictionary<int, (int? FirmaId, string? FirmaName, string? Name, bool IstFirma, string? Email, string? Telefon)>();
        foreach (var teil in partnerIds.Chunk(Seitengroesse))
            foreach (var p in await SuchenAsync(odoo, "res.partner", [new object[] { "id", "in", teil }],
                         ["name", "is_company", "commercial_partner_id", "parent_id", "email", "phone"]))
            {
                var id = p.GetProperty("id").GetInt32();
                var istFirma = Wahr(p, "is_company");
                var feld = p.TryGetProperty("commercial_partner_id", out _) ? "commercial_partner_id" : "parent_id";
                var firmaId = istFirma ? id : Many2OneId(p, feld);
                // Eine Privatperson ohne Firma ist ihr eigener „commercial partner“ — das ist keine Firma
                if (!istFirma && firmaId == id)
                    firmaId = null;
                partner[id] = (firmaId, istFirma ? Text(p, "name") : firmaId is null ? null : Many2OneLabel(p, feld),
                    Text(p, "name"), istFirma, Text(p, "email"), Text(p, "phone"));
            }

        var chancen = leads.Select(l =>
        {
            var p = Many2OneId(l, "partner_id") is { } pid && partner.TryGetValue(pid, out var gefunden) ? gefunden : default;
            return new OdooChance(
                l.GetProperty("id").GetInt32(), Text(l, "name"), Text(l, "type"),
                p.FirmaId, Text(l, "partner_name") ?? p.FirmaName,
                Text(l, "contact_name") ?? (p is { IstFirma: false } ? p.Name : null),
                AnfragenUebernahme.EmailAdresse(Text(l, "email_from") ?? p.Email),
                Text(l, "phone") ?? p.Telefon,
                Many2OneId(l, "stage_id"), Many2OneId(l, "user_id"),
                ZeitpunktUtc(l, "create_date"), ZeitpunktUtc(l, "date_last_stage_update"), Text(l, "won_status"));
        }).ToList();

        var aktivitaeten = new List<OdooChanceAktivitaet>();
        foreach (var teil in chancen.Select(c => c.Id).Chunk(Seitengroesse))
            aktivitaeten.AddRange((await SuchenAsync(odoo, "mail.activity",
                    [new object[] { "res_model", "=", "crm.lead" }, new object[] { "res_id", "in", teil }],
                    ["res_id", "activity_type_id", "summary", "note", "date_deadline", "user_id"]))
                .Select(a => new OdooChanceAktivitaet(
                    a.GetProperty("id").GetInt32(), Zahl(a, "res_id") ?? 0, Many2OneLabel(a, "activity_type_id"),
                    Text(a, "summary"), Text(a, "note"),
                    DateOnly.TryParseExact(Text(a, "date_deadline"), "yyyy-MM-dd", out var faellig) ? faellig : null,
                    Many2OneId(a, "user_id"), Many2OneLabel(a, "user_id"))));

        var benutzer = (await SuchenAsync(odoo, "res.users", [], ["name", "login"]))
            .Select(b => new OdooBenutzer(b.GetProperty("id").GetInt32(), Text(b, "name") ?? "?", Text(b, "login")))
            .ToDictionary(b => b.Id);

        return new OdooPipeline(stufen, chancen, aktivitaeten, benutzer);
    }

    /// <summary>
    /// search_read über alle Seiten; gelesen werden nur die Felder, die es in dieser Odoo-Datenbank
    /// gibt — ein unbekanntes Feld in der Abfrage wäre ein Odoo-Fehler.
    /// </summary>
    private static async Task<List<JsonElement>> SuchenAsync(IOdooAufruf odoo, string modell, object[] bedingungen, string[] gewuenscht)
    {
        var schema = await odoo.AusfuehrenAsync(modell, "fields_get", [],
            new Dictionary<string, object> { ["attributes"] = new[] { "type" } });
        var felder = schema.ValueKind == JsonValueKind.Object
            ? gewuenscht.Where(f => schema.TryGetProperty(f, out _)).ToArray()
            : gewuenscht;

        var alle = new List<JsonElement>();
        var gesehen = new HashSet<int>();
        for (var versatz = 0; ; versatz += Seitengroesse)
        {
            var seite = await odoo.AusfuehrenAsync(modell, "search_read", [bedingungen],
                new Dictionary<string, object>
                {
                    ["fields"] = felder, ["limit"] = Seitengroesse, ["offset"] = versatz, ["order"] = "id asc",
                });
            var neu = seite.EnumerateArray().Where(e => gesehen.Add(e.GetProperty("id").GetInt32())).ToList();
            alle.AddRange(neu);
            // Weniger als eine volle Seite — oder nichts Neues mehr: fertig
            if (seite.GetArrayLength() < Seitengroesse || neu.Count == 0)
                break;
        }
        return alle;
    }
}

/// <summary>
/// Modus „chancen-import“: legt die offenen Verkaufschancen aus Odoo in der Pipeline an.
/// Wiederholbar über die Nummer der Verkaufschance — schon Übernommenes bleibt unberührt,
/// denn ab der Übernahme wird die Chance in der Kundenzentrale geführt. Geplante Aktivitäten
/// werden zu eigenen Aufgaben; war die Aktivität schon als Odoo-Aufgabe importiert, wird genau
/// diese Aufgabe umgestellt (<see cref="Aufgabe.AbgeloestOdooId"/>). Mit <c>dryRun</c> wird nichts gespeichert.
/// </summary>
public class VerkaufschancenImporter(IOdooAufruf odoo, bool dryRun, string? verbindung = null, TextWriter? ausgabe = null)
{
    private readonly TextWriter _aus = ausgabe ?? Console.Out;

    public async Task AusfuehrenAsync()
    {
        var pipeline = await VerkaufschancenUebernahme.LesenAsync(odoo);
        var options = new DbContextOptionsBuilder<ErpDbContext>().UseSqlServer(ImportUmgebung.Verbindung(verbindung)).Options;
        await using var db = new ErpDbContext(options);
        _aus.Write(await UebernehmenAsync(db, pipeline, dryRun, DateTime.UtcNow));
    }

    /// <summary>Der eigentliche Abgleich; getrennt vom Lesen, damit er ohne Odoo prüfbar ist.</summary>
    public static async Task<string> UebernehmenAsync(ErpDbContext db, OdooPipeline pipeline, bool dryRun, DateTime jetztUtc)
    {
        var b = new StringBuilder();
        void Zeile(string text = "") => b.AppendLine(text);
        Zeile(dryRun
            ? "Probelauf: Übernahme der offenen Verkaufschancen aus Odoo — es wird nichts gespeichert."
            : "Übernahme der offenen Verkaufschancen aus Odoo.");
        Zeile();

        var odooStufen = pipeline.Stufen.ToDictionary(s => s.Id);
        var offene = pipeline.Chancen.Where(c => VerkaufschancenUebernahme.IstOffeneChance(c, odooStufen)).ToList();
        var uebersprungen = pipeline.Chancen.Count - offene.Count;

        // ---- Stufen ----
        var stufen = await db.VerkaufsStufen.ToListAsync();
        var chancenVorhanden = await db.Verkaufschancen.AnyAsync();
        if (VerkaufschancenUebernahme.NurUnberuehrteStandardStufen(stufen, chancenVorhanden))
        {
            Zeile($"Stufen: Die Standard-Stufen ({string.Join(", ", stufen.OrderBy(s => s.Reihenfolge).Select(s => s.Name))}) werden durch die Stufen aus Odoo ersetzt.");
            db.VerkaufsStufen.RemoveRange(stufen);
            stufen = [];
        }
        var naechste = stufen.Count == 0 ? 1 : stufen.Max(s => s.Reihenfolge) + 1;
        var stufeJeOdooId = new Dictionary<int, VerkaufsStufe>();
        foreach (var o in pipeline.Stufen.Where(s => !s.Gewonnen))
        {
            var stufe = stufen.FirstOrDefault(s => s.OdooId == o.Id)
                        ?? stufen.FirstOrDefault(s => s.OdooId is null && s.Name.Equals(o.Name, StringComparison.OrdinalIgnoreCase));
            if (stufe is null)
            {
                stufe = new VerkaufsStufe { Name = o.Name.Length <= 100 ? o.Name : o.Name[..100], Reihenfolge = naechste++, OdooId = o.Id };
                stufen.Add(stufe);
                db.VerkaufsStufen.Add(stufe);
                Zeile($"Stufe neu: {stufe.Name}");
            }
            else if (stufe.OdooId is null)
            {
                stufe.OdooId = o.Id;
                Zeile($"Stufe verknüpft: {stufe.Name}");
            }
            stufeJeOdooId[o.Id] = stufe;
        }
        foreach (var o in pipeline.Stufen.Where(s => s.Gewonnen))
            Zeile($"Stufe „{o.Name}“ gilt in Odoo als gewonnen — in der Kundenzentrale ist das der Ausgang, keine Stufe.");
        var ersteStufe = stufen.Where(s => s.Aktiv).OrderBy(s => s.Reihenfolge).FirstOrDefault();
        if (ersteStufe is null)
        {
            Zeile("FEHLER: Odoo liefert keine Stufe und in der Kundenzentrale gibt es keine — abgebrochen.");
            return b.ToString();
        }
        Zeile();

        // ---- Zuordnungen ----
        var vorhandeneLeads = (await db.Verkaufschancen.Where(c => c.OdooLeadId != null).Select(c => c.OdooLeadId!.Value).ToListAsync()).ToHashSet();
        var neue = offene.Where(c => !vorhandeneLeads.Contains(c.Id)).ToList();
        var firmenIds = neue.Select(c => c.FirmaOdooId).OfType<int>().Distinct().ToList();
        var kundeJeFirma = await db.Kunden.AsNoTracking()
            .Where(k => k.OdooId != null && firmenIds.Contains(k.OdooId.Value))
            .Select(k => new { OdooId = k.OdooId!.Value, k.Id })
            .ToDictionaryAsync(k => k.OdooId, k => k.Id);
        var mitarbeiter = await db.Mitarbeiter.AsNoTracking().ToListAsync();
        var leadIds = neue.Select(c => c.Id).ToList();
        var anfrageJeLead = await db.Anfragen.AsNoTracking()
            .Where(a => a.OdooLeadId != null && leadIds.Contains(a.OdooLeadId.Value))
            .Where(a => !db.Verkaufschancen.Any(c => c.AnfrageId == a.Id))
            .ToDictionaryAsync(a => a.OdooLeadId!.Value, a => a.Id);

        var aktivitaetenJeLead = pipeline.Aktivitaeten.ToLookup(a => a.LeadId);
        var aktivitaetIds = pipeline.Aktivitaeten.Select(a => a.Id).ToList();
        var importierteAufgaben = await db.Aufgaben
            .Where(a => a.OdooId != null && aktivitaetIds.Contains(a.OdooId.Value))
            .ToDictionaryAsync(a => a.OdooId!.Value);
        var schonAbgeloest = (await db.Aufgaben
                .Where(a => a.AbgeloestOdooId != null && aktivitaetIds.Contains(a.AbgeloestOdooId.Value))
                .Select(a => a.AbgeloestOdooId!.Value).ToListAsync())
            .ToHashSet();

        // ---- Chancen ----
        var (ohneKunde, ohneVerkaeufer, aufgabenNeu, aufgabenUmgestellt) = (0, 0, 0, 0);
        var liste = new List<(string Stufe, string Text)>();
        foreach (var o in neue)
        {
            var stufe = o.StufeId is { } sid && stufeJeOdooId.TryGetValue(sid, out var s) ? s : ersteStufe;
            var benutzer = o.BenutzerId is { } uid ? pipeline.Benutzer.GetValueOrDefault(uid) : null;
            var verkaeufer = VerkaufschancenUebernahme.MitarbeiterZu(benutzer, mitarbeiter);
            int? kundeId = o.FirmaOdooId is { } firma && kundeJeFirma.TryGetValue(firma, out var k) ? k : null;
            if (kundeId is null)
                ohneKunde++;
            if (verkaeufer is null)
                ohneVerkaeufer++;

            var angelegt = o.AngelegtUtc ?? jetztUtc;
            var chance = new Verkaufschance
            {
                Titel = VerkaufschancenUebernahme.Titel(o),
                KundeId = kundeId,
                Firma = Kuerzen(o.Firma, 300),
                Kontakt = Kuerzen(o.Kontakt, 200),
                Email = Kuerzen(o.Email, 320),
                Telefon = Kuerzen(o.Telefon, 50),
                Stufe = stufe,
                StufeSeit = o.StufeSeitUtc ?? angelegt,
                VerkaeuferId = verkaeufer?.Id,
                VerkaeuferName = verkaeufer is null ? Kuerzen(benutzer?.Name, 200) : null,
                AnfrageId = anfrageJeLead.TryGetValue(o.Id, out var anfrageId) ? anfrageId : null,
                OdooLeadId = o.Id,
                ErstelltAm = angelegt,
            };
            chance.Ereignisse.Add(new VerkaufschanceEreignis
            {
                Zeitpunkt = jetztUtc,
                Text = $"Aus Odoo übernommen (Verkaufschance Nr. {o.Id}, Stufe {stufe.Name})",
            });
            db.Verkaufschancen.Add(chance);

            var aktivitaeten = aktivitaetenJeLead[o.Id].ToList();
            foreach (var a in aktivitaeten)
            {
                if (schonAbgeloest.Contains(a.Id))
                    continue;
                var zustaendig = VerkaufschancenUebernahme.MitarbeiterZu(
                    a.BenutzerId is { } aid ? pipeline.Benutzer.GetValueOrDefault(aid) : null, mitarbeiter);
                if (importierteAufgaben.TryGetValue(a.Id, out var aufgabe))
                {
                    // Die schon importierte Odoo-Aufgabe wird zur eigenen — ab jetzt hier bearbeitbar
                    aufgabenUmgestellt++;
                    if (aufgabe.Status == AufgabenStatus.Erledigt)
                        continue;
                    aufgabe.OdooId = null;
                    aufgabe.Quelle = AktivitaetsQuelle.Kundenzentrale;
                }
                else
                {
                    aufgabenNeu++;
                    aufgabe = new Aufgabe
                    {
                        Titel = Kuerzen(a.Titel ?? a.Art ?? "Aufgabe", 300),
                        Art = Kuerzen(a.Art, 50),
                        Beschreibung = ChatterFilter.Klartext(a.Notiz) is { Length: > 0 } notiz ? notiz : null,
                        Faellig = a.Faellig,
                        ErstelltAm = jetztUtc,
                        Bezug = VerkaufschancenRegeln.Bezug(chance.Titel),
                    };
                    db.Aufgaben.Add(aufgabe);
                }
                aufgabe.AbgeloestOdooId = a.Id;
                aufgabe.Verkaufschance = chance;
                aufgabe.KundeId = kundeId ?? aufgabe.KundeId;
                // Ohne zuordenbaren Odoo-Benutzer liegt die Aufgabe beim Verkäufer der Chance
                aufgabe.ZustaendigId = zustaendig?.Id ?? aufgabe.ZustaendigId ?? verkaeufer?.Id;
                aufgabe.ZustaendigName = aufgabe.ZustaendigId is null ? Kuerzen(a.BenutzerName, 200) : null;
            }

            liste.Add((stufe.Name,
                $"  {chance.Titel} — {VerkaufschancenRegeln.Anzeige(null, chance.Firma, chance.Kontakt)}" +
                $"{(kundeId is null ? " (kein Kunde im Bestand)" : "")} · " +
                $"{verkaeufer?.Anzeigename ?? benutzer?.Name ?? "ohne Verkäufer"}" +
                $"{(verkaeufer is null && benutzer is not null ? " (kein Mitarbeiter-Konto)" : "")} · " +
                $"{aktivitaeten.Count} {(aktivitaeten.Count == 1 ? "Aktivität" : "Aktivitäten")}"));
        }

        if (!dryRun)
        {
            await using var transaktion = await db.Database.BeginTransactionAsync();
            await db.SaveChangesAsync();
            // Strang-Schlüssel der neu angelegten Aufgaben brauchen die Nummer der Chance
            foreach (var aufgabe in db.ChangeTracker.Entries<Aufgabe>().Select(e => e.Entity)
                         .Where(a => a.Verkaufschance is not null && a.StrangSchluessel is null))
                aufgabe.StrangSchluessel = VerkaufschancenRegeln.StrangSchluessel(aufgabe.Verkaufschance!.Id);
            await db.SaveChangesAsync();
            await transaktion.CommitAsync();
        }

        // ---- Bericht ----
        Zeile($"In Odoo gelesen:            {pipeline.Chancen.Count,5} aktive Verkaufschancen und Leads");
        Zeile($"  davon nicht übernommen:   {uebersprungen,5} (gewonnen oder noch unqualifizierter Lead)");
        Zeile($"  schon übernommen:         {offene.Count - neue.Count,5}");
        Zeile($"{(dryRun ? "Würden angelegt" : "Angelegt")}:{new string(' ', dryRun ? 12 : 19)}{neue.Count,5}");
        Zeile($"  ohne Kunden im Bestand:   {ohneKunde,5} (beginnen mit dem Firmennamen, Zuordnung auf der Seite der Chance)");
        Zeile($"  ohne Mitarbeiter-Konto:   {ohneVerkaeufer,5} (Verkäufer steht als Text an der Chance)");
        Zeile($"Aufgaben aus Aktivitäten:   {aufgabenNeu,5} neu, {aufgabenUmgestellt} bisherige Odoo-Aufgaben umgestellt");
        Zeile();
        foreach (var gruppe in liste.GroupBy(z => z.Stufe))
        {
            Zeile($"{gruppe.Key} ({gruppe.Count()})");
            foreach (var z in gruppe)
                Zeile(z.Text);
        }
        if (dryRun && neue.Count > 0)
        {
            Zeile();
            Zeile("Nichts gespeichert. Die Übernahme legt genau diese Verkaufschancen an; danach werden sie in der Kundenzentrale geführt, nicht mehr in Odoo.");
        }
        return b.ToString();
    }

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    private static string? Kuerzen(string? text, int laenge) => text is null || text.Length <= laenge ? text : text[..laenge];
}
