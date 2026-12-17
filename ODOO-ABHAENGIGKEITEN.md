# Odoo-Abhängigkeiten der Kundenzentrale

Stand: 2026-12-15 (Erstfassung 2026-12-07, aus dem Code und den Projektdokumenten erhoben)

## Zweck

Die Kundenzentrale läuft bis zur Ablösung als Hybridsystem neben Odoo. Dieses
Dokument hält fest,

- an welchen Stellen die Kundenzentrale Daten aus Odoo braucht oder nach Odoo schreibt,
- welche Odoo-Funktion dafür weiterlaufen muss (Abschalt-Sicht),
- wie die Stelle ohne Odoo gelöst wird, sobald das entschieden ist.

**Pflege:** Jede Änderung, die einen Odoo-Zugriff hinzufügt, ändert oder entfernt,
zieht dieses Dokument im selben Zug nach (Regel steht in `CLAUDE.md`). Die Nummern
(K1, V3 …) bleiben stabil; abgelöste Einträge bleiben mit Status „abgelöst“ stehen.

**Status-Werte:** `hängt an Odoo` · `Ablösung entschieden` (Weg steht fest, noch
nicht gebaut) · `abgelöst` (läuft ohne Odoo) · `entfällt` (wird mit Odoo überflüssig).

„Offen“ in der Spalte „Lösung ohne Odoo“ heißt: noch nicht entschieden — siehe
Abschnitt 8.

## 1. Technischer Zugang

- **Protokoll:** JSON-RPC (`/jsonrpc`, `execute_kw`), Anmeldung mit Benutzer und
  API-Key. Der Code setzt Odoo Online in Version 19 voraus (Drosselung per
  HTTP 429, `formatted_read_group`).
- **Lesen:** `OdooImportDienst.VerbindenAsync` — Einstellungen `Odoo.Url`,
  `Odoo.Datenbank`, `Odoo.Benutzer`, Geheimnis `Odoo.ApiKey` (verschlüsselt).
  Das Testsystem liest ausschließlich aus der Odoo-Testdatenbank.
- **Schreiben:** `OdooSchreibZugang` mit Schreibziel `Aus` / `Test` / `Produktiv`
  (`OdooTest.SchreibZiel`, Standard `Aus`); Regeln in `OdooSchreibRegeln.cs`.
- **Die Verkaufschancen der Kundenzentrale schreiben nichts nach Odoo** (A4, A5
  lesen nur).
- **Geschrieben wird an genau vier Stellen:** Anfrage anlegen (A2),
  Ansprechpartner (K3), Kundennummer (K2), Zahlung buchen (Z2). Alles andere liest nur.
- **Odoo-Code:** Projekt `src/Rausoft.Erp.OdooImport` (auch von der API zur
  Laufzeit benutzt), Aufrufer in `src/Rausoft.Erp.Api/Dienste` und `Controllers`.

## 2. Abhängigkeiten nach Bereich

Spalte „Art“: **Import** = Massenlauf in die eigene Datenbank (nächtliche Aufgabe
oder Knopf in der Administration) · **Live** = Abfrage im Moment des Aufrufs ·
**Takt** = Hintergrunddienst in der App (nur Produktivsystem).

