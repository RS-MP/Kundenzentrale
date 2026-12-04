# Kundenzentrale — Kurzanleitung für Anwender

Stand 25.09.2026 · Aufruf: **http://rs-w2019-01/Kundenzentrale** — die
Anmeldung läuft automatisch über euer Windows-Konto, es gibt kein Passwort.

> **Testphase:** Wir probieren das System gerade gemeinsam aus. Klickt euch
> ruhig durch und testet alles — zum Produktivstart wird einmal sauber
> zurückgesetzt. Kundendaten kommen aus Odoo und werden dort weiter gepflegt.

## Kunden finden

- **Kunden** in der Seitenleiste → Suche nach Firma oder Kundennummer.
- Die Chips oben filtern nach Lebenszyklus: **Kunden** (laufendes Abo oder
  aktiver Vertrag) · Interessenten · Zu klären · Einmalbestellung ·
  Gekündigt/Ehemalig — dahinter die Sichten Alle · Mit Partner · Archiv.
- Die Spalte **Server** zeigt sofort die Betriebs-Ampel: Grün = alles gut,
  Gelb = Connector-Problem, Rot = Server nicht erreichbar. Ruft ein Kunde an,
  sieht man ein Serverproblem ohne einen weiteren Klick.

## Die Kundenakte

- **Links der Verlauf** (alles, was passiert ist — Einträge mit Vertragsbezug
  sind anklickbar), **rechts die Fakten** in Aufklappern: Betrieb & Lizenzen,
  Verträge, Ansprechpartner, Stammdaten & Adressen.
- Oben die Faktenzeile: Kundennummer, Betriebsart, Server (mit Ampel),
  Merkmale (rot, z. B. Insolvenz), Partner, USt-IdNr.
- **Kundennummer vergeben:** Steht oben „Kunden-Nr. noch keine (vorläufig …)“, hat der
  Kunde noch keine Kundennummer — die Zahl dahinter ist nur die Nummer des Odoo-Kontakts.
  **„Kundennummer vergeben“** öffnet ein Fenster und sieht zuerst im alten CRM nach:
  - Steht der Kunde dort schon, wählt ihr **„Nummer … übernehmen“**. Zu jedem Treffer seht
    ihr Anschrift, Status, seit wann und wie viele Lizenzen — so erkennt ihr den richtigen.
  - Heißt er im alten CRM anders und ihr kennt die Nummer: eintippen und **„Nachsehen“**.
  - Passt kein Eintrag: **„Neu anlegen und Nummer vergeben“**. Die Kundenzentrale legt den
    Kunden mit Hauptansprechpartner im alten CRM an (als Interessent, wie dort die Maske
    „Interessent erfassen“) und nimmt die neue Nummer. Ihr müsst im alten CRM nichts tippen.
  Die Nummer wird in beiden Fällen auch in Odoo eingetragen. Steht danach „noch nicht in
  Odoo“ daneben, zeigt die Maus über dem Knopf den Grund; mit „In Odoo eintragen“ lässt es
  sich wiederholen. Hat in Odoo schon jemand eine Nummer eingetragen, wird die übernommen.
  Fehlt am Kunden die Anschrift, lässt sich nicht neu anlegen — erst die Anschrift in Odoo
  ergänzen. Vergeben lässt sich nicht rückgängig machen.
- **Merkmale** vergebt ihr unter Stammdaten & Adressen per Auswahl-Chips —
  sie bleiben, bis sie bewusst geändert werden. Ändert Odoo den Kunden,
  erscheint „(prüfen)" als Erinnerung.
- **Ins Archiv** (kleiner Knopf oben rechts) räumt erledigte Kunden aus allen
  Listen; neue Geschäftsaktivität holt sie automatisch zurück.

## Vertrag aus Vorlage erstellen

1. Kundenakte öffnen → Aufklapper **Verträge** → **„+ Vertrag aus Vorlage"**.
   Im Fenster in drei Schritten:
   - **Vorlage** — nur aktuell gültige und für die eigene Rolle freigegebene
     Vorlagen, mit Kürzel, Version und „gültig seit".
   - **Angebot & Ansprechpartner** — das Angebot erscheint im Vertrag als
     „Angebot S0…" (vorbelegt: neuestes offenes Angebot aus Odoo, sonst das
     laufende Abo; „ohne Angebotsnummer" lässt eine Lücke `S0____`). Der
     Ansprechpartner bestimmt Anrede und Name (vorbelegt: Hauptansprechpartner).
   - **Prüfen** — zeigt genau die Werte, die eingesetzt werden, und warnt
     vorher, wenn z. B. die Anschrift fehlt oder ein Platzhalter unbekannt ist.

   Dann **„Vertrag erstellen"**.
