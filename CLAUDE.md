# Kundenzentrale (Arbeitstitel)

Eigenentwicklung der rausoft GmbH zur Ablösung von Odoo bis Ende 2027.
Ziel-Stack: .NET Server-Applikation mit REST API (Backend), Frontend entkoppelt
(geplant: Blazor), SQL Server, Betrieb lokal auf eigenen Windows Servern.
PDF-Erzeugung: Telerik Reporting (lizenziert).
Die Buchhaltung bleibt bei DATEV — dieses System macht Kontakte, Verträge,
Aufgaben, Timeline, Angebote/CRM, Tickets und schlanke Fakturierung.

## Wichtige Dateien

- `ANFORDERUNGEN.md` — gesammelte Anforderungen, Phasenplan, Datenmodell-Leitplanken. **Zuerst lesen.**
- `ODOO-ABHAENGIGKEITEN.md` — wo die Kundenzentrale auf Odoo angewiesen ist und
  wie die Stelle ohne Odoo gelöst wird (Abschalt-Sicht, offene Entscheidungen).
- `TESTDREHBUCH.md` — Schritt-für-Schritt-Abläufe zum Durchspielen im Testsystem (Einrichten,
  E-Mail, Tickets, Verträge, Vorlagen, Angebot, Abo, Rechnung, Rundlauf); bei Änderungen an
  diesen Seiten mitziehen. Die Datei ist zugleich die Quelle des **Formulars** in der App
  (Menü „Testdrehbuch“, `Pages/Testdrehbuch.razor`, gelesen mit `Drehbuch.Lesen`): Kapitel =
  `## X · Titel (Rollen)`, darunter `**Beginnt auf der Seite:** \`adresse\`` und eine Tabelle
  `Nr. | Schritt | Das muss zu sehen sein | Erklärung`. Schrittnummern (A1, S3 …) bleiben
  stabil — an ihnen hängen die Rückmeldungen der Mitarbeiter; keine `|` in den Zellen.
  `DrehbuchTests` prüft, dass jede Zeile lesbar ist und eine Erklärung hat.
- `mockup/index.html` — klickbares HTML-Mockup (Stand der Konzeptdiskussion).
- `.claude/launch.json` — Vorschau: PHP-Server auf Port 8378 (`preview_start` mit Name `mockup`).

## Mockup-Artefakte

- **Variante A = gewählter Entwurf** (Entscheidung 2026-08-10;
  `mockup/index.html`, vollständig, alle Bereiche):
  https://claude.ai/code/artifact/6039a0c4-e0a5-4bfb-a960-d63b5553d7ec
- Variante B (`mockup/variante-b.html`, verworfener Vergleichsentwurf „ruhig &
  aufgeräumt" — als Ideenfundus behalten, nicht weiterpflegen):
  https://claude.ai/code/artifact/1d768777-0a28-457a-9047-623acd953640
- **Konzept „Kundenakte ruhig" 09/2026** (`mockup/akte-ruhig.html`,
  Beruhigungs-Iteration der laufenden App nach B-Prinzipien, in Diskussion):
  https://claude.ai/code/artifact/5646e699-a66b-4778-abae-7da8eadc5ebb
- **Vorgänge** 10/2026 (`mockup/vorgaenge.html`, Bestellung → Teilaufgaben je
  Bereich, Dashboard, Odoo-Vorschlagsliste, Vorlagen-Editor; zum Abstimmen mit
  den Bereichen): https://claude.ai/artifact/1yxgF5FRxaoQ5N1bVGE6Xb

- **Kundenakte Lagebild** 12/2026 (`mockup/akte-lagebild.html`, Entwurf zu
  FEEDBACK.md Nr. 25: Warnungen und „Lage“ je Bereich fest oben, „Offen bei diesem
  Kunden“, Verlauf mit Bereichsfilter, feste Leiste mit Sprungmarken und Knöpfen;
  Umschalter Heute/Vorschlag; von MP am 2026-12-03 entschieden und am selben Tag
  in der App umgesetzt — Stand der Diskussion, nicht weiterpflegen): https://claude.ai/artifact/3fK4QfFHYPFig7Nvz9gfkG

- **Tickets** 12/2026 (`mockup/tickets.html`, Umbau nach dem Feedback aus dem Support:
  Ticket mit fester Leiste, durchgehendem Verlauf (neueste oben) und Fakten-Spalte,
  Antwortfenster in zwei umschaltbaren Varianten (seitlich / über der Seite), Ticketliste mit Volltextsuche, Kundenakte mit Tickets in Lage, Offen-Liste und
  Verlauf; MP hat „über der Seite“ gewählt, am 2026-12-09 in der App umgesetzt — Stand der
  Diskussion, nicht weiterpflegen):
  https://claude.ai/artifact/VCstt6F1Dht3h2puxWu7UZ