### Kunden und Stammdaten

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| K1 | Kundenstamm: Firmen, Adressen, USt-IdNr., Status, Betriebsart, Zuordnung Vertriebspartner (`OdooImporter`). Eigener Kunde ist nur eine eigenständige Firma: Was Odoo als Unternehmen meldet (`is_company`), aber unter einer Firma hängt (`parent_id`) und keine eigene KundenNr führt, wird Adresse bzw. Ansprechpartner des Kunden (`OdooKundenRegeln`, 08.12.2026 — Odoo meldet Rechnungsadressen mit USt-ID als Unternehmen). Steht eine KundenNr an mehreren eigenständigen Firmen, bekommt eine sie ohne Anhang (aktiv vor archiviert), die anderen „Nummer-OdooId“; nach Bereinigung in Odoo zieht der Import nach. Probelauf in der Administration | Import, liest | `res.partner` (Firmen und Unteradressen; `parent_id`, `type`, `is_company`, `active`) samt Studio-Feldern, `res.country` | Odoo — neue Kunden entstehen nur dort | Offen: Kunden in der Kundenzentrale anlegen und pflegen (in ANFORDERUNGEN als offener Punkt geführt) | hängt an Odoo |
| K2 | Kundennummer vergeben und in Odoo eintragen (`KundennummerDienst`, `KundennummerOdoo`) | Live, liest und schreibt | `res.partner.x_studio_kundenr` | Zähler: altes CRM bzw. Kundenzentrale; eine in Odoo vorhandene Nummer gewinnt | Rückschreiben entfällt; Zähler bleibt altes CRM, solange es läuft | hängt an Odoo |
| K3 | Ansprechpartner anlegen/ändern mit Rückschreiben (`AnsprechpartnerDienst`, `AnsprechpartnerOdoo`) | Import liest, Live schreibt | `res.partner` (Personen): Name, Anrede, Position, E-Mail, Telefon, aktiv | Kundenzentrale pflegt, Odoo erhält die bekannten Felder; Titel, Mobil, Notiz, Rolle „Vertrag“ nur in der Kundenzentrale | Rückschreiben entfällt | hängt an Odoo |
| K4 | Rollen Haupt-, Technik-Ansprechpartner, Rechnungsempfang und Rechnungs-E-Mail | Import, liest | `x_studio_hauptansprechpartner`, `x_studio_technischer_ansprechpartner`, `x_studio_e_mail_rechnungen` | Odoo (in der Akte nur lesbar) | Offen: Rollen in der Kundenzentrale pflegbar machen | hängt an Odoo |
| K5 | Vertriebspartner-Stammdaten (`Partner`) | Import, liest | `res.partner` über `x_studio_vertriebspartner` | Odoo (hier nur lesbar) | Offen | hängt an Odoo |
| K6 | Kennzeichen „gesperrt“ und „Wartung“ (ohne Haken = Vertrag gekündigt) | Import, liest | `x_studio_blocked`, `x_studio_wartung` | Odoo | Offen: Kündigung und Sperre in der Vertragsakte führen | hängt an Odoo |
| K7 | Verweise „in Odoo ↗“ (Kontakt, Nachricht, Anhang, Angebot, Projekt, Verkaufschance) | nur Link | Odoo-Weboberfläche | — | entfallen mit der Abschaltung; vorher ausblenden | entfällt |
| K8 | Interessent wird Kunde: In der Kundenzentrale angelegte Interessenten (`Kunde.Status = Interessent`, Nummer „I-…“, ohne `OdooId`) stehen nicht in Odoo. „Mit Odoo-Kontakt verbinden“ (`PUT api/kunden/{id}/odoo-kontakt`) trägt die Odoo-ID von Hand ein; der Kontakte-Import (K1) führt den Eintrag dann weiter und ersetzt die Interessenten-Nummer durch die KundenNr aus Odoo (`OdooImporter`, Ausnahme `Kundennummern.IstInteressent`) | kein eigener Odoo-Zugriff; wirkt über den Import K1 | `res.partner` `id`, `x_studio_kundenr` (über K1) | Odoo (Kundenstamm) | Entfällt mit E1: Sobald Kunden hier angelegt und nummeriert werden, wird aus dem Interessenten ohne Umweg ein Kunde | hängt an Odoo — **17.12.2026 gebaut, gegen Odoo nicht geprüft** |
| K9 | „Kunde in Odoo anlegen“ am Interessenten (`KundenOdooController`, 17.12.2026; nutzt `AnfrageOdooAnleger` in der Betriebsart „nur Kunde“): Vorschau mit Dublettensuche, dann Firma, Ansprechpartner und Hauptansprechpartner anlegen bzw. wiederverwenden, wahlweise mit Odoo-Anreicherung — **keine** Verkaufschance, keine Aktivität. Beim Schreiben in die Produktiv-Datenbank wird der Interessent verbunden (`Kunde.OdooId`, `Ansprechpartner.OdooId`); danach greift „Kundennummer vergeben“ (K2) | Live, liest und **schreibt** über `OdooSchreibZugang` (Ziel Aus/Test/Produktiv) | `res.partner` (`name`, `is_company`, `website`, `email`, `phone`, `parent_id`, `type`, `x_studio_vorname`, `x_studio_anrede`, `x_studio_hauptansprechpartner`), Anreicherung wie A3; gelesen zusätzlich die Auswahllisten der Verkaufschance (aus der gemeinsamen Vorschau) | Odoo (Kundenstamm) | Entfällt mit E1: Dann wird aus dem Interessenten hier ein Kunde, ohne Odoo | hängt an Odoo — **gegen das echte Odoo nicht geprüft** |