2. Das System füllt die Kundendaten in die Vorlage und legt den fertigen
   Vertrag als **PDF** ab (Dateiname = Kundennummer, z. B. `4228.pdf`; die
   bearbeitbare Word-Quelle liegt gleichnamig daneben). Gleichzeitig entsteht
   eine **Vertragsakte im Status Entwurf** — mit Prüfsumme, Vorlagen-Version
   und Verlaufseintrag. Das PDF trägt Metadaten (rausoft, Vertragsnummer,
   Vorlagen-Stand) und kann digital signiert sein — nachträgliche Änderungen
   an der Datei fallen dann sofort auf.
3. PDF prüfen (Knopf **Ansehen**) und wie gewohnt per E-Mail verschicken;
   für Textanpassungen die gleichnamige `.docx` bearbeiten (Knopf **Ordner**).
   *(Versand direkt aus dem System folgt in einer späteren Ausbaustufe.)*
4. Kommt der unterschriebene Vertrag zurück: unterschriebene Version in die
   Ablage legen und in der Vertragsakte über **„+ Version hinzufügen"**
   registrieren, dann den Vertrag auf **Aktiv** stellen und die Laufzeit
   pflegen.

**Für neue Vorlagen:** Word-Datei mit Platzhaltern in das Vorlagen-Verzeichnis
legen (`…\Kunden Archiv\0_Vorlagen`) — das ist zunächst nur ein **Entwurf**.
Benutzbar wird sie erst nach der **Freigabe** im Bereich **Vorlagen**
(Rolle Compliance): Dort bekommt sie eine Versionsnummer (v1, v2 …), die
Datei wird eingefroren, und je Vorlage ist auswertbar, **welcher Kunde
welchen Versionsstand bekommen hat**.

