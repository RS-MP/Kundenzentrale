# Datenmodell — Phase 1 (Stand 2026-08-13)

> Nachtrag 07.12.2026: Der Abschnitt „Aus Odoo gespeiste Tabellen“ (unten) ergänzt
> Abo, Anfrage, Textbaustein, Verkaufs-Merker, Bankumsatz und Zahlungslage. Die
> übrigen Abschnitte haben weiter den Stand, der jeweils dabei steht; maßgeblich
> sind im Zweifel die Klassen in `src/Rausoft.Erp.Domain`.

Umfang Phase 1: Kontaktverwaltung/Kundenstamm + Vertragsverwaltung + Querschnitt
(Benutzer, Bereiche, Nummernkreise, Timeline-Tabelle, Audit-Log). Spätere Phasen
(Aufgaben, Angebote, Abos, Rechnungen) docken an die hier definierten Tabellen an —
die Kette Angebot → Vertrag → Abo → Rechnung ist von Anfang an mitgedacht.

Technik: EF Core 10 (Code First) gegen SQL Server, int-Identity-PKs,
`rowversion`-Concurrency auf den Stammtabellen, `OdooId` als Import-Referenz.

## Querschnitt (`Rausoft.Erp.Domain.Shared`)

### Mitarbeiter
rausoft-Benutzer. Authentifizierung läuft komplett über Entra ID — hier liegen
**keine Passwörter/Tokens**, nur die Zuordnung Entra-Konto → interner Datensatz.

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| EntraObjectId | Guid, unique | Objekt-ID des M365-Kontos |
| Anzeigename | nvarchar(100) | z. B. „D. Stauch" |
| Email | nvarchar(200), unique | |
| BereichId | FK → Bereich, null | Heimat-Bereich |
| Rollen | int (Flags-Enum) | Admin, Vertrieb, Support, Buchhaltung — serverseitig durchgesetzt |
| Aktiv | bit | Deaktivieren statt Löschen (Timeline-Referenzen) |

### Bereich
Vertrieb, Support, Buchhaltung … Grundlage der zweistufigen Zuweisung
(Bereich immer, Person optional) ab Phase 2; Mitarbeiter referenzieren ihn schon jetzt.
`LeiterId` (FK → Mitarbeiter, optional): Bereichsleiter, pflegt mit den Admins die
Vorgangstypen.

### Nummernkreis
Zentrale Vergabe (Leitplanke). `Schluessel` (unique, z. B. `Kunde`, `Vertrag`,
später `Rechnung`), `Praefix`, `NaechsterWert`, `Format` (z. B. `{0:D5}`).
Vergabe in einer Transaktion mit Rowversion-Check — keine Lücken/Dubletten.
Ausnahme Kundennummern: Der Kreis `Kunde` (ohne Präfix, Format `D`) überspringt belegte
Nummern, Lücken sind dort erlaubt; er gilt erst als eingerichtet, wenn ein Admin die nächste
Nummer eingetragen hat (`Kundennummern` in der Domain).