### Abos und Lizenzen

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| B1 | Abos mit Positionen ohne Preise, Laufzeiten, Abo-Historie; Karte „Betrieb & Lizenzen“ (`AboImporter`). Ein Abo auf eine Rechnungsadresse oder einen Ansprechpartner geht an den Kunden darüber (08.12.2026) | Import, liest | `sale.order` mit `is_subscription`, `sale.order.line`, `x_studio_startdatum_laufzeit` | Odoo („echtes Abo → in Odoo pflegen“) | Phase 4: eigene Abos und wiederkehrende Rechnungen. Eigenes Abo-Modell gebaut 15.12.2026 (Probe-Abos ohne Odoo-Zugriff: Preise, Verlängerung, Bestellnummer, Erneuerung, Erweiterung); Rechnungslauf im Schatten für Probe-Abos gebaut 15.12.2026; es fehlen die Preise der Odoo-Abos, der Vergleich mit den Odoo-Rechnungen, PDF/ZUGFeRD und der Versand | hängt an Odoo |
| B2 | Laufzeitdaten in Bestandsverträgen (Beginn, Mindestlaufzeit, Verlängerung) | Import, liest | wie B1 | Odoo | mit B1 | hängt an Odoo |
| B3 | World-Check-Lizenzen im Margenrechner | aus B1 | importierte Abos | Odoo | mit B1 | hängt an Odoo |
| B4 | Angebotsnummer und `{{Angebotsdatum}}` beim Vertrag aus Vorlage | aus B1 | `sale.order.name`, `date_order` | Odoo | Phase 3: eigenes Angebotsmodul | hängt an Odoo |

### Verkauf: Angebote, Aufträge, Projekte, Vorgänge

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| V1 | Angebot, Auftragsbestätigung und Rechnungsversand selbst | findet in Odoo statt | Verkauf, Fakturierung | Odoo (Entscheidung 28.10.2026) | Phase 3 Angebote, Phase 4 Rechnungen (ZUGFeRD) | hängt an Odoo |
| V2 | Seite „Angebote“: offene Angebote und Aufträge, Nachfass-Aufgaben, Wochenmail (`VerkaufsUeberwachung`, `OffeneVerkaeufe`) | Live und Takt stündlich, liest | `sale.order`, `res.partner`, `res.users` | Odoo; nur die Nummer wird hier gemerkt | Phase 3: Liste aus dem eigenen Angebotsmodul | hängt an Odoo |
| V3 | Aufträge, die noch als Odoo-Projekt laufen (`AuftragsProjekte`) | Live und Takt, liest | `project.project`, `project.task`, `crm.lead` | Odoo nur für Altprojekte; neue Aufträge laufen als Vorgang | entfällt, sobald die letzten Odoo-Projekte abgeschlossen sind | entfällt |
| V4 | Auftragsauswahl beim Anlegen eines Vorgangs (`KundenAuftraege`) | Live, liest; Ausweichweg über importierte Daten | `sale.order`, `sale.order.line` | Odoo | Phase 3: Vorgang entsteht automatisch aus dem gewonnenen Angebot | hängt an Odoo |
| V5 | Vorgangsschritt „Rechnung in Odoo stellen“ hakt sich selbst ab (`VorgangsAbgleichDienst`, `AuftragsRechnungen`) | Takt stündlich und Knopf, liest | `account.move` über `invoice_origin` | Odoo | Phase 4: Abgleich gegen eigene Rechnungen; Schritt umbenennen | hängt an Odoo |
| V6 | Vorgang mit dem Odoo-Verlauf des Auftrags verknüpfen | aus T1 | importierter Chatter zu `sale.order` | — | entfällt für neue Aufträge | entfällt |

