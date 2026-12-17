# Testdrehbuch — von der Anfrage bis zur Rechnung

Stand 17.12.2026 · zum Durchspielen im **Testsystem**:
https://rs-w2019-01:8443/Kundenzentrale-Test (vorher einmal Strg+F5)

Dieses Drehbuch führt Schritt für Schritt durch die Rechnungskette (A bis G) und einmal
durch den ganzen Rundlauf von der Website-Anfrage bis zur Rechnung (H). Je Schritt steht
da, was zu tun ist und was danach zu sehen sein muss. Bitte in der Spalte „ok?“
abhaken oder notieren, was anders war — auch Kleinigkeiten wie ein missverständlicher
Text sind ein Befund.

**Wichtig vorab**

- Alles hier sind **Probe-Belege**: Es wird nichts versendet, nichts geht nach Odoo
  oder an DATEV. Fehler beim Testen richten keinen Schaden an.
- Im Testsystem stehen echte Kundennamen. PDFs und XML-Dateien von dort bitte **nicht**
  in Online-Prüfportale hochladen.
- Bitte einen Kunden nehmen, mit dem gerade niemand sonst testet, und ihn oben notieren.
- Wer was darf: Angebote und Abos legen **Vertrieb und Admin** an; Rechnungslauf,
  Festschreiben, Gutschrift und Storno machen **Buchhaltung und Admin**.

Getestet von: ________________ am: ____________ mit Kunde: ________________

---

## A · Angebot und Bestellung (Vertrieb)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| A1 | Kundenakte öffnen, rechts im Block „Angebote, Abos & Rechnungen“ auf **„Neues Angebot“** | Der Produktkatalog öffnet sich, der Kunde ist vorbelegt | |
| A2 | Stufe und Stammdaten-Volumen markieren, Angebot anlegen | Das Angebot öffnet sich mit den Positionen; die Schulung ist als einmalige Position dabei | |
| A3 | An einer Position einen **Rabatt** eintragen (z. B. 10 %, für 12 Monate), speichern | In der Summe ist der Rabatt abgezogen | |
| A4 | **„Speichern und Vorschau“** | Das PDF zeigt Deckblatt und Angebotsseite; der Rabatt steht als eigene Zeile unter seiner Position | |
| A5 | **„Kunde hat bestellt …“**, Bestellnummer eintragen, „Automatisch“ lassen, **„Abo anlegen“** | Die Seite des neuen Abos öffnet sich; es trägt die Kennung des Angebots und „Probe“ | |
| A6 | Zurück in die Kundenakte | Im Block stehen das Angebot mit „bestellt“ und das Abo mit „läuft“ | |

## B · Rechnungslauf (Buchhaltung)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| B1 | Menü **Rechnungslauf**, Stichtag heute | Die Vorschau zeigt die Rechnung zum Abo aus A5: das erste Jahr im Voraus und die Schulung, mit der Bestellnummer | |
| B2 | Beträge mit dem Angebot vergleichen | Laufende Positionen × 12 Monate, Schulung einmal, Rabatt als eigene Zeile | |
| B3 | **„… Probe-Rechnung(en) erzeugen“** | Unter „Bisherige Läufe“ steht der Lauf; die Rechnung heißt „Probe-Rechnung n“ | |
| B4 | Am Lauf **„Lauf zurücknehmen“** | Der Lauf ist weg; die Vorschau zeigt dieselbe Rechnung wieder | |
| B5 | Rechnungen erneut erzeugen, dann **„Lauf festschreiben“** | Der Lauf trägt „festgeschrieben“; die Rechnung heißt jetzt `PROBE-2026-…`; „Lauf zurücknehmen“ gibt es nicht mehr | |
| B6 | Rechnung öffnen, **„PDF ansehen“** | Briefbogen wie das Angebot, oben „PROBE — NICHT VERSENDEN“, Rechnungsnummer, Leistungszeitraum, Bestellnummer, Fälligkeit | |
| B7 | Vorschau im Rechnungslauf noch einmal ansehen | Für diesen Kunden ist nichts mehr zu berechnen | |

## C · Gutschrift und Storno (Buchhaltung)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| C1 | An der festgeschriebenen Rechnung **„Gutschrift …“**, die Schulung ankreuzen, Betrag verkleinern, Grund eintragen, **„Gutschrift erstellen“** | Ein eigener Beleg mit der nächsten Nummer öffnet sich: „Gutschrift“, negativer Betrag, „Bezieht sich auf“ die Rechnung, der Grund steht da | |
| C2 | PDF der Gutschrift ansehen | Titel „Gutschrift“, „Zu Rechnung: …“, Grund, negativer Betrag | |
| C3 | Zurück zur Rechnung | Unten steht die Gutschrift und „von der Rechnung bleiben … netto“; „Stornieren …“ gibt es nicht mehr | |
| C4 | Noch eine Gutschrift versuchen, die mehr ausmacht als der Rest | Die Kundenzentrale lehnt ab und sagt warum | |
| C5 | Ein zweites Abo anlegen (A1–A5), berechnen und festschreiben (B3, B5). An dieser Rechnung **„Stornieren …“** mit Grund, Haken **„Neu berechnen lassen“** setzen | Ein Beleg „Storno“ öffnet sich: alle Zeilen mit Gegenbetrag, die Menge mit Minus; die Rechnung trägt „storniert“ | |
| C6 | Rechnungslauf, Vorschau | Die Rechnung zu diesem Abo steht wieder zur Berechnung an | |