Bei Updates aus diesem Projekt die jeweilige URL als `url`-Parameter an das
Artifact-Tool übergeben, sonst entsteht eine neue URL.

## Kickoff-Entscheidungen Phase 1 (2026-08-13)

- **.NET 10 LTS** (SDK 10.0.400 installiert; .NET 8 wäre Nov 2026 aus dem Support).
- **Authentifizierung** (geändert 2026-09-10): **Windows-Auth über die lokale
  AD** für den Hausbetrieb (wie Urlaubsplaner; `Authentifizierung:Modus` =
  `Windows`, Negotiate/IIS, Auto-Anlage unbekannter Domänen-Konten ohne Rollen,
  `ErstAdminKonto` wird beim Start Admin). Entra ID bleibt als zweiter Modus
  erhalten (Standard, `Microsoft.Identity.Web`) für später. Keine
  Passwörter/Tokens in eigener DB; Benutzertabelle referenziert Entra-Objekt-ID
  bzw. Windows-Konto. Deployment: eine IIS-Site, die API liefert das Frontend
  mit aus (`DEPLOYMENT.md`, Weg A).
- **Frontend: Blazor WebAssembly (standalone)**, spricht ausschließlich über
  die REST API.
- **Namespace-Basis `Rausoft.Erp`**, Themen als Unter-Namespaces
  (z. B. `Rausoft.Erp.Domain.Customers`, `.Contracts`). Solution `Rausoft.Erp`
  im Unterordner `src/` + `tests/`.
- Datenmodell-Entwurf: `DATENMODELL.md`.

## Entwicklung

- Build: `dotnet build Rausoft.Erp.slnx` · Tests: `dotnet test Rausoft.Erp.slnx`
- Zwei Testprojekte: `tests/Rausoft.Erp.Tests` (Regeln, ohne Datenbank) und
  `tests/Rausoft.Erp.AblaufTests` (ganze Abläufe über die Schnittstelle: starten die echte
  API im Testprozess gegen eine Wegwerf-Datenbank `Kundenzentrale_Ablauf_…` in LocalDB — braucht
  LocalDB, fasst weder die lokale Entwicklungsdatenbank noch den Server an). Beide laufen
  bei `veroeffentlichen.ps1` vor dem Einspielen mit.
- Migrationen: `dotnet ef migrations add <Name> --project src/Rausoft.Erp.Data --startup-project src/Rausoft.Erp.Api`
  (dotnet-ef als lokales Tool im Manifest); anwenden mit `dotnet ef database update …`.
- Connection String `Kundenzentrale` in `appsettings.json` nutzt Windows-Auth
  (kein Secret); Entra-IDs (`EntraId`-Sektion) sind noch Platzhalter, bis die
  App-Registrierung existiert.

## Konventionen

- Sprache: Deutsch (UI-Texte, Doku, Kommunikation).
- Keine Secrets im Klartext; Secrets über Umgebungsvariablen.
- **Verschlüsselung at rest (verbindlich):** Tokens, API-Keys, SMTP-/IMAP-
  Zugangsdaten und alle sonstigen Geheimnisse werden **nie im Klartext
  persistiert** — weder in der Datenbank noch in Dateien oder Logs. In der DB
  nur verschlüsselt ablegen (ASP.NET Core Data Protection, Schlüsselschutz per
  Windows DPAPI auf dem Server). Benutzer-Passwörter ausschließlich als Hash
  (ASP.NET Identity / PBKDF2 o. Argon2), niemals entschlüsselbar. Auth-Tokens
  serverseitig nur als Hash speichern, damit ein DB-Leak keine gültigen
  Sitzungen preisgibt.
- **Odoo-Abhängigkeiten nachziehen (verbindlich):** Jede Änderung, die einen
  Odoo-Zugriff hinzufügt, ändert oder entfernt (Lesen, Schreiben, neues Modell
  oder Feld, Verweis in die Odoo-Oberfläche, Hintergrundlauf), wird im selben
  Zug in `ODOO-ABHAENGIGKEITEN.md` eingetragen — samt „Lösung ohne Odoo“ bzw.
  offener Entscheidung. Nummern (K1, V3 …) bleiben stabil.
- Interne Preisliste ist vertraulich — Produktnamen ja, echte Preise nicht in
  teilbare Artefakte übernehmen.
- Layout-Entscheidung Kundenakte: Verlauf links, Fakten rechts (bewusst so
  entschieden, nicht erneut umdrehen).