### Zahlungen, offene Posten, Mahnstatus

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| Z1 | Offene Posten (Seite „Zahlungen“, Wochenbericht) (`OffenePosten`) | Live und Takt, liest | `account.move` (offene Ausgangsrechnungen) | Odoo führt die Rechnungen | Phase 4: eigene Rechnungen und offene Posten | hängt an Odoo |
| Z2 | Kontoauszug einlesen, Zahlung zuordnen und in Odoo buchen (`ZahlungsDienst`, `ZahlungsBucher`) | Live und Takt, liest und **schreibt** | `account.payment.register`, `account.journal`, `account.move` | Kundenzentrale bucht in Odoo; der Auszug wird nicht mehr in Odoo eingelesen | Phase 4: derselbe Ablauf bucht gegen eigene Rechnungen (entschieden) | Ablösung entschieden |
| Z3 | Schon in Odoo bezahlte Rechnungen erkennen (`BezahlteRechnungen`) | Live und Takt, liest | `account.move`, `account.partial.reconcile`, `account.move.line` | Odoo | mit Z2 | hängt an Odoo |
| Z4 | Zahlungswarnung und Lage „Buchhaltung“ in der Kundenakte (`ZahlungslageDienst`) | Takt stündlich in eigene Tabelle, liest | offene Rechnungen wie Z1, Mahndatum `account.move.last_reminder` | Odoo | Offene Posten aus Phase 4; **Mahnstatus offen** (eigenes Mahnwesen oder DATEV?) | hängt an Odoo |

### Anfragen und CRM

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| A1 | Alte Website-Anfragen übernehmen, Ausgang offen/gewonnen/verloren nachziehen (`AnfragenImporter`) | Import auf Knopf, liest | `crm.lead` samt Studio-Feldern, `crm.stage` | Odoo für den Ausgang | Eigene Pipeline ist gebaut (15.12.2026): Der Ausgang entsteht an der Verkaufschance der Kundenzentrale. Der Lauf wird überflüssig, sobald der Vertrieb umgezogen ist (A4) | Ablösung entschieden |
| A2 | „Anfrage in Odoo anlegen“: Firma, Kontakt, Hauptansprechpartner, Verkaufschance, Aktivität (`AnfrageOdooAnleger`) | Live, liest und **schreibt** | `res.partner`, `crm.lead`, `mail.activity`, `crm.stage`, `crm.tag`, `utm.*`, `res.users` | Erfassung hier, Verkaufschance in Odoo | Knopf „Verkaufschance anlegen“ an der Anfrage legt die Chance in der eigenen Pipeline an (gebaut 15.12.2026). „In Odoo anlegen“ bleibt bis zum Umzug des Vertriebs daneben stehen und wird dann entfernt | Ablösung entschieden |
| A4 | Offene Verkaufschancen einmalig in die eigene Pipeline übernehmen: Stufen, Verkäufer, geplante Aktivitäten (`VerkaufschancenImporter`, Lauf „chancen-import“, Probelauf „chancen-probe“) | Import auf Knopf (Administration → Odoo), liest | `crm.lead`, `crm.stage`, `res.partner`, `res.users`, `mail.activity` | Odoo bis zur Übernahme, danach die Kundenzentrale | Einmaliger Lauf zum Umzug des CRM; danach entfällt er. Übernommene Aktivitäten werden eigene Aufgaben (`Aufgabe.AbgeloestOdooId`) und vom Chatter-Import (T3) nicht mehr angefasst | entfällt nach dem Umzug |
| A6 | Automatischer Stufenwechsel „in Odoo ein Angebot angelegt“ (`VerkaufschancenAutomatik.AngeboteNachziehenAsync`, läuft am Ende des Abo-Imports und stündlich in der Prüfung der offenen Angebote) | aus dem Abo-Import (B1) und aus der Live-Abfrage der offenen Angebote (V2), kein eigener Odoo-Zugriff | `Abo.Nummer`, `OdooStatus`, `Auftragsdatum` | Odoo für Angebote | Mit dem eigenen Angebotsmodul am Stichtag löst das Anlegen des Angebots den Wechsel sofort aus | hängt an Odoo |
| A7 | Stufenwechsel durch ein Angebot aus der Kundenzentrale (`VerkaufschancenAutomatik.AngebotAngelegtAsync`, 17.12.2026): Ein eigenes Angebot zur Verkaufschance hebt sie sofort in die Stufe mit dem Haken „Angebot“ — derselbe Haken wie A6 | kein Odoo-Zugriff | entfällt | Kundenzentrale | Ist die Lösung ohne Odoo für A6; bis zum Stichtag gelten beide Wege nebeneinander | frei von Odoo |
| A5 | Seite der Verkaufschance: „Angebote in Odoo“, „Was der Kunde erhalten hat“ (Angebote) und Hinweis „in Odoo ist Auftrag S… bestätigt“ | aus dem Abo-Import (B1), kein eigener Odoo-Zugriff | `Abo.Nummer`, `OdooStatus`, `Auftragsdatum` | Odoo für Angebote | Mit dem eigenen Angebotsmodul am Stichtag: Angebot und „gewonnen“ hängen direkt zusammen | hängt an Odoo |
| A3 | Firmendaten anreichern (Adresse, USt-IdNr.) über die Odoo-Anreicherung | Live, über Odoo | `res.partner` `enrich_by_domain`, `autocomplete_by_name`, `enrich_by_duns` (Odoo-IAP, vermutlich kostenpflichtig) | Odoo-Dienst | **Offen:** eigener Anreicherungsdienst oder Handeingabe | hängt an Odoo |