## D · Einmalangebot (Vertrieb, dann Buchhaltung)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| D1 | Ein Angebot anlegen, das **nur einmalige Positionen** enthält (z. B. eine Schulung) | Unter den Summen steht „Einmalangebot: … es entsteht kein Abo“ | |
| D2 | **„Kunde hat bestellt …“**, **„Bestellung eintragen“** | Kein Abo; am Angebot steht „Bestellt am …“ und dass der nächste Rechnungslauf die Positionen in Rechnung stellt | |
| D3 | Am Angebot **„Bestellung zurücknehmen“**, danach wieder bestellen | Das Angebot war zwischendurch wieder offen und änderbar | |
| D4 | Rechnungslauf: Vorschau, Rechnungen erzeugen | Eine Rechnung ohne Abo, mit „Einmalangebot“ und der Bestellnummer | |
| D5 | Rechnung öffnen (noch nicht festgeschrieben), unter „Angaben“ die **Sprache des PDF** auf Englisch stellen, PDF ansehen | Das PDF ist englisch („Invoice“, „Payment terms“ …) | |

## E · E-Rechnung und XRechnung (Buchhaltung)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| E1 | An einer Rechnung unter „Angaben“ die Zeile **„E-Rechnung (ZUGFeRD)“** ansehen | „im PDF enthalten“ — oder oben auf der Seite ein Hinweis, was am Kunden fehlt (PLZ, Ort, Land, bei EU die USt-IdNr.) | |
| E2 | PDF herunterladen, im Adobe Reader öffnen, Büroklammer (Anhänge) | Dort liegt `factur-x.xml` | |
| E3 | **„XML holen“**, dann „XML speichern“ | Eine XML-Datei mit dem Namen des Belegs | |
| E4 | In der Kundenakte **„✎ Merkmale & Server“**, eine **Leitweg-ID** eintragen (z. B. `991-12345-67`), speichern | „✓ gespeichert“; die Leitweg-ID steht im Kopf der Akte | |
| E5 | Zurück zur Rechnung | Unter „Angaben“ gibt es **„XRechnung holen“** — oder oben den Hinweis, dass ein Ansprechpartner mit E-Mail-Adresse fehlt | |
| E6 | „XRechnung holen“, speichern | Eine XML-Datei „…-xrechnung.xml“ | |
| E7 | Leitweg-ID am Kunden wieder leeren | Sie verschwindet aus dem Kopf der Akte; an der Rechnung gibt es keine XRechnung mehr | |

## F · Abo im Lauf der Zeit (Vertrieb, dann Buchhaltung)

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| F1 | Am Abo **„Erweiterung anbieten (Upsell)“**, etwas dazunehmen, Angebot bestellen | Das Abo hat die neue Position; im Protokoll steht die Erweiterung | |
| F2 | Rechnungslauf, Vorschau | Eine Rechnung nur über die neue Position, für die restlichen Abo-Monate bis zur Verlängerung | |
| F3 | Rechnungslauf mit Stichtag **am Tag der nächsten Verlängerung** (Datum steht am Abo) | Die Rechnung für das nächste Jahr; „neuer Zeitraum“; eine Bestellnummer, die nur fürs erste Jahr galt, steht nicht mehr drauf | |
| F4 | Diesen Lauf erzeugen und festschreiben | Die Nummer beginnt mit `PROBE-` und dem **Jahr des Stichtags** | |
| F5 | Am Abo **„Kündigung eintragen / Abo beenden …“** zum Ende des Zeitraums | Das Abo zeigt „gekündigt“; es entsteht ein Vorgang mit „PROBE — NICHTS DEAKTIVIEREN“ | |
| F6 | Rechnungslauf mit Stichtag an der übernächsten Verlängerung, Vorschau | Für das gekündigte Abo wird nichts mehr berechnet | |

## G · Aufräumen

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| G1 | An der Rechnung zum Einmalangebot **„Probe-Rechnung löschen“** | Die Rechnung ist weg; am Angebot lässt sich die Bestellung zurücknehmen | |
| G2 | Die Probe-Abos löschen (auf der Seite des Abos) | Ihre Rechnungen, Gutschriften und Stornos sind mit weg; die Angebote stehen wieder auf „offen“ | |
| G3 | Die Probe-Angebote löschen | In der Kundenakte steht im Block nichts mehr von diesem Test | |

