using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Identity.Web;
using Rausoft.Erp.Api.Dienste;
using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;

var builder = WebApplication.CreateBuilder(args);

// Authentifizierung — drei Modi, es werden nie Passwörter/Tokens in der
// eigenen Datenbank gespeichert:
//
// 1. "Windows" (Interimsbetrieb im Haus): Anmeldung über die lokale AD.
//    Unter IIS übernimmt IIS die Windows-Authentifizierung (der Negotiate-
//    Handler deaktiviert sich dort selbst), unter Kestrel verhandelt der
//    Handler Kerberos/NTLM direkt. Wie beim Urlaubsplaner.
// 2. "EntraId" (Standard/Zukunft): Die API validiert von Entra ausgestellte
//    Tokens; CTI/Service-Portal über eigene App-Registrierungen.
// 3. Entwicklungs-Auth: nur im Development-Environment UND mit explizitem
//    Flag "Entwicklung:AuthDeaktiviert" läuft ein fester Pseudo-Benutzer
//    ohne Anmeldung. Produktion erreicht diesen Zweig nie.
var entwicklungsAuth = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("Entwicklung:AuthDeaktiviert");
var windowsAuth = !entwicklungsAuth
    && string.Equals(builder.Configuration["Authentifizierung:Modus"], "Windows", StringComparison.OrdinalIgnoreCase);

if (entwicklungsAuth)
{
    builder.Services
        .AddAuthentication(EntwicklungsAuthHandler.Schema)
        .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, EntwicklungsAuthHandler>(
            EntwicklungsAuthHandler.Schema, null);
}
else if (windowsAuth)
{
    builder.Services
        .AddAuthentication(NegotiateDefaults.AuthenticationScheme)
        .AddNegotiate();
}
else
{
    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddMicrosoftIdentityWebApi(builder.Configuration.GetSection("EntraId"));
}