### Verlauf, Aufgaben, Mailvorlagen

| Nr. | Funktion | Art / Richtung | Odoo-Daten | Führend heute | Lösung ohne Odoo | Status |
|---|---|---|---|---|---|---|
| T1 | Odoo-Chatter in der Kunden-Timeline, „Status“-Kasten aus Angebots-, Auftrags- und Rechnungsereignissen (`ChatterImporter`, `ChatterFilter`) | Import, liest | `mail.message`, `mail.tracking.value`, `mail.message.subtype`, dazu `crm.lead`, `sale.order`, `account.move` | Odoo für alles, was dort geschieht | Neue Ereignisse entstehen in der Kundenzentrale; der Import wird zum einmaligen Altbestand | hängt an Odoo |
| T2 | Anhänge des Chatters; ohne Archivlauf liegt die Datei nur in Odoo | Import, liest | `ir.attachment` | Odoo | **Vor der Abschaltung einmal alle Anhänge laden** (Haken „Anhänge laden“ in der Administration) | hängt an Odoo |
| T3 | Geplante Odoo-Aktivitäten als Aufgaben (hier nur lesbar, werden beim Import erledigt) | Import, liest | `mail.activity` | Odoo für diese Aufgaben | Aufgaben nur noch in der Kundenzentrale; Rest einmalig übernehmen | hängt an Odoo |
| T4 | Mailvorlagen als Textbausteine übernehmen (`MailVorlagenLeser`) | Live auf Knopf, liest | `mail.template`, `ir.attachment`, `ir.model.data` | Kundenzentrale, sobald übernommen (lokale Änderung ist geschützt) | Nach der letzten Übernahme abgeschlossen; Übernahme-Knöpfe entfernen | Ablösung entschieden |
| T5 | E-Mail-Signatur „Aus Odoo holen“ (`BenutzerSignatur`) | Live auf Knopf, liest | `res.users.signature` | Kundenzentrale, sobald geholt | Knopf entfernen | entfällt |

### Administration und Werkzeuge

| Nr. | Funktion | Art | Lösung ohne Odoo | Status |
|---|---|---|---|---|
| W1 | Administration → Odoo: Verbindung, Import-Knöpfe, Chatter-Läufe | Bedienung für K1, B1, T1, A1 | entfällt | entfällt |
| W2 | Odoo-Testdatenbank und Schreibziel (alle 14 Tage neu einrichten) | Schutz vor Schreiben in die echte Datenbank | entfällt | entfällt |
| W3 | Auswertungen: Chatter-Analyse, Anfragen-Analyse, Mahnstatus prüfen, **Produkte prüfen** (`ProduktAnalyse`, 15.12.2026: `product.template`, `product.product`, `product.template.attribute.line`, `product.attribute.value`, `product.pricelist.item` nur gezählt, `sale.order`, `sale.order.line`; ohne Preise und Kundennamen — Grundlage für den eigenen Produktkatalog) | Diagnose, liest | entfällt | entfällt |
| W4 | Produktiv-Reset: setzt voraus, dass die Odoo-Importe den Bestand neu aufbauen | einmalig zum Start | nach der Abschaltung nicht mehr möglich — vorher klären, ob noch gebraucht | hängt an Odoo |

## 3. Was in Odoo weiterlaufen muss (Abschalt-Sicht)

Eine Odoo-Funktion darf erst abgeschaltet werden, wenn alle genannten Einträge
abgelöst sind.