## H · Rundlauf: von der Website-Anfrage bis zur Rechnung (Vertrieb, dann alle)

Einmal alles am Stück, mit einer Firma: Anfrage, Interessent, Verkaufschance, Aufgaben,
E-Mail, Antwort des Kunden, Terminbuchung, Angebot, Bestellung, Vorgang, Rechnung — und
was davon jeweils in der Kundenakte und im Werdegang der Verkaufschance steht.

**Vorbereitung (einmal, Vertrieb oder Admin):** Menü **Verkaufschancen** →
**„Stufen einrichten“**:

- Stufe „Qualifiziert“: unter „Automatisch erreicht, wenn“ mit **„+ E-Mail-Vorlage …“**
  die Vorlage zum Versand der Infomappe wählen. Bei „Dann Aufgabe für den Verkäufer“
  z. B. „Hat der Kunde die Infomappe gelesen?“, Art Anruf, fällig in 5 Tagen.
- Eine Stufe **„Präsentation“** anlegen und vor „Angebot“ schieben. Bei „oder eine
  übernommene Mail im Betreff enthält“ die Wörter eintragen, die im Betreff der
  Buchungsbestätigung von MS Bookings stehen (z. B. `Neue Buchung`).
- Stufe „Angebot“: Haken **„ein Angebot angelegt ist (hier oder in Odoo)“**.

Für H7/H8 muss die Outlook-Anbindung eingerichtet sein, für H9/H10 der Outlook-Knopf
(Add-in).

| Nr. | Schritt | Das muss zu sehen sein | ok? |
|---|---|---|---|
| H1 | Menü **Anfragen**: den Text einer Website-Anfrage aus Outlook einfügen (Strg+A, kopieren), **„Auslesen“** | Formular, Firma, Ansprechpartner, E-Mail, Telefon und Herkunft sind erkannt. Steht die Firma schon im Bestand: „… mögliche Treffer im Bestand“ | |
| H2 | Firma im Bestand: **„Speichern und zuordnen“**. Firma unbekannt: **„Als Interessent anlegen und speichern“** | Die Anfrage steht in der Liste, mit Kunde bzw. Interessent. Der Interessent hat eine Nummer `I-…` und in der Akte die Marke „Interessent“; im Verlauf „Als Interessent angelegt“ und „Website-Anfrage: …“ | |
| H3 | Denselben Text noch einmal einfügen und speichern | Abgelehnt: „Diese Anfrage ist bereits gespeichert.“ | |
| H4 | Die Anfrage in der Liste aufklappen, **„Verkaufschance anlegen“** | Die Seite der Verkaufschance öffnet sich: Titel „Formular – Firma“, Kunde und Kontakt übernommen, Stufe „Neu“; rechts im **Werdegang** „Anfrage: …“ und „Stufe Neu“ | |
| H5 | Kundenakte öffnen | Block „Lage“: Zeile Vertrieb mit „Verkaufschance (Neu): …“. Unter „Offen bei diesem Kunden“ → „Verkaufschancen“ steht sie mit „kein nächster Schritt geplant“ | |
| H6 | An der Verkaufschance **„+ Aufgabe“**: z. B. „Infomappe nachfassen“, Art Anruf, fällig in drei Tagen, zuständig Sie selbst | Die Aufgabe steht an der Chance, im Menü **Meine Aufgaben** (mit Verweis auf die Chance) und in der Kundenakte als „nächster Schritt: …“ | |
| H7 | An der Verkaufschance **„✉ E-Mail“**, die Vorlage aus der Vorbereitung wählen | Im Fenster steht „⚡ Nach dem Senden rückt die offene Verkaufschance des Kunden in die Stufe „Qualifiziert““ | |
| H8 | **„Senden“** (im Testsystem geht die Mail an Sie selbst, nicht an den Kunden) | Die Verkaufschance steht in „Qualifiziert“; im Werdegang „Stufe Qualifiziert“ mit der Vorlage als Anlass; bei den Aufgaben ist **von selbst** „Hat der Kunde die Infomappe gelesen?“ entstanden, fällig in 5 Tagen | |
| H9 | In Outlook eine Antwort des Kunden öffnen und mit dem **Outlook-Knopf in die Akte übernehmen** | Im Werdegang „Kunde hat geantwortet: …“. Die Stufe ist **nicht** gewechselt, es gibt keine neue Aufgabe | |
| H10 | Eine Buchungsbestätigung von MS Bookings öffnen und mit dem Outlook-Knopf in die Akte **dieses Kunden** übernehmen (Kunde von Hand wählen, wenn er nicht erkannt wird) | Die Verkaufschance steht in „Präsentation“; im Werdegang „Termin bestätigt: …“. Eine zweite Bestätigung ergibt einen zweiten Termin-Eintrag | |
| H11 | An der Verkaufschance **„€ Angebot“** — der Produktkatalog öffnet sich für den Kunden; Angebot anlegen wie in A2–A4 | Die Verkaufschance steht in „Angebot“; im Werdegang „Angebot … angelegt“ zum Anklicken | |
| H12 | Am Angebot **„Kunde hat bestellt …“** wie in A5 | Das Abo ist da. An der Verkaufschance steht „Angebot … ist bestellt — bitte mit „Gewonnen …“ abschließen“; im Werdegang „Angebot … bestellt“. Die Chance ist **noch offen** | |
| H13 | An der Verkaufschance **„Gewonnen …“** → „Neuen Vorgang anlegen“ → **„Weiter: Vorgang anlegen“**, Vorgangstyp „Neue Bestellung“, anlegen | Die Verkaufschance ist gewonnen und zeigt den Vorgang; die Schritte des Vorgangs sind Aufgaben der Bereiche | |
| H14 | Kundenakte öffnen | „Lage“ zeigt je Bereich, was offen ist; die Verkaufschance steht nicht mehr unter „offen“; im Verlauf „Verkaufschance gewonnen: …“ | |
| H15 | Als Kollegin oder Kollege aus Technik bzw. Buchhaltung: **Meine Aufgaben** | Die Schritte des Vorgangs für den eigenen Bereich stehen im Pool | |
| H16 | Rechnungslauf wie in **B1–B6** | Die erste Rechnung zum Abo, mit der Bestellnummer aus H12 | |
| H17 | Nur beim Interessenten, sobald er Kunde wird: in seiner Kundenakte oben **„Kunde in Odoo anlegen …“** | Ein Fenster zeigt, was Odoo schon kennt: passende Firmen zum Auswählen oder „Neue Firma … anlegen“, den Ansprechpartner, die Anrede zum Bestätigen. Nichts ist geschrieben | |
| H18 | Auswahl prüfen, **„In Odoo anlegen“** | Die Schritte stehen da (Firma, Ansprechpartner, Hauptansprechpartner) mit Verweis „Firma in Odoo öffnen ↗“. In Odoo gibt es **keine** neue Verkaufschance. Im Testsystem steht dabei „In der Odoo-Testdatenbank angelegt … nicht verbunden“ | |
| H19 | Nur im echten Betrieb: Akte nach dem Anlegen | Oben steht „in Odoo angelegt (Kontakt …) — jetzt die Kundennummer vergeben“; im Verlauf „In Odoo als Kunde angelegt“. Mit „Kundennummer vergeben“ bekommt er seine echte Nummer | |