// Ohne explizites [AllowAnonymous] ist jeder Endpunkt geschützt —
// Berechtigungen werden serverseitig durchgesetzt, nie nur im Frontend.
// Grundberechtigung = angemeldet UND aktiver Mitarbeiter-Datensatz: Deaktivieren
// in der Benutzerverwaltung sperrt damit vollständig aus (SICHERHEIT.md, V3).
builder.Services.AddAuthorization(options =>
{
    var aktiverMitarbeiter = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .AddRequirements(new AktiverMitarbeiterAnforderung())
        .Build();
    options.DefaultPolicy = aktiverMitarbeiter;
    options.FallbackPolicy = aktiverMitarbeiter;
    // "Admin"/"Compliance" prüfen die Mitarbeiter-Rolle aus der DB (serverseitig)
    options.AddPolicy("Admin", policy => policy.Requirements.Add(new AdminAnforderung()));
    options.AddPolicy("Compliance", policy => policy.Requirements.Add(new ComplianceAnforderung()));
    options.AddPolicy("Betrieb", policy => policy.Requirements.Add(new BetriebAnforderung()));
    // Margenrechner: nur die einzeln vergebene Rolle — Admin genügt nicht
    options.AddPolicy(MargenrechnerAnforderung.Policy, policy => policy.Requirements.Add(new MargenrechnerAnforderung()));
    // Zahlungseingänge und offene Posten: Buchhaltung oder Admin
    options.AddPolicy(BuchhaltungAnforderung.Policy, policy => policy.Requirements.Add(new BuchhaltungAnforderung()));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, AktiverMitarbeiterAnforderungHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, AdminAnforderungHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, ComplianceAnforderungHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, BetriebAnforderungHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, MargenrechnerAnforderungHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, BuchhaltungAnforderungHandler>();
// Wiki: Themen-Freigabe je Redakteur (kein Policy, weil themenabhängig)
builder.Services.AddScoped<WikiBerechtigung>();
// Mitarbeiter-Datensatz zum Konto einmal je Request (Policies, Controller, Wiki) — SICHERHEIT.md Q3
builder.Services.AddScoped<AngemeldeterMitarbeiter>();
builder.Services.AddScoped<AufgabenDienst>();

// Blazor WASM (eigener Dev-Port) darf die API in der Entwicklung aufrufen
builder.Services.AddCors();

builder.Services.AddDbContext<ErpDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Kundenzentrale")));

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAktuellerBenutzer, AktuellerBenutzer>();
builder.Services.AddScoped<NummernkreisDienst>();

// Geheimnisse verschlüsselt at rest (Sicherheitsregel): Der Schlüsselbund liegt
// maschinenweit unter ProgramData und ist DPAPI-geschützt (Machine-Scope), damit
// Web-App UND Odoo-Import-Aufgabe (anderes Konto) dieselben Geheimnisse lesen.
// Zugriff auf den Ordner per NTFS-ACL einschränken (DEPLOYMENT.md).
// Test- und Produktivsystem haben getrennte Schlüsselbunde (Instanz:SchluesselOrdner):
// Geheimnisse aus einer Produktiv-Kopie sind im Testsystem damit unlesbar.
var instanz = builder.Configuration.GetSection("Instanz").Get<InstanzOptionen>() ?? new InstanzOptionen();
instanz.Pruefen();
builder.Services.AddSingleton(instanz);
var schluesselOrdner = new DirectoryInfo(GeheimnisAblage.Ordner(instanz.SchluesselOrdner));
schluesselOrdner.Create();
#pragma warning disable CA1416 // DPAPI ist Windows-only — Betrieb ausschließlich auf Windows Server
builder.Services.AddDataProtection()
    .SetApplicationName(GeheimnisAblage.Anwendungsname)
    .PersistKeysToFileSystem(schluesselOrdner)
    .ProtectKeysWithDpapi(protectToLocalMachine: true);
#pragma warning restore CA1416
builder.Services.AddHttpClient();
builder.Services.AddScoped<GeheimnisDienst>();
builder.Services.AddScoped<MargenrechnerAblage>();
builder.Services.AddScoped<ServerStatusDienst>();
builder.Services.AddSingleton<OdooImportDienst>();
builder.Services.AddSingleton<ChatterImportDienst>();
builder.Services.AddScoped<PdfDienst>();
builder.Services.AddScoped<MailDienst>();
builder.Services.AddScoped<ZertifikatDienst>();
builder.Services.AddScoped<VorgangsAbgleichDienst>();
builder.Services.AddScoped<VertragsUnterschriftDienst>();
builder.Services.AddScoped<FreigabesperrenDienst>();
builder.Services.AddScoped<VertragsEingangDienst>();
builder.Services.AddScoped<MailUebernahmeDienst>();
builder.Services.AddScoped<OdooSchreibZugang>();
builder.Services.AddSingleton<AltCrmZugang>();
builder.Services.AddScoped<KundennummerDienst>();
builder.Services.AddScoped<AnsprechpartnerDienst>();
builder.Services.AddScoped<VerkaufsUeberwachung>();
builder.Services.AddScoped<AboUeberwachung>();
builder.Services.AddScoped<AboEndeDienst>();
builder.Services.AddScoped<RechnungslaufDienst>();
builder.Services.AddScoped<ZahlungsDienst>();
builder.Services.AddScoped<ZahlungslageDienst>();
builder.Services.AddScoped<TicketPostfachDienst>();
// Hintergrund-Takte nur im Produktivsystem: Server-Status-Meldung ans Portal,
// Zertifikats-Erinnerungen per Mail, Vorgangs-Abgleich mit Odoo (stündlich, nur
// lesend), Nachfass-Aufgaben zu offenen Angeboten, Einlesen der Kontoauszüge. Im Testsystem läuft nichts von selbst — alles nur auf Knopfdruck.
if (!instanz.Testsystem)
{
    builder.Services.AddHostedService<ServerStatusHintergrund>();
    builder.Services.AddHostedService<ZertifikatHintergrund>();
    builder.Services.AddHostedService<VorgangsAbgleichHintergrund>();
    builder.Services.AddHostedService<VerkaufsHintergrund>();
    // Abos mit Ablaufdatum: Aufgabe „Erneuerungsangebot erstellen“ 90 Tage vor dem Ablauf (kein Odoo-Zugriff)
    builder.Services.AddHostedService<AboHintergrund>();
    builder.Services.AddHostedService<ZahlungsHintergrund>();
    // Support-Postfach des Ticketsystems: alle zwei Minuten, wenn unter Administration → Ticket-Postfach eingeschaltet
    builder.Services.AddHostedService<TicketHintergrund>();
}
// Löschfrist der Klick-Kennungen von Website-Anfragen — gilt auch im Testsystem
builder.Services.AddHostedService<AnfragenAufraeumen>();

// Datenbankkonflikte (RowVersion, Unique-Index) als 409 mit Text statt 500 (SICHERHEIT.md Q5)
builder.Services.AddExceptionHandler<DatenbankFehlerHandler>();

builder.Services.AddControllers().AddJsonOptions(options =>
    // Übergangslösung bis zur DTO-Schicht: Navigations-Zyklen (Kunde ↔ Ansprechpartner) kappen
    options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles);
builder.Services.AddOpenApi();

var app = builder.Build();

// Muss ganz vorn stehen, damit auch Ausnahmen aus der Autorisierung und den
// Controllern hier ankommen; ohne registrierten Handler bleibt es beim 500.
app.UseExceptionHandler(_ => { });

// Migrationen automatisch anwenden — Einzelinstanz-Betrieb, das Deployment
// braucht so keinen separaten Migrationsschritt.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
    db.Database.Migrate();

    if (instanz.Testsystem)
    {
        // Eine Testdatenbank aus einer Produktiv-Sicherung zeigt zunächst auf die
        // echten Ablagen — vor dem ersten Request auf die Test-Ablage umstellen.
        app.Logger.LogWarning(
            "TESTSYSTEM: keine Hintergrund-Takte, kein Portal-Push, E-Mails {Mail}, Ablagen nur unter {Wurzel}",
            string.IsNullOrWhiteSpace(instanz.MailUmleitung) ? "abgeschaltet" : "nur an die Umleitungsadresse",
            instanz.AblageWurzel);
        foreach (var einstellung in db.Einstellungen.ToList())
        {
            if (TestsystemSchutz.Ersatz(einstellung.Schluessel, einstellung.Wert, instanz.AblageWurzel) is not { } ersatz)
                continue;
            app.Logger.LogWarning("TESTSYSTEM: Einstellung {Schluessel} zeigte aus der Test-Ablage heraus und wurde umgestellt",
                einstellung.Schluessel);
            einstellung.Wert = ersatz;
            if (ersatz.Length > 0)
                Directory.CreateDirectory(ersatz);
        }
        // Erzeugte Verträge gehören in die Vertragsablage, nicht daneben — sonst lehnt „Vertrag aus Vorlage“ ab
        var ablage = db.Einstellungen.Local.FirstOrDefault(e => e.Schluessel == EinstellungsSchluessel.VertragsablageVerzeichnis);
        var ziel = db.Einstellungen.Local.FirstOrDefault(e => e.Schluessel == EinstellungsSchluessel.VertragserzeugungZielverzeichnis);
        if (ziel is not null && TestsystemSchutz.ZielverzeichnisErsatz(ziel.Wert, ablage?.Wert) is { } zielNeu)
        {
            app.Logger.LogWarning("TESTSYSTEM: Das Zielverzeichnis für erzeugte Verträge lag außerhalb der Vertragsablage und wurde umgestellt");
            ziel.Wert = zielNeu;
            Directory.CreateDirectory(zielNeu);
        }
        db.SaveChanges();
    }

    if (entwicklungsAuth)
    {
        // Entwicklungs-Benutzer anlegen, damit Audit-Log-Einträge lokal
        // einem Mitarbeiter zugeordnet werden können.
        app.Logger.LogWarning(
            "Entwicklungs-Auth aktiv: Requests laufen OHNE Anmeldung als Pseudo-Benutzer. Nur für lokale Tests!");

        if (!db.Mitarbeiter.Any(m => m.EntraObjectId == EntwicklungsAuthHandler.EntraObjectId))
        {
            db.Mitarbeiter.Add(new Mitarbeiter
            {
                EntraObjectId = EntwicklungsAuthHandler.EntraObjectId,
                Anzeigename = "Entwicklung (lokal)",
                Email = "entwicklung@localhost",
                Rollen = MitarbeiterRolle.Admin,
            });
            db.SaveChanges();
        }
    }

    // Erst-Admin für den Windows-Auth-Betrieb: das konfigurierte Konto bekommt
    // beim Start die Admin-Rolle (alle weiteren Rollen pflegt dann ein Admin).
    if (windowsAuth && builder.Configuration["Authentifizierung:ErstAdminKonto"] is { Length: > 0 } erstAdmin)
    {
        var mitarbeiter = db.Mitarbeiter.FirstOrDefault(m => m.WindowsKonto == erstAdmin);
        if (mitarbeiter is null)
            db.Mitarbeiter.Add(NeuerWindowsMitarbeiter(erstAdmin, MitarbeiterRolle.Admin));
        else if (!mitarbeiter.Rollen.HasFlag(MitarbeiterRolle.Admin))
            mitarbeiter.Rollen |= MitarbeiterRolle.Admin;
        db.SaveChanges();
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Unterpfad-Betrieb ohne IIS (nur für Kestrel-Tests): unter IIS als
// Unteranwendung setzt IIS den PathBase pro Request selbst — dort NICHT setzen.
// UseRouting danach ist Pflicht, sonst matcht das automatisch vorgezogene
// Routing die Routen VOR dem Abschneiden des Basispfads.
if (builder.Configuration["Hosting:PfadBasis"] is { Length: > 0 } pfadBasis)
{
    app.UsePathBase(pfadBasis);
    app.UseRouting();
}

// HTTPS: Im Entra-Modus immer erzwingen. Im Windows-/Intranet-Betrieb erst,
// wenn "Hosting:HttpsErzwingen" = true gesetzt ist — also sobald ein internes
// Zertifikat und ein https-Binding an der Site existieren (DEPLOYMENT.md,
// Abschnitt HTTPS). Vorher würde die Umleitung aufs HTTPS-Binding der Default
// Web Site mit fremdem Zertifikat laufen und Zertifikatswarnungen erzeugen.
// HSTS getrennt schalten ("Hosting:Hsts"): Es gilt für den ganzen Rechnernamen
// und würde http://rs-w2019-01/Urlaubsplaner auf Port 443 zwingen — dort liegt
// aber die Site iddproveOnline, die Kundenzentrale läuft auf 8443.
var httpsErzwingen = !windowsAuth || builder.Configuration.GetValue<bool>("Hosting:HttpsErzwingen");
var hsts = !windowsAuth || builder.Configuration.GetValue<bool>("Hosting:Hsts");
if (httpsErzwingen)
{
    if (hsts && !app.Environment.IsDevelopment())
        app.UseHsts();
    app.UseHttpsRedirection();
}

// Die API liefert auch das Blazor-Frontend aus (ein IIS-Site, kein CORS nötig);
// in der Entwicklung läuft das Frontend weiterhin auf dem eigenen Dev-Port.
app.UseBlazorFrameworkFiles();
// app.css, wiki-editor.js und Bilder tragen keinen Fingerabdruck im Namen. Ohne
// Vorgabe schätzt der Browser die Haltbarkeit aus dem Änderungsdatum und zeigt
// nach einem Update tagelang das alte Stylesheet zu neuen Seiten. "no-cache"
// heißt: behalten, aber vor jeder Verwendung nachfragen (ETag → 304, wenn gleich).
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = antwort =>
    {
        antwort.Context.Response.Headers.CacheControl = "no-cache";
        // Der Aufgabenbereich des Outlook-Add-ins läuft in Outlook im Web in einem Rahmen —
        // einbetten dürfen ihn nur die Outlook-Adressen von Microsoft, sonst niemand.
        if (antwort.Context.Request.Path.StartsWithSegments("/outlook-addin"))
            antwort.Context.Response.Headers.ContentSecurityPolicy =
                "frame-ancestors 'self' https://outlook.office.com https://outlook.office365.com https://outlook.cloud.microsoft " +
                "https://*.outlook.com https://*.office.com https://*.office365.com https://*.cloud.microsoft";
    },
});

if (app.Environment.IsDevelopment())
{
    // Nur lokale Origins (Blazor-Dev-Server); im Produktionsbetrieb kommt das
    // Frontend vom selben Host — CORS bleibt dort aus.
    app.UseCors(policy => policy
        .SetIsOriginAllowed(origin => new Uri(origin).IsLoopback)
        .AllowAnyHeader()
        .AllowAnyMethod());
}

// Security-Header und CSRF-Kopfzeile für schreibende API-Aufrufe (SICHERHEIT.md V4/V5)
app.UseSchutzKopfzeilen();

app.UseAuthentication();

if (windowsAuth)
{
    // Windows-Betrieb: unbekannte Domänen-Konten beim ersten Zugriff als
    // Mitarbeiter (ohne Rollen) anlegen, damit Timeline und Audit-Log sofort
    // zugeordnet werden. Rollen vergibt ein Admin. Muss VOR UseAuthorization
    // laufen, weil die Grundberechtigung den Mitarbeiter-Datensatz voraussetzt.
    var bekannteKonten = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
    app.Use(async (context, next) =>
    {
        if (context.User.Identity is { IsAuthenticated: true, Name: { } konto }
            && konto.Contains('\\') && !bekannteKonten.ContainsKey(konto))
        {
            var db = context.RequestServices.GetRequiredService<ErpDbContext>();
            if (!await db.Mitarbeiter.AnyAsync(m => m.WindowsKonto == konto))
            {
                db.Mitarbeiter.Add(NeuerWindowsMitarbeiter(konto));
                await db.SaveChangesAsync();
            }
            bekannteKonten.TryAdd(konto, 0);
        }
        await next();
    });
}

app.UseAuthorization();

app.MapControllers();

// Fallback fürs Blazor-Frontend: index.html mit passender <base href> ausliefern.
// So läuft die App an der Site-Wurzel UND als IIS-Unteranwendung (z. B.
// /Kundenzentrale wie beim Urlaubsplaner) — der Basispfad kommt pro Request
// aus PathBase, an den Dateien muss nichts angepasst werden.
//
// Schreibweise des Basispfads: IIS unterscheidet Groß und Klein nicht, Microsoft bei der
// Rücksprungadresse der Outlook-Anmeldung schon (AADSTS50011, 11.12.2026: jemand hatte
// „/Kundenzentrale-test“ getippt). Wer die Seite in abweichender Schreibweise öffnet, wird
// deshalb auf die Schreibweise umgeleitet, die in "Hosting:PfadSchreibweise" steht (z. B. "/Kundenzentrale-Test", so wie die Rücksprungadresse
// bei Microsoft eingetragen ist). Ohne die Angabe bleibt alles wie getippt. IIS selbst taugt nicht als
// Quelle: Es meldet den Pfad in Großbuchstaben (auf dem Testserver ausprobiert).
var pfadSchreibweise = builder.Configuration["Hosting:PfadSchreibweise"]?.TrimEnd('/');
app.MapFallback(async context =>
{
    if (!string.IsNullOrEmpty(pfadSchreibweise) && pfadSchreibweise.StartsWith('/') && !pfadSchreibweise.StartsWith("//")
        && HttpMethods.IsGet(context.Request.Method)
        && context.Request.PathBase.Value is { Length: > 0 } getippt
        && getippt != pfadSchreibweise && string.Equals(getippt, pfadSchreibweise, StringComparison.OrdinalIgnoreCase))
    {
        context.Response.Redirect(pfadSchreibweise + context.Request.Path + context.Request.QueryString);
        return;
    }
    var datei = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
    if (!File.Exists(datei))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    var basis = context.Request.PathBase.HasValue ? context.Request.PathBase.Value + "/" : "/";
    var html = (await File.ReadAllTextAsync(datei, context.RequestAborted))
        .Replace("<base href=\"/\" />", $"<base href=\"{basis}\" />");
    context.Response.ContentType = "text/html; charset=utf-8";
    context.Response.Headers.CacheControl = "no-cache";
    await context.Response.WriteAsync(html, context.RequestAborted);
});

app.Run();

// E-Mail ist nur ein eindeutiger Platzhalter (aus der AD kommt keine Adresse) —
// pflegt ein Admin später nach; Phase 1 verschickt keine Mails an Mitarbeiter.
static Mitarbeiter NeuerWindowsMitarbeiter(string konto, MitarbeiterRolle rollen = MitarbeiterRolle.Keine) => new()
{
    WindowsKonto = konto,
    Anzeigename = konto[(konto.IndexOf('\\') + 1)..],
    Email = konto.Replace('\\', '.').ToLowerInvariant() + "@ad.lokal",
    Rollen = rollen,
};

// Für die Ablauf-Tests (tests/Rausoft.Erp.AblaufTests): Sie starten die API im Testprozess.
public partial class Program;