| Odoo-Funktion | Wird gebraucht von |
|---|---|
| Kontakte (`res.partner`) | K1–K6, A2, V2, T1 |
| Verkauf (`sale.order`) | V1, V2, V4, B4, T1 |
| Abonnements (`is_subscription`, `plan_id`, `subscription_state`) | B1–B3 |
| Fakturierung (`account.move`, Zahlungen, Journale) | V1, V5, Z1–Z4, T1 |
| Mahnwesen (Feld `last_reminder`; liefernde Odoo-App nicht geprüft) | Z4 |
| CRM (`crm.lead`, Stufen, Stichwörter, `utm`) | A1, A2, A4, T1 |
| Projekte (`project.project`, `project.task`) | V3 |
| Diskussion/Chatter und Aktivitäten (`mail.message`, `mail.activity`) | T1–T3, A2 |
| Mailvorlagen (`mail.template`) | T4 |
| Benutzer (`res.users`: Login = Mitarbeiter-E-Mail, Signatur) | V2, A2, T1, T5 |
| Partner-Anreicherung (IAP) | A3 |
| Studio (eigene Felder, siehe Abschnitt 4) | K1, K2, K4–K6, B1, A1, A2 |

**Früh abschaltbar** (sobald der letzte Lauf erledigt ist): Mailvorlagen (T4),
Signatur (T5), Projekte (V3, wenn die Altprojekte beendet sind).

**Zuletzt abschaltbar:** Kontakte, Verkauf, Abonnements, Fakturierung — daran
hängt der Kern (K1, B1, V1, Z1).

**Umstellung gesamthaft (MP 15.12.2026):** Verkauf, Abonnements und Fakturierung
werden **zusammen an einem Stichtag** abgelöst, nicht einzeln. Bis dahin bleibt
Odoo dafür führend und die Kundenzentrale liest nur; es kommt kein neuer
Schreibweg für Angebote oder Abos nach Odoo hinzu. Die S-Nummern laufen danach in
der Kundenzentrale weiter. Vor dem Stichtag rechnet die Kundenzentrale im
Schattenlauf mit und vergleicht mit den Odoo-Rechnungen (braucht dafür die Preise
der Abo-Positionen aus Odoo — neuer Lesezugriff, wird bei B1 eingetragen, sobald
gebaut). **CRM (A1, A2) darf früher umziehen.** Odoo ist bis Mitte 2028 bezahlt;
Stichtag offen (E9). Einzelheiten: `ANFORDERUNGEN.md`, Abschnitt „Umstellung von
Angebot, Abo und Rechnung“.

## 4. Eigene Odoo-Felder (Studio), auf die sich der Code verlässt

Wird eines dieser Felder in Odoo umbenannt oder gelöscht, bricht die genannte Funktion.

| Modell | Felder | Benutzt von |
|---|---|---|
| `res.partner` | `x_studio_kundenr` | K1, K2, T1 |
| `res.partner` | `x_studio_vorname`, `x_studio_nachname`, `x_studio_anrede`, `x_title_custom` | K3, A2 |
| `res.partner` | `x_studio_hauptansprechpartner`, `x_studio_technischer_ansprechpartner`, `x_studio_e_mail_rechnungen` | K4, A2 |
| `res.partner` | `x_studio_hosting`, `x_studio_vertriebspartner`, `x_studio_blocked`, `x_studio_wartung` | K1, K5, K6 |
| `sale.order` | `x_studio_startdatum_laufzeit` | B1, B2 |
| `crm.lead` | `x_studio_form_source`, `x_studio_page_url`, `x_studio_utm_*`, `x_studio_gad_*`, `x_studio_gclid`, `x_studio_gbraid`, `x_studio_wbraid`, `x_studio_msclkid`, `x_studio_doc_referrer`, `x_studio_landing_page`, `x_studio_last_page_before_form`, `x_studio_first_touch_at` | A1, A2 |
| `crm.lead` | `x_studio_vorname`, `x_studio_ap_name`, `x_studio_ap_e_mail`, `x_studio_ap_terlefon`, `x_studio_intent`, `x_studio_intent_detail`, `x_studio_channel`, `x_studio_stimmt_den_datenschutzerklrung_zu` | A1, A2 |

## 5. Odoo-Bezüge im eigenen Datenmodell