**Worauf beim Testen besonders zu achten ist** (neu seit 17.12.2026, nur automatisch
geprüft):

- **Betreff der Buchungsbestätigung:** Welche Wörter stehen bei euch wirklich im Betreff
  der Mail von MS Bookings? Genau die gehören an die Stufe „Präsentation“.
- **H17–H19 (Interessent wird Kunde):** Das Anlegen in Odoo ist nur gegen ein
  nachgestelltes Odoo gelaufen, nicht gegen das echte — bitte zuerst mit der
  Odoo-Testdatenbank und einem Probe-Interessenten. Stimmt die Firma in Odoo (Name,
  Anschrift, USt-IdNr., als Unternehmen gekennzeichnet), der Ansprechpartner, der
  Hauptansprechpartner?
- Antwortet der Kunde auf mehrere offene Verkaufschancen gleichzeitig, wird nichts
  vermerkt: Die Kundenzentrale rät nicht, welche gemeint ist.

---

## Was mir aufgefallen ist

Bitte hier alles notieren, was anders war als beschrieben, was gefehlt hat oder was
unverständlich war — mit der Nummer des Schritts.

| Schritt | Was war anders, was fehlt, was stört |
|---|---|
| | |
| | |
| | |

## Was dieses Drehbuch nicht abdeckt

- **Versand** an Kunde und DATEV — gibt es noch nicht.
- **Vergleich mit den echten Odoo-Rechnungen** — folgt, sobald die Odoo-Abos mit Preisen
  übernommen sind.
- **Zahlungseingang und Mahnung** zu eigenen Rechnungen — folgt.
- Tickets, Vertragspaket, eingehende Outlook-Mails, Kundennummern: eigene Drehbücher.

Dieselben Abläufe (A bis E, F3/F4 und der Rundlauf H) laufen in Kurzform auch automatisch bei jedem
Einspielen ins Testsystem mit — siehe `tests/Rausoft.Erp.AblaufTests`. Das Drehbuch prüft
zusätzlich, was nur ein Mensch sieht: ob die Seiten verständlich sind und die PDFs
stimmen.