Die Tabelle **„Dateien im Vorlagen-Verzeichnis"** zeigt jede Word-Datei mit
Status: **neu** (keiner Vorlage zugeordnet → „Freigeben …"), **geändert seit
Freigabe** (→ „Neue Version …"), **aktiv** (= gültige Version), **ersetzt**
(= ältere Version), **gilt künftig** oder **Vorlage zurückgezogen**. Die
Spalte **Platzhalter** warnt schon vor der Freigabe vor unbekannten
`{{…}}`. Darunter prüft die Seite, ob die eingefrorenen Kopien im Unterordner
„Freigegeben" noch vorhanden und unverändert sind. Eine unveränderte Datei
lässt sich nicht ein zweites Mal freigeben. Platzhalter: `{{Firmenname}}`,
`{{Kundennummer}}`, `{{Strasse}}`, `{{Plz}}`, `{{Ort}}`, `{{PlzOrt}}`,
`{{Briefanrede}}`, `{{Ansprechpartner}}`, `{{Email}}`, `{{UStIdNr}}`,
`{{AboNummer}}` (= gewähltes Angebot), `{{Datum}}`. Nicht ersetzbare Platzhalter meldet das System
nach dem Erzeugen als „offen". Details: Anleitung „Vertragsvorlagen erstellen".

Beim Freigeben legt Compliance außerdem fest: **Dokumentart** (NDA,
Lizenzvertrag … — so wird der erzeugte Bestandteil eingeordnet), **Gültig ab**
(leer = sofort; bis zum Stichtag bleibt die Vorversion wählbar) und je
Vorlage, **welche Rollen sie verwenden dürfen** (keine Auswahl = alle;
Compliance und Admin immer).

**Alte Vorlage oder alter Vertrag?** Neue Verträge entstehen immer nur aus der
**aktuell gültigen** Vorlagen-Version — ältere Versionen sind nicht mehr
wählbar. Unterschriebene Verträge im Archiv dürfen dagegen einen älteren Stand
haben und **bleiben gültig**; die Liste „Wer hat welchen Stand bekommen?" ist
reine Information, es wird nichts automatisch zum Nachversand markiert.
Nachträge bei rechtlich notwendigen Änderungen entscheidet Compliance im
Einzelfall.

## Dokumentart und Reihenfolge erkennen

- Jede Dokumentart hat ein **Kürzel** (WV Wartungsvertrag · LV Lizenzvertrag ·
  AVV · NDA · SV Sondervereinbarung · NT Nachtrag · BE Bestellung ·
  IP Installationsprotokoll · KÜ Kündigung · SO Sonstiges). In Vertragsliste
  und Kundenakte stehen die Kürzel vor dem Vertrag, z. B. `WV` `NT ×2`
  `BE ×5` — Maus darüber zeigt den vollen Namen.
- In der **Vertragsakte** sind die Bestandteile nach Dokumentart gruppiert,
  innerhalb jeder Gruppe steht das **neueste oben**; mehrere gleiche werden
  nummeriert („Bestellung 3"). Der Akten-Kopf und die Listen zeigen den
  **Stand** = das jüngste Dokument, z. B. „Stand: Bestellung 3 vom 08.09.2026".
- Das Datum stammt aus „Unterzeichnet am", sonst aus dem **Dateinamen**
  (z. B. `… 2026-09-08.pdf`, `… 08.09.2026.pdf`), sonst aus dem
  Datei-Änderungsdatum — dann steht „ca." davor. Bei gleichem Datum
  entscheidet die Endung `-1`, `-2` … Falsch erkannt? Am Bestandteil auf
  **Korrigieren** klicken und Datum oder Dokumentart anpassen.

## Dokumente ansehen und im Explorer öffnen

An jedem Vertragsdokument gibt es drei Knöpfe:

- **Ansehen** — Vorschau direkt im Browser.
- **Ordner** — öffnet den Ablage-Ordner im Windows-Explorer (Original-Datei,
  kein Download mit kryptischem Namen).
- **Pfad** — kopiert den vollständigen Dateipfad; in die Explorer-Adresszeile
  einfügen öffnet die Datei direkt.

## Verträge im Blick behalten

Bereich **Verträge**: Kennzahlen oben (gesamt, Laufzeit nachzupflegen, Ende
in 90 Tagen, gekündigt) — die Arbeitsfilter **Nachzupflegen** und **Ende in
90 Tagen** sind die tägliche Arbeitsliste. Beim Klären gilt: Kündigung
gefunden → Vertragsstatus auf **Gekündigt** setzen.

## Vertrauliche Verträge

Sondervereinbarungen oder Partnerverträge, die nicht alle lesen dürfen, werden
am Bestandteil als **Vertraulich** markiert (🔒). Dann gilt:

- **Alle** sehen die Dokumentart, das Datum und die **Kurzinfo** (z. B.
  „Sonderpreis 10 % auf Wartung bis 2027" oder „Provision 15 %") — so ist das
  Nötigste bekannt, ohne nachfragen zu müssen. Die Kurzinfo also bitte immer
  pflegen.
- Titel, Beschreibung und Dokumente sehen nur Mitarbeiter mit der Rolle
  **„Vertrauliche Verträge"** (vergibt ein Admin; Admins haben sie nicht
  automatisch).
- Vertrauliche Dokumente liegen im eigenen vertraulichen Ordner und werden
  relativ zu diesem registriert.

**Partnerverträge:** Im Bereich **Partner** hat jeder Partner eine Akte mit
seinen Kunden und Partnerverträgen. „+ Partnervertrag" legt einen neuen an;
Bestandteile sind dort automatisch als vertraulich vorbelegt — die Kurzinfo
(z. B. „Tipp-Provision 15 % auf Erstlizenz, 24 Monate") sehen alle. In der
Vertragsliste zeigt der Chip **Partnerverträge** nur diese.
Nutzt ein Partner die Software auch selbst, verknüpft man ihn in der
Partner-Akte unter **„Ist auch Kunde"** mit seinem Kunden-Datensatz — seine
eigenen Nutzungsverträge stehen dann in der Kundenakte, die
Partnerverträge in der Partner-Akte; beide verlinken aufeinander.
Nutzt ein Partner die Software auch selbst, wird er in der Partner-Akte unter
**„Ist auch Kunde"** mit seinem Kunden-Datensatz verknüpft (Vorschlag per Name
oder Suche). Seine eigenen Nutzungsverträge stehen dann in der Kundenakte, die
Partnerverträge in der Partner-Akte — beide verlinken aufeinander.

## Wiki

Bereich **Wiki** in der Navigation: hier steht, wie bei uns was funktioniert
und wie wir es nennen. Erstes Thema **Sanktionslisten**: alle Listen nach
Land bzw. Region, je Liste offizieller Name, unsere Bezeichnung und andere
gebräuchliche Namen (Suche findet alle), Beschreibung und Relevanz, Download-Link, wie sie
importiert wird (Sanction Admin oder von Hand), wer sie überwacht und wer
vertritt, und der Prozess bei Aktualisierungen — ohne eigenen Prozess gilt der
**Standardprozess** der Importart (Abschnitt oben). Lesen dürfen alle.

**Wer darf das Wiki pflegen?** Admin und Compliance alle Themen. Alle anderen
brauchen die Rolle **Wiki-Redaktion** plus eine Freigabe je Thema: Ein Admin
hakt unter Benutzer & Rollen bei der Person an, welche Wiki-Themen sie
bearbeiten darf (z. B. nur „Sanktionslisten"). So kann eine Person die
Sanktionslisten pflegen und eine andere später Entwicklung oder Buchhaltung.
Ohne angehaktes Thema kann ein Redakteur nichts bearbeiten. Wer darf, sieht
in der aufgeklappten Liste den Knopf „Bearbeiten".

**Preisliste (Bereich Vertrieb):** zeigt die aktuelle ID.prove-SaaS-Preisliste
mit Stufen, Volumenpreisen, Add-ons, Sanktionslisten-Paketen, Benutzer-Paketen
und den Begriffen intern ↔ extern (z. B. „Mengenstaffel" = „Benutzer-Pakete").
Die PDFs liegen im Preislisten-Ordner auf dem P-Laufwerk („Ordner öffnen").
**Interne Teile** — WorldCheck-Preise, Volumen-Pool, Vertriebshinweise, alles mit
der Marke „INTERN" — sehen nur Vertrieb, Admin und Compliance; alle anderen
sehen die Kundenfassung. **Neue Version:** Das Preislisten-Projekt legt je
Version die beiden PDFs und eine JSON-Datei auf P ab; ein Wiki-Redakteur des
Themas Preisliste wählt die JSON unter „Neue Version importieren" aus. Nur
neuere Versionsnummern werden angenommen; ältere Versionen bleiben als
Historie einsehbar.

**Kommunikationsleitlinien (Bereich Vertrieb):** wie wir mit Kunden sprechen —
in den Bereichen „So sagen wir es", „Besser vermeiden" (mit der Formulierung,
die wir stattdessen wählen), „Niemals", Pflichthinweise und Grundsätze. Oben
lässt sich nach Zielgruppe (Vertrieb, Support, KI) und Thema filtern und
suchen; ein Klick auf eine Regel zeigt Begründung und Beispiele. **Vorschlagen**
darf jeder („+ Regel vorschlagen") — der Vorschlag ist ein Entwurf und gilt
erst, wenn Compliance oder ein Admin ihn freigibt. **Bestätigen:** Neue Regeln
unter „Niemals" und neue Pflichthinweise stehen für Vertrieb bzw. Support oben
auf der Seite, bis sie mit „Gelesen und verstanden" bestätigt sind (Abzeichen
am Wiki-Eintrag). **Ändern:** Eine freigegebene Regel wird nicht überschrieben —
„Neu fassen" legt einen Entwurf an, der die alte Regel mit seiner Freigabe
ablöst. **Für Claude:** Compliance und Admin kopieren mit „Als Vorgabe für
Claude kopieren" den fertigen Textblock für den Systemprompt bzw. die
Projektanweisungen; interne Begründungen sind ausgenommen. Kundennamen und
Preise gehören nicht in Leitlinien.

## Offene Angebote und Aufträge

Bereich **Angebote**: drei Listen direkt aus Odoo.

- **Bestätigte Aufträge, die niemand gestartet hat** — bestellt, aber es gibt
  weder ein Projekt in Odoo noch einen Vorgang in der Kundenzentrale. In Odoo
  die Verkaufschance als gewonnen bestätigen (dann legt Odoo das Projekt an)
  oder hier „Vorgang anlegen“ — das übernimmt Kunde und Auftragsnummer. Braucht
  ein Auftrag weder noch: „ausblenden“ (mit Grund).
- **Aufträge, die als Projekt in Odoo laufen** — zu jedem Auftrag das Projekt
  mit Leitung, erledigten Aufgaben und letzter Bewegung; was am längsten
  stillsteht, steht oben. Der Projektname öffnet das Projekt in Odoo. Steht
  „vermutlich, über den Kunden zugeordnet“ dabei, verknüpft Odoo Projekt und
  Auftrag nicht selbst — im Zweifel in Odoo nachsehen. Abgeschlossene
  (archivierte) Projekte verschwinden aus der Liste.
- **Angebote ohne Rückmeldung** — nach 30 Tagen bekommt der Verkäufer eine
  Aufgabe „Angebot … nachfassen“ unter **Meine Aufgaben**. Sie erledigt sich
  von selbst, sobald das Angebot in Odoo bestätigt oder storniert ist. Wer
  nachgefasst hat und der Kunde braucht noch Zeit: Aufgabe erledigen — nach
  weiteren 30 Tagen kommt die nächste. Die Fristen stellt ein Admin ein. Soll gar nicht mehr erinnert werden: „ausblenden“.

## Hinweis für alle am Kunden

Was jeder wissen muss, der mit dem Kunden zu tun hat — „Immer mit Herr Dr.
ansprechen“, „Abrechnung erst nach der Schulung“: in der Kundenakte in der
Leiste oben **⚠ Hinweis für alle**, Text eingeben, „Für alle sichtbar machen“.

Der Hinweis steht danach als gelbes Band oben in der Akte, im Mail-Fenster, am
Vorgang, am Vertrag, an den Aufgaben des Kunden unter „Meine Aufgaben“ und im
Outlook-Bereich „In Kundenakte“. Ist er überholt: in der Akte „entfernen“
(zweimal klicken). Wer ihn gesetzt oder entfernt hat, steht im Verlauf.

## E-Mail aus der Kundenakte

In der Kundenakte steht oben eine Leiste mit allem, was man für den Kunden tun
kann: **✉ E-Mail · + Notiz / Telefonat · + Aufgabe · + Vorgang · + Vertrag aus
Vorlage · ⚠ Hinweis für alle**.

**✉ E-Mail:** Ansprechpartner wählen (weitere Adressen
mit Semikolon), bei Bedarf einen Textbaustein und einen eigenen Text darüber.
Die Vorschau zeigt genau, was verschickt wird.

- **Senden** — die Mail geht sofort aus deinem Postfach (nach der Rückfrage
  „Jetzt an … senden?“) und liegt in deinen gesendeten Elementen.
- **In Outlook öffnen** — die Mail wird als Entwurf angelegt und in Outlook im
  Web geöffnet; dort ändern, weitere Dateien anhängen, senden. Zurück in der
  Kundenzentrale holt die Akte die gesendete Fassung von selbst in den
  Verlauf. Steht dort stattdessen die Zeile „Eine vorbereitete Mail ist noch
  nicht als gesendet bekannt“, einmal auf **„Jetzt prüfen“** klicken.

**Verträge mitschicken:** Im Mail-Fenster unter „Verträge anhängen“ die
Verträge des Kunden anhaken. Direkt nach „+ Vertrag aus Vorlage“ geht es mit
**„✉ Per E-Mail senden“** weiter; gehören zur Bestellung mehrere Verträge,
vorher **„+ Weiteren Vertrag erstellen“** — dann hängen alle an.

**Unterschrift:** Kommt der Vertrag unterschrieben zurück, in der Vertragsakte
am Bestandteil „Unterzeichnet am“ eintragen **und** die unterschriebene Datei
als Version hinzufügen. Erst dann gilt der Vertrag als unterschrieben. Wartet
im Vorgang ein Schritt darauf (z. B. vor „World-Check-Daten freischalten“),
erledigt er sich damit von selbst und gibt den nächsten Schritt frei — von
Hand abhaken lässt er sich nicht. Am Schritt muss dafür der Vertrag gewählt sein.

**E-Mail aus Outlook in die Akte:** Mail in Outlook öffnen, Add-in
„Kundenzentrale“ aufrufen. Wird der Kunde gefunden, steht dort **„E-Mail in die
Kundenakte übernehmen“**: Anhänge abwählen, die nicht in die Akte sollen, dann
**„In die Akte übernehmen“**. Die Mail steht danach mit Text und Anhängen im
Verlauf des Kunden — auch eine selbst gesendete. Jede Mail lässt sich je Kunde
nur einmal übernehmen. Wird kein Kunde gefunden, fehlt die Adresse als
Ansprechpartner am Kunden. Mit dem Haken **„Gleich eine Aufgabe dazu anlegen“**
entsteht im selben Schritt eine Aufgabe beim Kunden (Titel, Fällig, Zuständig);
bei einer schon übernommenen Mail geht das auch nachträglich.

**Kommt der Vertrag per E-Mail zurück:** Mail in Outlook öffnen, Add-in
„Kundenzentrale“ aufrufen. Fehlt beim Kunden ein unterschriebener Vertrag und
hängt ein PDF an der Mail, steht dort **„Unterschriebenen Vertrag ablegen“**:
Anhang und Vertrag wählen, Tag der Unterschrift prüfen (vorbelegt ist das
Maildatum), **„Als unterschrieben ablegen“** und noch einmal bestätigen. Damit
ist beides erledigt — Datei abgelegt und „Unterzeichnet am“ eingetragen.
Bitte vorher in den Anhang schauen: Die Kundenzentrale erkennt nicht, ob
wirklich unterschrieben ist. Sie weist nur die unverändert zurückgeschickte
Fassung, andere Dateiarten als PDF und doppelte Dateien ab.

**Vertrag von vor der Kundenzentrale** (zum Beispiel aus Odoo verschickt): Dafür
gibt es keinen Entwurf, an den die Datei gehört. Im Feld „Vertrag“ deshalb unter
„Vertrag von vor der Kundenzentrale“ wählen: **„Neues Dokument in …“**, wenn der
Kunde schon eine Vertragsakte hat, sonst **„Neue Vertragsakte anlegen“**. Dazu
die Dokumentart wählen und einen Titel vergeben (so heißt das Dokument in der
Akte, z. B. „Software-Mietvertrag“). Eine neue Akte ist sofort „Aktiv“ —
Laufzeit und Kündigungsfrist bitte danach in der Vertragsakte nachtragen, die
stehen nicht in der Mail.

**Rotes Band mit Schloss am Kunden:** Solange der unterschriebene Vertrag fehlt,
steht am Kunden von selbst „🔒 Noch nicht erlaubt: „World-Check-Daten
freischalten“ — der unterschriebene Vertrag … liegt noch nicht vor.“ — in der
Akte, im Mail-Fenster, am Vorgang, am Vertrag, bei den Aufgaben und in Outlook,
dazu als Abzeichen in der Kundenliste. Das Band setzt niemand und kann niemand
entfernen; es verschwindet, sobald die Unterschrift wie oben erfasst ist.
„Zum Vorgang“ führt dorthin, wo der Vertrag gewählt wird.

**Probebetrieb:** Steht oben im Fenster „Kundenmails sind noch nicht
freigegeben“, geht jede Mail an dich selbst statt an den Kunden — zum
Ausprobieren. Freigeben kann ein Admin unter Administration → Outlook-Anbindung.

Stehen im Text noch Platzhalter wie `{{Beleg.Nummer}}`, lässt sich nicht direkt
senden — „In Outlook öffnen“ und dort ersetzen. Beim ersten Mal fragt
Microsoft kurz nach der Anmeldung.

**Signatur:** einmal unter **Meine Einstellungen** einrichten (unten im Menü):
„Aus Odoo holen“ oder die Signatur in Outlook kopieren und ins Feld einfügen,
prüfen, speichern.

## Meine Einstellungen

Unten im Menü. Dort steht alles, was nur dich betrifft: dein Benutzer (Name,
E-Mail-Adresse, Bereich, Rollen — ändern kann das ein Admin), die Darstellung
hell oder dunkel und deine E-Mail-Signatur.

## E-Mail-Textbausteine

Im Menü **Vorlagen**, Reiter **E-Mail-Textbausteine**, liegen die Mailtexte aus Odoo mit
Formatierung. Baustein wählen, **Text kopieren**, in Outlook mit Strg+V
einfügen; **Betreff kopieren** für die Betreffzeile. Platzhalter wie
`{{Kunde.Name}}` vor dem Senden von Hand ersetzen. Steht „nacharbeiten“ am
Baustein, konnte etwas aus Odoo nicht eins zu eins übernommen werden — ein
Admin bereinigt den Text über „Bearbeiten“.

**Anhänge:** Hängt Odoo eine Datei an die Vorlage (z. B. eine Infomappe), steht
sie unter dem Betreff. Anklicken lädt sie herunter; in Outlook von Hand an die
Mail hängen — „Text kopieren“ nimmt Dateien nicht mit.

**Nicht gebrauchte Bausteine** entfernt ein Admin mit „Entfernen“ (zweimal
klicken). Sie verschwinden für alle und kommen bei der nächsten Übernahme aus
Odoo nicht wieder; unter „Entfernt“ (unter der Liste) lassen sie sich
wiederherstellen.

## Zahlungen (Buchhaltung)

1. Kontoauszug im Online-Banking als **CSV-MT940** exportieren (nicht als PDF),
   dann unter **Zahlungen** oben rechts **„Kontoauszug auswählen …“** klicken
   und die heruntergeladene Datei wählen. Sie wird sofort eingelesen; die Datei
   selbst speichert die Kundenzentrale nicht. Dieselbe Datei zweimal zu wählen
   schadet nicht — schon bekannte Buchungen werden übersprungen.
   (Ist ein Eingangsordner eingerichtet, geht es auch wie bisher: Datei
   hineinkopieren, nach spätestens zwei Minuten ist sie eingelesen.)
2. Eindeutige Eingänge (Rechnungsnummer im Verwendungszweck, Betrag stimmt)
   bucht die Kundenzentrale selbst als Zahlung in Odoo. Ist die Rechnung in
   Odoo **schon bezahlt** (von Hand gebucht) und steht dort eine Zahlung mit
   demselben Betrag um denselben Tag, wird der Eingang von selbst als erledigt
   übernommen („in Odoo schon bezahlt“) — gebucht wird dabei nichts. Passt die
   Zahlung in Odoo nicht zum Eingang, bleibt er in der Klärung mit dem Hinweis
   „Doppelt bezahlt?“.
   **Eingänge ohne Rechnung** (Krankenkasse, Finanzamt, Erstattungen): einzeln
   „Ausblenden“ — oder, wenn der Zahler regelmäßig kommt, **„Zahler immer
   ausblenden“**. Dann landen seine Eingänge künftig gleich unter „Ausgeblendet“,
   und der Verwendungszweck wird nicht gespeichert. Die Regeln stehen unter
   „Ausgeblendet“ und lassen sich dort wieder entfernen.
3. Der Rest steht unter **Zahlungen → Zur Klärung**: „Zuordnen“ (die Liste der
   offenen Rechnungen lässt sich durchsuchen — Stück der Rechnungsnummer, Name
   oder Betrag — und per Klick auf eine Spalte sortieren; Rechnung anklicken,
   dann wird gebucht), „in Odoo erledigt“ (schon von Hand gebucht) oder
   „ignorieren“ (gehört zu keiner Rechnung).
4. **Den Auszug nicht zusätzlich in Odoo importieren** — sonst stehen die
   Zahlungen doppelt.

Steht an einem Eingang „Buchung unklar“, brach die Verbindung beim Buchen ab:
in Odoo an der Rechnung nachsehen und dann „Steht in Odoo“ oder „nicht
gebucht“ wählen. Darunter stehen die offenen Rechnungen, überfällige zuerst.

## Wer darf was

Alle Mitarbeiter können mit Kunden und Verträgen arbeiten. Der Bereich
**Administration** (Einstellungen, Server, Odoo-Import, Benutzer & Rollen,
Verträge löschen) ist Admins vorbehalten — Rollen vergibt ein Admin unter
Administration → Benutzer & Rollen. Vertrauliche Verträge sieht vollständig nur,
wer die Rolle „Vertrauliche Verträge" hat. Das Wiki pflegen Admin, Compliance
und Wiki-Redakteure (nur ihre freigegebenen Themen). Kommunikationsleitlinien
geben ausschließlich Compliance und Admin frei. Die Seite **Zahlungen** sehen nur
Buchhaltung und Admin.

## Bei Problemen

Fehlermeldung oder etwas sieht falsch aus? Kurz an MP mit Kundennummer und
was ihr gemacht habt — wir sammeln alles und arbeiten es ab.