Diese Spalten verweisen auf Odoo-Datensätze. Nach der Abschaltung bleiben sie als
Herkunftsnachweis stehen, dürfen aber für keine Funktion mehr nötig sein.

| Entität | Felder |
|---|---|
| `Kunde` | `OdooId`, `KundennummerOdooOffen`, `KundennummerOdooHinweis`, `MerkmalePruefen`; vorläufige Kundennummer = Odoo-ID |
| `Ansprechpartner`, `Adresse`, `Partner`, `Vertrag` | `OdooId`; beim Ansprechpartner zusätzlich `OdooOffen`, `OdooHinweis` |
| `Abo` | `Nummer` (S…), `OdooId`, `OdooStatus`, `OdooAboStatus`, `VorgaengerOdooId`, `UrsprungOdooId` |
| `Anfrage`, `AnfrageOdooAnlage` | `OdooLeadId`, `Ergebnis`, `VerlustGrund`; Anlagestand je Odoo-Datenbank |
| `Verkaufschance`, `VerkaufsStufe` | `OdooLeadId` (macht die Übernahme wiederholbar), `VerkaeuferName` (Odoo-Benutzer ohne Mitarbeiter-Konto); `OdooId` der Stufe |
| `Aufgabe` | `AbgeloestOdooId`: Odoo-Aktivität, die bei der Übernahme einer Verkaufschance zur eigenen Aufgabe wurde |
| `Aktivitaet`, `AktivitaetAnhang`, `Aufgabe` | `OdooId`, `OdooModell`, `OdooResId`, Strang-Schlüssel, `Bezug` (z. B. „Auftrag S01194“) |
| `Textbaustein`, `TextbausteinAnhang` | `OdooId`, `OdooModell`, `OdooStand` |
| `Vorgang`, `VerkaufsMerker` | `OdooAuftrag` bzw. `Nummer` (S…) |
| `Bankumsatz`, `Zahlungslage` | `Rechnung`, `GebuchtZiel`, `GebuchtIn`, `OdooZahlungId`; `GemahntAm` |

Einstellungen: `Odoo.*`, `OdooTest.*`, `Anfragen.OdooUebersprungen`,
`Anfragen.OdooVorbelegung`, `Zahlungen.OdooJournal`; Geheimnisse `Odoo.ApiKey`,
`OdooTest.ApiKey`.

## 6. Betriebsvoraussetzungen, solange Odoo läuft

- **API-Benutzer und -Key** in Odoo. Für das Schreibziel „Produktiv“ braucht der
  Benutzer Schreibrechte auf Kontakte, CRM, Aktivitäten und Zahlungen
  (`DEPLOYMENT.md`). Der echte Key gehört nicht ins Testsystem.
- **Geplante Aufgabe „Kundenzentrale Odoo-Import“** auf dem Server, täglich 03:00
  (`import`, `abos`, wahlweise `chatter-import`). Fällt sie aus, veralten K1, B1 und T1.
- **Hintergrunddienste in der App** (nur Produktivsystem, etwa stündlich):
  Verkauf (V2, V3), Vorgangs-Abgleich (V5), Zahlungen (Z1–Z4; Eingangsordner alle 2 Minuten).
- **Odoo-Testdatenbank** alle 14 Tage neu einrichten (W2).
- **n8n-Workflow „ID.prove Website Lead Tracking to Odoo“:** A2 bildet seine Regeln
  nach. Ob und wann der Workflow abgeschaltet wird, ist nirgends festgehalten.
- **Verhalten bei Odoo-Ausfall:** Die Akte wartet nie auf Odoo. Live-Listen zeigen
  einen Hinweis und bleiben leer; Schreibvorgänge (K2, K3, Z2) bleiben lokal
  gespeichert, werden als „noch nicht in Odoo“ markiert und lassen sich nachholen.

## 7. Vor der Abschaltung einmalig zu erledigen

1. Alle Chatter-Anhänge in die eigene Ablage laden (T2) — sonst sind sie weg.
2. Letzter vollständiger Lauf: Kontakte, Abos, Chatter, Anfragen (K1, B1, T1, A1).
3. Alle offenen Rückschreibungen abarbeiten oder bewusst verwerfen (K2, K3).
4. Offene Odoo-Aktivitäten als eigene Aufgaben übernehmen (T3).
5. Vorläufige Kundennummern (= Odoo-ID) durch echte ersetzen (K2).
6. Alte Rechnungen und Angebote archivieren (Excelliste und Datei-Archiv; in
   Phase 3/4 vorgesehen).