### Aktivitaet (Timeline)
Generische Aktivitäten-Tabelle (Leitplanke) — Phase 1 schreibt bereits
Vertrags- und Kontaktereignisse hinein, Phase 2 (E-Mail, Anrufe, Aufgaben) baut darauf auf.

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| KundeId | FK → Kunde | Pflicht — Timeline hängt an der Kundenakte |
| Typ | Enum | Notiz, Anruf, EMail, Vertrag, Angebot, Rechnung, Ticket, Aufgabe, System |
| Zeitpunkt | datetime2 | |
| MitarbeiterId | FK, null | rausoft-Seite des Gesprächspaars |
| AnsprechpartnerId | FK, null | Kundenseite des Gesprächspaars |
| Richtung | Enum, null | Eingehend / Ausgehend / Intern (für „System → Einkauf") |
| Betreff | nvarchar(300) | Anzeigetext in der Timeline |
| Inhalt | nvarchar(max), null | Details/Notiztext |
| VerweisTyp / VerweisId | Enum + int, null | Sprungziel (Vertrag, später Aufgabe/Rechnung …) |

### AuditLog
`Zeitpunkt`, `MitarbeiterId?`, `Entitaet`, `EntitaetId`, `Aktion`
(Created/Updated/Deleted), `AenderungenJson` (alte/neue Werte). Wird zentral im
`DbContext.SaveChanges` befüllt.

## Kontakte (`Rausoft.Erp.Domain.Customers`)

Leitplanke: **Kunde ≠ Ansprechpartner ≠ Adresse ≠ Rechnungsempfänger.**

### Kunde

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| Kundennummer | nvarchar(20), unique | aus Odoo (KundenNr), aus dem alten CRM (dessen `KundeID`, solange es zählt — `AltCrm`) oder aus dem Nummernkreis `Kunde` (reine Zahl, seit 30.11.2026); ohne KundenNr vorläufig die Odoo-ID |
| KundennummerVergebenAm | datetime2, null | gesetzt, wenn die Kundenzentrale die Nummer vergeben oder aus dem alten CRM übernommen hat — eine solche Nummer gilt nie als vorläufig |
| KundennummerOdooOffen | bit | hier vergeben, steht aber noch nicht im echten Odoo |
| KundennummerOdooHinweis | nvarchar(500), null | Grund dafür (Klartext für die Akte); kurzzeitig auch die Vormerkung „Anlage im alten CRM begonnen …“ |
| Firmenname | nvarchar(200) | |
| Kundengruppe | nvarchar(100), null | |
| Betriebsart | Enum, null | SharedCloud / PrivateCloud / OnPrem |
| Status | Enum | Aktiv / Inaktiv (Lead kommt in Phase 3) |
| VermitteltDurchPartnerId | FK → Partner, null | Tipp-Geber (CSB-Modell) |
| RechnungsempfaengerPartnerId | FK → Partner, null | gesetzt = „Rechnung an Partner" (FineSolutions-Modell); leer = Rechnung an den Kunden selbst |
| OdooId | int, null, unique | Import-Referenz |
| Notiz | nvarchar(max), null | |

Die beiden Partner-FKs bilden die zwei realen Modelle ab: CSB (Vermittlung,
Endkunde bleibt Rechnungspartner) und FineSolutions (Partner ist Rechnungsempfänger,
Endkunde wird trotzdem als Kunde geführt). Das Band „Endkunde via Partner ·
Rechnung an Partner" im Akten-Kopf leitet sich direkt daraus ab.

### Partner
Eigener Kontakttyp mit Provisionsmodell (Leitplanke): `Name`, Adressfelder,
`Email`, `Telefon`, `Provisionsmodell` (Enum: TippProvision / Vertriebspartner),
`ProvisionProzent` (decimal(5,2), z. B. 15.00), `OdooId?`, `Aktiv`.

### Ansprechpartner

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| KundeId | FK → Kunde | |
| Anrede | Enum | Keine / Herr / Frau — getrennte Felder (Odoo-Ärgernis) |
| Titel | nvarchar(50), null | „Dr." |
| Vorname | nvarchar(100), null | leer erlaubt (Sammelpostfächer) |
| Nachname | nvarchar(100) | |
| Position | nvarchar(100), null | „GF", „Einkauf" |
| Email | nvarchar(200), null | Grundlage der E-Mail-Zuordnung (Phase 2) |
| TelefonFestnetz / TelefonMobil | nvarchar(50), null | CTI-Klickziele |
| Rollen | int (Flags-Enum) | Vertrag, Technik/Tickets, Rechnungsempfang |
| Aktiv | bit | |
| OdooId | int, null | |

**Briefanrede wird nie gespeichert**, sondern immer berechnet
(`Ansprechpartner.Briefanrede()`): „Sehr geehrte Frau X" / „Sehr geehrter Herr Y" /
ohne Anrede „Sehr geehrte Damen und Herren".

### Adresse
`KundeId`, `Typ` (Enum: Hauptsitz / Rechnung / Sonstige), `Zusatz?`, `Strasse`,
`Plz`, `Ort`, `Land` (ISO-2, Default `DE`), `Aktiv`. Abweichende
Rechnungsanschrift = eigene Adresse mit Typ `Rechnung`.

## Verträge (`Rausoft.Erp.Domain.Contracts`)

### Vertrag

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| Vertragsnummer | nvarchar(20), unique | aus Nummernkreis |
| KundeId | FK → Kunde | |
| Status | Enum | Entwurf / Aktiv / Gekuendigt / Beendet |
| Beginn | date | |
| MindestlaufzeitMonate | int, null | |
| VerlaengerungMonate | int, null | automatische Verlängerung |
| KuendigungsfristMonate | int, null | |
| GekuendigtZum | date, null | |
| Notiz | nvarchar(max), null | |
| OdooId | int, null | |
| Bezeichnung | nvarchar(200), null | frei vergeben, reine Handpflege (11/2026) |
| HauptvertragId | FK → Vertrag, null | Anhang eines anderen Vertrags (11/2026) |

**Umbenennen und Zusammenfassen** (Migration `VertragBezeichnungUndAnhaenge`, 24.11.2026):
Die `Bezeichnung` steht in allen Listen neben der Nummer; Bestandsscan und Odoo-Import
schreiben sie nie. Über `HauptvertragId` wird ein Vertrag einem Hauptvertrag derselben
Vertragspartei als **Anhang** zugeordnet — gruppiert wird nur die Anzeige, beide
Datensätze behalten Nummer und Dokumente (kein Verschmelzen, Dokumente bleiben
unverändert). Regeln in `VertragsGruppe`: nicht an sich selbst, nur gleiche
Vertragspartei, genau eine Ebene (keine Ketten, keine Kreise). Für Anhänge gelten
Status, Laufzeit und Kündigung des Hauptvertrags; die eigenen Werte bleiben gespeichert
und gelten nach dem Lösen wieder. Anhänge zählen deshalb in Vertragsliste, Kennzahlen
und Kundenkategorie nicht extra. Wird ein Hauptvertrag gelöscht, werden seine Anhänge
vorher gelöst.

Kündigungstermine werden aus Beginn/Laufzeit/Frist **berechnet**, nicht gespeichert.
Erinnerungen laufen ab Phase 2 über Aufgaben/Wiedervorlage. `AngebotId` (FK) kommt
in Phase 3 dazu (Kette Angebot → Vertrag).

### Vertragsbestandteil
Typisiert (explizite Anforderung: „Wer hat eine Sondervereinbarung?"):
`VertragId`, `Typ` (Enum: Lizenzvertrag / Avv / Nda / Sondervereinbarung /
Nachtrag / Sonstiges), `Titel`, `Beschreibung?`, `UnterzeichnetAm?`.
`GehoertZuId?` (FK → Vertragsbestandteil, Migration `VertragsbestandteilAnlagen`,
24.11.2026): Anlage zu einem anderen Bestandteil **derselben Akte** — reine
Anzeige-Gruppierung, genau eine Ebene (Regeln: `VertragsGruppe.AnlageFehler`),
reine Handpflege.

### Vertragsdokument
Unveränderliche Versionen (Leitplanke) — Dateien bleiben im bestehenden
Ablageverzeichnis, das System speichert Pfad + Prüfsumme:

| Feld | Typ | Anmerkung |
|---|---|---|
| Id | int PK | |
| VertragsbestandteilId | FK | |
| Version | int | unique je Bestandteil, aufsteigend |
| Dateipfad | nvarchar(500) | UNC/lokaler Pfad im Ablageverzeichnis |
| DateinameOriginal | nvarchar(260) | |
| Sha256 | char(64) | Prüfsumme |
| ErstelltAm | datetime2 | |
| ErstelltVonId | FK → Mitarbeiter | |

Zeilen werden **nie geändert oder gelöscht** — neue Version = neue Zeile
(im DbContext technisch erzwungen).

## Vorgänge (`Rausoft.Erp.Domain.Vorgaenge`, Migration `Vorgaenge` 28.10.2026)

Bestellung → Teilaufgaben je Bereich (ANFORDERUNGEN.md, „Vorgänge"). Regeln
zentral in `VorgangsLogik` (Schritte erzeugen, Abhängigkeiten, Fristen, Status).

### Vorgangstyp / VorgangstypSchritt
Vorlage mit Name (eindeutig), Beschreibung, `Aktiv` (deaktivieren statt löschen)
und `Stand` (zählt bei jeder Schrittänderung hoch). Schritte: `Nr` (1…n, eindeutig
je Typ), Titel, Bereich, `FristTage`, `WartetAufNr` (optional, nur auf frühere
Schritte), `Bedingung` (z. B. „Schulung bestellt"), `Benachrichtigung`
(Keine/Mail/Teams), `Pflichtfeld` (z. B. „Mandanten-ID"), `AutoAbhaken`
(Nie/OdooRechnung/VertragUnterschrieben).

### Vorgang
Kunde, Vorgangstyp + `VorgangstypStand` beim Anlegen, Titel, `OdooAuftrag`
(S…, Übergang), `Hinweis` (≤ 1000, überall sichtbar), Start, Ersteller,
`AbgeschlossenAm` (gepflegt, sobald alle Schritte erledigt/entfallen),
`StrangSchluessel`/`StrangName` (aus dem Odoo-Verlauf zum Auftrag, sonst
`vorgang:{Id}`). Der Status (Neu/Läuft/Wartet auf Kunden/Hängt/Abgeschlossen)
wird nicht gespeichert, sondern berechnet.

### Aufgabe (Erweiterung für Vorgangsschritte)
`VorgangId`, `Reihenfolge`, `WartetAufId` (FK → Aufgabe), `Herkunft`
(Vorlage/Manuell), `FristTage`, `Wiedervorlage`, `EntfallenGrund`
(entfernt/bedingung), `Pflichtfeld` + `PflichtfeldWert`, `Benachrichtigung`,
`AutoAbhaken`. Neue Status: `WartetAufKunden` (5), `Entfallen` (6). Schritte
werden beim Anlegen aus der Vorlage **kopiert** — Vorlagenänderungen wirken nicht
auf laufende Vorgänge. Jede Änderung schreibt eine Aktivität mit
`VerweisTyp = Vorgang` in den Strang des Vorgangs.

## Aus Odoo gespeiste Tabellen (Nachtrag 07.12.2026)

Diese Tabellen entstanden für den Parallelbetrieb mit Odoo. Welche Funktion daran
hängt und wie sie ohne Odoo gelöst wird, steht in `ODOO-ABHAENGIGKEITEN.md`.

### Abo / AboPosition (`Subscriptions`)
Vollständig aus Odoo importiert (`sale.order` mit `is_subscription`), **ohne Preise**.

| Feld | Anmerkung |
|---|---|
| KundeId | FK → Kunde |
| Nummer | Odoo-Auftragsnummer, z. B. „S01193“ |
| Status | Entwurf / Laufend / Abgeloest / Beendet |
| IntervallMonate | aus dem Odoo-Abrechnungsplan |
| Beginn, LaufzeitBeginn, NaechsteVerlaengerung, Ende | `LaufzeitBeginn` aus einem Odoo-Studio-Feld |
| OdooId | `sale.order`-ID, Schlüssel für den wiederholbaren Import |
| OdooStatus, OdooAboStatus | Rohwerte `state` und `subscription_state` |
| VorgaengerOdooId, UrsprungOdooId, Auftragsdatum | Grundlage der Abo-Historie (`AboHistorie`, wird berechnet, nicht gespeichert) |

`AboPosition`: `AboId`, `Produkt`, `Menge`.

### Anfrage (`Customers`)
Website-Anfrage, von Hand aus dem Mailtext erfasst oder aus Odoo (`crm.lead`) übernommen.

- Eingang: `EingegangenAm`, `ErfasstAm`, `ErfasstVonId`, `Formular`, `Website`.
- Absender: `Firma`, `Vorname`, `Nachname`, `Email`, `Telefon`, `Nachricht`,
  `DatenschutzBestaetigt`; `KundeId` (optional, Zuordnung zum Kundenbestand).
- Herkunft: `Quelle`, `Medium`, `Kampagne`, `KampagnenNr`, `Suchbegriff`,
  `Anzeigenvariante`, `Verweis`, `Einstiegsseite`, `LetzteSeite`, `ErsterBesuch`,
  `UeberAnzeige`.
- Klick-Kennungen: `Gclid`, `Gbraid`, `Wbraid`, `Msclkid`,
  `KlickKennungenGeloeschtAm` (werden nach 90 Tagen gelöscht, nie nach Odoo geschickt).
- Odoo: `OdooLeadId` (Verkaufschance in der Produktiv-Datenbank), `Ergebnis`
  (Offen / Gewonnen / Verloren, kommt aus Odoo), `VerlustGrund`.

### AnfrageOdooAnlage (`Customers`)
Stand des Anlegens einer Anfrage in Odoo — **eine Zeile je Anfrage und Odoo-Datenbank**,
weil Odoo-Nummern nur in der Datenbank gelten, in der sie vergeben wurden.
`AnfrageId`, `Ziel` (Test / Produktiv), `Datenbank` (Rechner/Datenbankname), `Stand`
(Unvollstaendig / Fertig), `BegonnenAm`, `BegonnenVonId`, `AbgeschlossenAm`,
`LaeuftSeit` (Sperre gegen Doppelläufe); je Schritt die Odoo-Nummer und ob neu
angelegt: `FirmaId`/`FirmaNeu`, `KontaktId`/`KontaktNeu`,
`HauptansprechpartnerErledigt`, `LeadId`/`LeadNeu`, `AktivitaetId`/`AktivitaetErledigt`;
`LetzterFehler`, `FirmendatenFehlen`, `FirmendatenGeprueftAm`.

### Textbaustein / TextbausteinAnhang (`Shared`)
Mailvorlage, hier angelegt oder aus Odoo (`mail.template`) übernommen.
`Name`, `Betreff`, `InhaltHtml`, `Verwendung`, `Hinweise`, `Aktiv`; Herkunft `OdooId`,
`OdooModell`, `OdooStand`; `LokalGeaendert` schützt vor dem Überschreiben durch eine
erneute Übernahme; `GeaendertAm`/`GeaendertVonId`; `EntferntAm`/`EntferntVonId`
(Merker, damit die Übernahme die Vorlage nicht zurückholt).
`TextbausteinAnhang`: `Dateiname`, `Groesse`, `Inhalt` (Datei in der Datenbank),
`OdooId`, `OdooStand` (Prüfsumme), `UebernommenAm`.

### VerkaufsMerker (`Vorgaenge`)
Das Angebot selbst bleibt in Odoo; hier steht nur die `Nummer` (S…) mit dem, was die
Kundenzentrale dazu weiß: `AusgeblendetAm`/`AusgeblendetVonId`/`AusblendGrund`,
`NachfassAufgabeId`, `NachfassZuletztAm`, `NachfassAnzahl`.

### Bankumsatz (`Zahlungen`)
Zahlungseingang aus einem eingelesenen Kontoauszug.

| Feld | Anmerkung |
|---|---|
| Fingerabdruck | eindeutig, verhindert doppeltes Einlesen |
| Auftragskonto, Buchungstag, Valuta, Buchungstext, Verwendungszweck, Zahler, Betrag, Waehrung | aus der Auszugsdatei |
| Datei, ImportiertAm | Herkunft |
| Status | Klaerung / Zugeordnet / Gebucht / Ignoriert / BuchungUnklar |
| Hinweis | Klartext für die Seite „Zahlungen“ |
| Rechnung, RechnungKunde, KundeId | zugeordnete Odoo-Rechnung |
| Automatisch, ZugeordnetAm, ZugeordnetVonId | wer zugeordnet hat |
| GebuchtAm, GebuchtZiel, GebuchtIn, OdooZahlungId | in welche Odoo-Datenbank gebucht wurde |

### Zahlungslage / ZahlungswarnungAussetzung (`Zahlungen`)
`Zahlungslage`: je Kunde die Lage der offenen Rechnungen für die Warnung in der Akte —
**ohne Beträge**: `KundeId`, `Rechnungen` (Anzahl), `AeltesteRechnung`,
`AeltesteFaellig`, `GemahntAm` (Mahndatum aus Odoo). Die Tabelle wird bei jedem
Abgleich mit Odoo vollständig ersetzt.
`ZahlungswarnungAussetzung`: `KundeId`, `Grund`, `Bis`, `ErstelltAm`, `ErstelltVonId` —
reine Handpflege, bleibt beim Abgleich erhalten.

### Odoo-Bezüge in bestehenden Tabellen
- `Kunde`: zusätzlich `MerkmalePruefen` (vom Import gesetzt, wenn sich der Kunde in
  Odoo geändert hat) und `ArchiviertAm`.
- `Ansprechpartner`: `OdooOffen` (Flags je Feld: hier geändert, steht noch nicht in
  Odoo) und `OdooHinweis`.
- `Adresse`: `OdooId` der Odoo-Unteradresse.
- `Aktivitaet`: `Quelle` (u. a. OdooImport), `OdooId` (`mail.message`), `OdooModell`,
  `OdooResId`, `StrangSchluessel`/`StrangName`, `Bezug`, `Stufe`/`FilterGrund`.
- `AktivitaetAnhang`: `OdooId` (`ir.attachment`); `RelativerPfad` leer = die Datei
  liegt nur in Odoo.
- `Aufgabe`: `OdooId` (`mail.activity`), `Quelle`, `ZustaendigName` (Odoo-Benutzer
  ohne Mitarbeiter-Zuordnung).

## DSGVO & Löschkonzept (Leitplanke, Umsetzung fortlaufend)

- Personenbezogen sind v. a. Ansprechpartner: statt Hard-Delete
  **Anonymisierung** (Name/Kontaktdaten überschreiben, Datensatz-ID bleibt für
  Timeline/Audit-Integrität erhalten).
- Audit-Log und Timeline referenzieren nur IDs; Inhalte mit Personenbezug
  (Gesprächsnotizen) werden beim Anonymisieren mitbehandelt.
- Keine Geheimnisse im Klartext (siehe CLAUDE.md): dieses Modell speichert
  bewusst keinerlei Credentials; kommende Konfigurationen (SMTP Phase 2)
  werden verschlüsselt abgelegt (ASP.NET Data Protection + DPAPI).