7. Odoo-Verweise, Import-Knöpfe und die Seite Administration → Odoo ausblenden
   (K7, W1–W3).

**Schon zum Umzug des CRM** (vor dem Stichtag, Termin offen — E10): erst den
Probelauf „Verkaufschancen übernehmen“ ansehen, dann die Übernahme (A4). Ab da
pflegt der Vertrieb Verkaufschancen und ihre Aufgaben nur noch in der
Kundenzentrale; „Anfrage in Odoo anlegen“ (A2) wird entfernt. In Odoo fällt damit
die Verbindung Verkaufschance → Angebot weg; Angebote schreibt der Vertrieb dort
weiter direkt am Kunden.

## 8. Offene Entscheidungen

| Nr. | Frage | Betrifft |
|---|---|---|
| E1 | Ab wann werden neue Kunden und Stammdaten in der Kundenzentrale statt in Odoo angelegt und gepflegt? | K1 |
| E2 | Wo werden die Rollen Haupt-/Technik-Ansprechpartner und Rechnungsempfang künftig gepflegt? | K4 |
| E3 | Wie werden Sperre und Kündigung („Wartung“) ohne die Odoo-Haken geführt? | K6 |
| E4 | Wer pflegt die Vertriebspartner-Stammdaten? | K5 |
| E5 | Woher kommt der Mahnstatus nach Odoo — eigenes Mahnwesen oder DATEV? | Z4 |
| E6 | Ersatz für die Firmen-Anreicherung (Adresse, USt-IdNr.) ohne Odoo? | A3 |
| E7 | Wird der n8n-Workflow abgeschaltet, sobald A2 produktiv schreibt? | A2 |
| E8 | In welcher Reihenfolge werden die Odoo-Funktionen abgeschaltet (Vorschlag in Abschnitt 3)? **Teilweise entschieden 15.12.2026:** Verkauf, Abonnements und Fakturierung zusammen an einem Stichtag, CRM früher; Rest offen. | alle |
| E9 | Stichtag der Gesamtumstellung (Vorschlag: Jahresbeginn 2028; Odoo bezahlt bis Mitte 2028) und Dauer des Schattenlaufs davor? | B1–B4, V1–V5, Z1–Z4 |
| E10 | Ab wann arbeitet der Vertrieb mit den Verkaufschancen der Kundenzentrale statt mit dem Odoo-CRM (Tag der Übernahme A4)? | A1, A2, A4 |

## 9. Noch nicht gegen das echte Odoo geprüft

Die Übernahme der Verkaufschancen (A4, gebaut 15.12.2026) ist nur gegen ein
nachgestelltes Odoo und die lokale Entwicklungsdatenbank gelaufen — weder gegen
die Odoo-Testdatenbank noch gegen das echte Odoo. Angenommen, nicht gesehen: Feld
`type` trennt Lead und Verkaufschance, verlorene Chancen sind archiviert,
`date_last_stage_update` gibt es.

„Produkte prüfen“ (W3, gebaut 15.12.2026) ist ebenfalls nur gegen ein
nachgestelltes Odoo gelaufen. Angenommen, nicht gesehen: laufendes Abo =
`state` „sale“ und `subscription_state` „3_progress“; archivierte Produkte kommen
über `active_test = false` mit; die Auswahl hängt an
`product.template.attribute.line`.

Laut Projektdokumenten stehen Tests aus für: Abo-Historie (B1), Projekt-Zuordnung
(V3), Zahlung buchen (Z2), Anhänge laden (T2), Anfrage anlegen (A2) sowie die
Annahme, dass `last_reminder` wirklich das Mahndatum ist (Z4). Der Umbau des
Kontakte-Imports vom 08.12.2026 (K1: Unterkontakte, doppelt vergebene KundenNr)
ist am selben Tag im Testsystem gegen die Odoo-Testdatenbank gelaufen (Probelauf
und speichernd); gegen das echte Odoo steht er aus. Die neue Zuordnung von Abos
über Rechnungsadresse/Ansprechpartner (B1) ist dabei nicht einzeln geprüft.
