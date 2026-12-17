# Feedback & offene Punkte (Sammelphase)

Gesammelte Beobachtungen aus der Nutzung des Interimsbetriebs — wird
abgearbeitet, wenn die Sammelphase beendet ist. Neue Punkte einfach unten anfügen.

## Nr. 1 · Kundenakte → Vertrag nicht anklickbar (2026-09-01, MP)

Aufklärung: kein Fehler — der Vertragslink sitzt in der Karte „Verträge"
rechts (Faktenspalte); gesucht wurde im Verlauf links im Hauptbild.

Daraus abgeleitete Idee (klein, für später): Verlaufseinträge mit
Vertragsbezug ebenfalls klickbar machen — die Timeline kennt das Sprungziel
bereits (VerweisTyp/VerweisId), es wird nur noch nicht als Link gerendert.

Status: erledigt (kein Fehler) · Folgeidee offen

## Nr. 2 · Kennzeichen „Individualentwicklung" am Kunden (2026-09-01, MP)

Einige Kunden haben eine Individualentwicklung erhalten. Das muss am Kunden
gekennzeichnet und hinterlegt werden können (was wurde entwickelt), sichtbar
in der Kundenakte.

Status: erledigt (09.09.2026) — Feld „Individualentwicklung" am Kunden
(max. 2000 Zeichen), Pflege in der Akte unter Stammdaten & Adressen; gesetzter
Text = Kennzeichen, erscheint in der Faktenzeile (Beschreibung als Tooltip);
jede Änderung erzeugt einen Verlaufseintrag. Kein Import überschreibt das Feld.

## Nr. 3 · Preis-Sonderabsprachen zeitlich befristet (2026-09-01, MP)

Es gibt Sonderabsprachen zum Preis, z. B.:
- 50 % Rabatt in den ersten 2 Jahren (prozentual, befristet)
- fester Betrag wird in den ersten 2 Jahren vom Preis abgezogen (absolut, befristet)

Muss am Kunden/Vertrag hinterlegbar sein, in der Akte sichtbar, auswertbar
(„wer hat Sonderabsprachen?") und später in Abo-Abrechnung + MRR-Auswertung
(Phase 4) korrekt einfließen — Rabatt mit Gültig-von/Gültig-bis, Typ
Prozent oder Betrag.

Status: offen (Anforderung; Datenmodell bei Phase-4-Vorbereitung, Kennzeichnung ggf. früher)

## Nr. 4 · Software wirkt unübersichtlich → Konzept „Kundenakte ruhig" (2026-09-01, MP)

Konzept-Mockup mit Beruhigungsprinzipien aus Variante B erstellt:
`mockup/akte-ruhig.html` · https://claude.ai/code/artifact/5646e699-a66b-4778-abae-7da8eadc5ebb
(Kundenliste 4 Spalten, Akte mit Faktenzeile + Aufklappern, Verträge als
Arbeitsliste, Farbe nur für Status, Verlauf klickbar).

Status: erledigt — Konzept vom Nutzer abgesegnet und am 03.09.2026 in die App
übernommen (Kundenliste 4 Spalten + Chips, Akte mit Faktenzeile/Aufklappern/
klickbarem Verlauf, Verträge mit KPI-Zeile + Arbeitsfiltern, Farbe nur für Status)

## Nr. 5 · Weitere Bestände aufnehmen (2026-09-01, MP)

Im Kunden Archiv liegen weitere Ordner mit demselben KundenNr-Dateinamen-Muster:
1_Bestellungen (1.929), 3_Installations-Protokolle (27), 9_Kündigungen (2),
Verträge_NTT Data_Kunden (8), 5_Softwaremiete (1), 6_DORA (1), 4_Datenschutz (2).
In Odoo außerdem 1.150 Bestellungen (sale.order) und 1.542 Ausgangsrechnungen.
→ Scanner um Dokumentarten je Ordner verallgemeinern; Import nach Mockup-Entscheid
(Konzept sieht Dokumentarten in Akte + Verlauf bereits vor).

Status: erledigt (03.09.2026) — Scanner verallgemeinert (Dokumentart je Ordner,
auch .doc/.docx), 1.903 Dokumente für 1.138 Kunden importiert; 396 neue
Vertragsakten (nur-Bestellungen → Status Entwurf). Manuell offen: 53 Dateien
ohne Nummer (v. a. Schweizer „Bestellung_Abfrageversion …_<Firma>.pdf") und
20 mit unbekannter Nummer — Liste per Dry-Run (`vertragsscan --dry-run`) abrufbar.
Odoo-Bestellungen (sale.order) und Rechnungen bleiben für Phase 2/4.

## Nr. 6 · Ansprechpartner-Rollen aus Odoo (2026-09-03, MP)

Hinweis: In Odoo gibt es Hauptansprechpartner und Technische Ansprechpartner
(x_studio_hauptansprechpartner / x_studio_technischer_ansprechpartner).
Stand heute: beide werden beim Kontakt-Import als Rollen übernommen und in
der Akte bevorzugt angezeigt. ZU KLÄREN mit MP: Was fehlt konkret — sollen
die Rollen prominenter erscheinen, in Odoo gepflegte Änderungen schneller
ankommen (Import-Rhythmus), oder gibt es Kunden, bei denen die Rolle fehlt?

Status: geschlossen mit Annahme (03.09.2026) — Haupt- und Technik-Rolle
werden importiert und in der Akte bevorzugt angezeigt; keine weitere
Anforderung genannt. Bei Bedarf einfach neu melden, was fehlt.

## Nr. 7 · Vertragsseite unübersichtlich (2026-09-03, MP, Screenshot)

Beobachtungen am Beispiel V00435 (Abel + Schäfer):
- Typ-Pill und Titel doppeln sich („Wartungsvertrag Wartungsvertrag").
- Das Eingabefeld „Neue Version … / Version registrieren" steht unter JEDEM
  Bestandteil → viel Formular-Rauschen; besser erst auf Klick zeigen
  (z. B. kleiner Link „Version hinzufügen").
- Bestellungs-Bestandteile heißen wie die Datei („6816") — nichtssagend;
  zudem heißen Wartungsvertrag- und Bestellungs-Datei beide „6816.pdf"
  (verschiedene Ordner) → verwechselbar. Ordner/Dokumentart am Dokument
  anzeigen, Titel sprechender machen (z. B. „Bestellung vom <Dateidatum>").

Status: erledigt (03.09.2026) — Titel-Dopplung entfernt (Typ-Pill nur noch,
wenn er nicht schon im Titel steht), Versions-Formular hinter „+ Version
hinzufügen", Herkunfts-Ordner steht jetzt am Dokument („— 1_Bestellungen").

## Nr. 8 · Karte Betrieb & Lizenzen zu luftig (2026-09-03, MP, Screenshot)

Die Lizenz-Positionen wirken verstreut (große Abstände zwischen den Zeilen,
Beispiel S00919). Kompakter setzen, Positionen optisch als Block unter dem
Abo-Kopf gruppieren.

Status: erledigt (03.09.2026) — Positionen als kompakter, dezent hinterlegter
Block unter dem Abo-Kopf.

## Nr. 9 · Insolvenz-Kennzeichnung über Odoo-Stichwörter (2026-09-03, MP)

Prozess: In Odoo Stichwort „Insolvenz" am Kunden setzen (Kontakte →
Stichwörter), Details in die interne Notiz; Vertragsfolge über Abo-Kündigung
(Kategorie wird automatisch „Ehemaliger Kunde").

Status: NEU ENTSCHIEDEN (03.09.2026, MP): Odoo-Stichwörter enthalten zu viele
fremde Infos (147 Kunden hätten Tags mitgebracht) → Übernahme zurückgebaut,
importierte Werte bereinigt. Stattdessen: Merkmale werden MANUELL in der
Kundenzentrale gepflegt (Akte → Stammdaten & Adressen → Merkmale), bleiben
bis zur bewussten Änderung; ändert der Odoo-Import Kundendaten eines
Merkmal-Trägers, wird das Merkmal gelb als „(prüfen)" markiert + Timeline-
Eintrag — Speichern setzt die Markierung zurück. Jede Vergabe/Änderung
erzeugt einen Verlaufseintrag. Air Berlin (12439) trägt „Insolvenz".

## Nr. 10 · Kunden-Archiv (2026-09-03, MP)

Kunden mit Merkmal (Einmalkauf, Insolvenz …) sollen in ein Archiv verschoben
werden können — per Button am Kunden; Rückkehr automatisch bei neuer
Geschäftsaktivität (z. B. neues Abo).

Status: erledigt (03.09.2026) — Button „Ins Archiv verschieben"/„Aus dem
Archiv holen" im Akten-Kopf, Archiv-Chip in der Kundenliste, archivierte
Kunden sind aus allen Standard-Sichten ausgeblendet. Automatische Rückkehr
bei laufendem Abo aus dem Odoo-Import oder neuem Vertrag (mit Timeline-
Eintrag); bewusst NICHT bei bloßen Stammdaten-Änderungen in Odoo. Air Berlin
(12439) ist archiviert.

## Nr. 11 · Filter geht beim Zurückspringen verloren (2026-09-03, MP)

Nach Kunde öffnen + Browser-zurück war die Chip-Auswahl (Kunden/Alle/Zu
klären …) wieder auf Standard.

Status: erledigt (03.09.2026) — Filter, Suche und Seite stehen jetzt in der
URL (?filter=…&suche=…&seite=…) und überleben Zurück-Navigation, Reload und
Lesezeichen. Verträge-Liste seit 08.09.2026 analog.

## Nr. 12 · Merkmale als Auswahlliste statt Freitext (2026-09-03, MP)

Bei den Merkmalen (Tags) soll eine Auswahl angeboten werden statt Freitext —
vordefiniert mindestens „Insolvenz" und „Einmalkauf"; neue Tags können zur
Auswahl hinzugefügt werden (und stehen dann allen zur Verfügung).

Umsetzungsidee: Merkmal-Stammliste als Einstellung/eigene Tabelle, Pflege im
Admin-Bereich; in der Akte Auswahl (Mehrfachauswahl?) + „Neues Merkmal…".
Freitext-Wildwuchs („Insolvent", „insolvenz", „Insolvenz!") wird so vermieden.

Status: erledigt (03.09.2026) — Merkmal-Stammliste als Tabelle (Seed:
Insolvenz, Einmalkauf), in der Akte Mehrfachauswahl per Chips + „Neues
Merkmal für die Auswahl" (steht danach allen zur Verfügung); kein Freitext
mehr am Kunden.

## Nr. 13 · Regel V2: gültiger Zeitraum + Kategorie Einmalbestellung (2026-09-03, MP)

Auslöser 11304/adquas: -1-Datei war eine Kündigung, kein Nachtrag — aktiver
Bestandsvertrag ohne Laufzeit ist kein Beleg für einen Kunden.

Status: erledigt (03.09.2026) — Kunde = laufendes Abo ODER aktiver Vertrag
MIT Laufzeit; aktive Verträge ohne Laufzeit → „Zu klären" (304). Neue
berechnete Kategorie „Einmalbestellung" (nur Bestellungen, nie Abo; 140).
Verteilung: 810 Kunden / 304 zu klären / 140 Einmalbestellung / 4.225
Interessenten. adquas: Vertrag auf Gekündigt gesetzt → Ehemaliger Kunde.
Beim Klären gilt: Kündigung gefunden → Vertragsstatus „Gekündigt" setzen.

## Nr. 14 · Standardverträge aus Word-Vorlage erstellen (2026-09-08, MP)

Anforderung: Verträge aus Word-Vorlagen im Portal erzeugen (Kundendaten
automatisch eingesetzt), als PDF, optional direkt per E-Mail an einen
Ansprechpartner verschicken und den Rücklauf überwachen.

Stufenplan:
- Stufe 1a (umgesetzt): Vorlagen-Verzeichnis als Admin-Einstellung
  (\\RS-W2019-01\Orga\13_Lizenzbedingungen - Vertrag IDprove, nur
  Root-Dateien = aktive Vorlagen); „Vertrag aus Vorlage" in der Kundenakte
  füllt die Word-Datei (bestehende Muster-Texte UND {{Platzhalter}}),
  legt sie im Zielverzeichnis ab, registriert sie an einer neuen
  Vertragsakte (Entwurf) mit Prüfsumme + Timeline. Ausgabe vorerst .docx.
- Stufe 1b (umgesetzt 25.09.2026): PDF-Export über Telerik Document
  Processing — die Vertragserzeugung legt jetzt ein PDF ab (Metadaten:
  rausoft GmbH, Vertragsnummer, Vorlagen-Stand) und registriert es; die
  gefüllte .docx liegt als bearbeitbare Quelle gleichnamig daneben.
  Optional wird das PDF digital signiert (PFX-Zertifikat als Einstellung,
  Passwort verschlüsselt) — Änderungen an der Datei machen die Signatur
  ungültig. Mit Testzertifikat verifiziert; echtes Zertifikat noch offen.
- Stufe 2 (Phase-2-Bausteine): Versand über die E-Mail-Warteschlange
  (SMTP-Zugangsdaten verschlüsselt!) + Rücklauf-Überwachung über
  Aufgaben/Wiedervorlage.

Status: Stufe 1a umgesetzt · 1b und 2 offen

## Nr. 15 · Chip-Reihenfolge in der Kundenliste durcheinander (2026-09-09, MP)

Die Reihenfolge der Filter-Chips wirkt unsortiert: „Alle" steht mitten drin,
„Gekündigt/Ehemalig" gleich an zweiter Stelle.

Idee: nach Arbeitslogik ordnen — erst die Kategorien im Lebenszyklus
(Kunden → Interessenten → Zu klären → Einmalbestellung → Gekündigt/Ehemalig),
dann die Meta-Sichten ans Ende (Alle · Mit Partner · Archiv), ggf. optisch
leicht abgesetzt.

Status: erledigt (09.09.2026) — Reihenfolge Kunden → Interessenten → Zu klären
→ Einmalbestellung → Gekündigt/Ehemalig, danach Trennstrich und die
Meta-Sichten Alle · Mit Partner · Archiv.

## Nr. 16 · „Ins Archiv verschieben" zu dominant in der Kundenakte (2026-09-09, MP)

Der Archiv-Button im Akten-Kopf ist ein riesiger Knopf — für eine seltene
Aktion viel zu präsent.

Idee: als kleinen, dezenten Textlink/Kleinknopf rechts im Akten-Kopf setzen
(oder in ein „…"-Menü), Beschriftung kürzen; „Aus dem Archiv holen" darf
sichtbarer bleiben, weil es im Archiv-Kontext die Hauptaktion ist.

Status: erledigt (09.09.2026) — „Ins Archiv" als dezenter Kleinknopf;
„Aus dem Archiv holen" bleibt in normaler Größe.

## Nr. 17 · Vertragsvorlagen-Verwaltung mit Compliance-Rolle (2026-09-10, MP)

Anforderung (MP):
- Verwaltung für Vertragsvorlagen: Compliance erstellt eine neue Word-Vorlage,
  ordnet sie einem Typ zu (z. B. NDA) und schaltet sie **produktiv**.
- Vorlagen werden **versioniert**; eine Version wird für die Verwendung durch
  bestimmte Rollen freigeschaltet (z. B. Vertrieb).
- In der Vertragsverwaltung sichtbar, **welcher Kunde welchen Versionsstand**
  (z. B. des NDA) unterschrieben/erhalten hat.
- Neue Rolle **Compliance** — nur sie verwaltet die Vorlagen.
- Quelle bleibt ein Server-Verzeichnis (heute Vorlagen.Verzeichnis).

Ergänzungsvorschläge (Claude, zur Diskussion beim Abarbeiten):
1. **Vorlagen-Stammsatz in der DB** (Name, Vertragstyp/BestandteilTyp,
   Beschreibung) + je Version eine eingefrorene Dateikopie mit SHA-256 in einer
   Versionsablage — nachträgliche Änderungen an der Word-Datei können so nie
   unbemerkt in eine freigegebene Version fließen (gleiches Prinzip wie bei
   Vertragsdokumenten).
2. **Status-Workflow je Version:** Entwurf → Produktiv → Zurückgezogen;
   höchstens eine produktive Version je Vorlage; beim Produktivschalten
   Pflichtfeld „Änderungsnotiz" (was ist neu) + Gültig-ab-Datum.
3. **Platzhalter-Prüfung vor Freigabe:** System meldet unbekannte {{…}}-Platz-
   halter (VorlagenDienst kann das schon) — Compliance sieht Warnungen, bevor
   die Version produktiv geht.
4. **Versionsstand am erzeugten Dokument speichern** → Auswertungen:
   „Welcher Kunde hat welche NDA-Version?" — ~~Arbeitsliste „Kunden mit
   veralteter Version"~~ entschieden 25.09.2026 (MP): nicht gewünscht, ältere
   unterschriebene Stände bleiben gültig.
5. **Nutzungsfreigabe je Rolle und Vorlage** (Vertrieb darf NDA + Wartungs-
   vertrag, Support nur X …); Erzeugen-Knopf in der Akte zeigt nur, was die
   eigene Rolle darf.
6. ~~Vier-Augen-Prinzip~~ — entschieden 10.09.2026 (MP): brauchen wir nicht.
7. **Bestandsübernahme:** heutige Root-Dateien im Vorlagen-Verzeichnis werden
   als jeweils Version 1 (produktiv) übernommen.
8. Rolle Compliance als neues Flag in MitarbeiterRolle (Benutzerverwaltung
   existiert seit 10.09.); Vorlagen-Verwaltung als eigener Admin-/Compliance-
   Bereich.

Status: KERN UMGESETZT (25.09.2026) — Seite „Vorlagen" mit Freigabe durch
Rolle Compliance (Admins dürfen auch): Entwurfsdateien im Vorlagen-Verzeichnis,
Freigabe friert Kopie als Version vN ein (Unterordner Freigegeben, SHA-256,
Freigeber + Änderungsnotiz); Kundenakte-Auswahl zeigt nur freigegebene
aktuellste Versionen; erzeugte Dokumente speichern die VorlagenVersion →
Auswertung „welcher Kunde hat welchen Stand" je Vorlage; Zurückziehen möglich.
Status: ERLEDIGT (25.09.2026) — Reste umgesetzt: **Dokumentart je Vorlage**
(bei Freigabe/Einstellungen; der erzeugte Bestandteil bekommt diese Art statt
pauschal „Lizenzvertrag"), **Nutzungsfreigabe je Rolle** (Vertrieb/Support/
Buchhaltung; keine Auswahl = alle, Compliance/Admin immer — Auswahl in der
Akte gefiltert UND serverseitig beim Erzeugen geprüft), **Gültig-ab-Datum**
(bis zum Stichtag bleibt die Vorversion gültig; Übersicht zeigt „v3 gilt ab …").
**Bewusst KEINE „veraltet"-Markierung** (Entscheidung MP 25.09.2026): Neue
Verträge entstehen nur aus der gültigen Version; unterschriebene Verträge mit
älterem Vorlagen-Stand bleiben gültig — Nachträge nur, wenn rechtlich nötig,
im Einzelfall. Die Auswertung „wer hat welchen Stand" bleibt reine Info. Bestehende Versionen gelten ab
ihrem Freigabedatum; Bestandsvorlagen stehen auf Lizenzvertrag — „NDA
Standard" o. Ä. nach dem Update einmal unter Vorlagen auf die richtige Art
stellen.

## Nr. 18 · Aktualität/Reihenfolge der Vertragsdokumente erkennen (2026-09-10, MP)

Beim Einlesen der Verträge (Bestandsscanner) soll erkennbar werden, welcher
Stand der aktuellste ist — z. B. bei 3 Bestellungen die zeitliche Reihenfolge
abbilden.

Umsetzungsidee:
- Je Dokument ein **Dokumentdatum** speichern. Quellen in dieser Reihenfolge:
  Datum im Dateinamen (z. B. „… 2026-09-08.docx"), sonst Datei-Änderungsdatum
  aus dem Dateisystem; -1/-2-Suffixe als Nachtrags-/Kündigungsreihenfolge.
- Bestandteile in Vertragsakte danach sortieren (neuestes oben), Bestellungen
  nummerieren („Bestellung 3 · 08.09.2026"), aktuellsten Stand im
  Vertragskopf und in der Vertragsliste ausweisen.
- Nachrüstung für den Bestand: Scanner-Lauf ergänzt das Datum idempotent an
  bereits importierten Dokumenten.

Status: ERLEDIGT (25.09.2026) — Dokumentdatum + Herkunft (Dateiname /
Dateidatum / Erzeugt / Manuell) und Folgenummer (-1/-2) am Bestandteil;
Erkennung von 2026-09-08, 08.09.2026, 8.9.26, 20260908 im Dateinamen, sonst
Datei-Änderungsdatum („ca."). Vertragsakte gruppiert nach Dokumentart, darin
neuestes oben, Nummerierung „Bestellung 3", „jüngstes Dokument"-Hinweis;
Stand im Akten-Kopf, in Vertragsliste und Kundenakte. Korrektur je Bestandteil
(„Korrigieren": Art, Titel, Datum; manuell gesetztes Datum hat Vorrang).
Nachrüstung: `vertragsscan` ergänzt fehlende Daten idempotent, zusätzlich
Knopf „Dokumentdaten nachtragen" unter Administration → Verzeichnisse
(läuft direkt auf dem Server, kein Import-Tool nötig).

## Nr. 19 · Dokumentart deutlicher kennzeichnen (2026-09-10, MP)

Bestellung, Wartungsvertrag, NDA usw. sollen auf einen Blick unterscheidbar
sein (Vertragsakte, Verträge-Karte in der Kundenakte, Vertragsliste).

Umsetzungsidee (im Ruhig-Konzept, Farbe bleibt dem Status vorbehalten):
kompakte Typ-Kürzel-Pills je Bestandteil (WV · BE · NDA · AVV · KÜ · NT …)
mit vollem Namen als Tooltip, in der Vertragsakte optional Gruppierung nach
Dokumentart, in Listen das Kürzel vor dem Titel.

Status: ERLEDIGT (25.09.2026) — Kürzel WV · LV · AVV · NDA · SV · NT · BE ·
IP · KÜ · SO als monochrome Pills (Tooltip = voller Name, Anzahl als „×5") in
Vertragsliste und Verträge-Karte der Kundenakte; Vertragsakte gruppiert nach
Dokumentart mit Kürzel je Bestandteil; Vorlagen-Auswahl zeigt die Art mit.
Formular „+ Bestandteil" bietet jetzt alle Dokumentarten an.

## Nr. 20 · Vertrauliche Verträge (Sondervereinbarungen, Partnerverträge) (2026-09-28, MP)

Es gibt Verträge, die nicht alle lesen dürfen — Sondervereinbarungen mit
Kunden und Verträge mit Partnern; sie liegen in einem eigenen Ordner.
Entscheidungen (MP): eigene Rolle; alle anderen sehen, **dass** es den
Vertrag gibt, plus manuell gepflegte Kurzinfos (Art, z. B. Provisionssatz),
damit sie nicht sofort nachfragen müssen.

Stufe 1 (umgesetzt 28.09.2026): Rolle **„Vertrauliche Verträge"** (bewusst
nicht in Admin enthalten); Bestandteil-Kennzeichen **Vertraulich** + für alle
sichtbare **Kurzinfo** (max. 300 Zeichen). Ohne Rolle liefert die API nur
Art, Datum und Kurzinfo — Titel, Beschreibung, Dokumente und Pfade verlassen
den Server nicht; Dateiabruf, Ändern und Registrieren → 403. Vertrauliche
Dokumente nur aus der neuen Einstellung **VertraulicheAblage.Verzeichnis**
(Administration → Verzeichnisse), normale Bestandteile dürfen keine Dateien
von dort registrieren. Verlaufseinträge nennen keine vertraulichen Titel oder
Dateinamen; Admin-Löschung listet vertrauliche Pfade nicht auf. Vertraulichkeit
lässt sich nicht aufheben, sobald Dokumente registriert sind. Der
`vertragsscan` liest den vertraulichen Ordner nicht.

Stufe 2 (umgesetzt 28.09.2026): **Partnerverträge + Partner-Akte.** Ein Vertrag
gehört genau einem Kunden ODER einem Partner (DB-Check-Constraint). Neuer
Bereich **Partner** (Übersicht mit Modell, Provision, Anzahl Kunden/Verträge)
und Partner-Akte (Stammdaten aus Odoo, nur lesend; Partnerverträge mit
Kürzeln, Stand und Kurzinfos; zugeordnete Kunden „vermittelt" / „Rechnung an
Partner"), aufgeteilt in **Kunden mit aktivem Abo** und **ohne aktives Abo**
(Interessenten u. a. — Ehemalige/Zu klären mit Kategorie-Hinweis, gleiche Regel wie
die Kundenliste; 08.10.2026). „+ Partnervertrag" legt die Vertragsakte an; neue Bestandteile
sind dort als vertraulich vorbelegt. Vertragsliste: Chip „Partnerverträge",
Suche findet Partnernamen, Kurzinfos stehen unter dem Vertrag (auch in der
Kundenakte). **Partner ist auch Kunde** (nutzt die Software selbst): manuelle
Verknüpfung Partner → Kunden-Datensatz in der Partner-Akte (mit Namensvorschlag,
höchstens ein Partner je Kunde); Partnerverträge bleiben am Partner, eigene
Nutzungsverträge/Abos am Kunden, beide Akten verlinken aufeinander. Offen: eigener Verlauf für Partner (Partnerverträge schreiben
noch keinen Verlaufseintrag), Partner-Stammdaten pflegen statt nur Odoo.

Wichtig für den Betrieb: NTFS-Rechte auf dem vertraulichen Ordner zusätzlich
einschränken (App-Pool-Konto + berechtigte Personen) — die App schützt nur den
Zugriff über die Kundenzentrale.

Status: Stufe 1 + 2 umgesetzt · Partner-Verlauf offen

## Nr. 21 · „Vertrag erstellen" und Vorlagenbereich überarbeiten (2026-10-08, MP, Screenshot)

Die Zeile „Vorlage · Angebot · Aus Vorlage erstellen" in der Kundenakte ist
gequetscht und zeigt nicht, was passiert (leeres Angebotsfeld bei Kunden ohne
Angebot). Im Vorlagenbereich fehlt der Überblick über alle Dateien im
Verzeichnis: was ist zugeordnet, aktiv, ersetzt …

Entscheidungen (MP): Fenster statt eigener Seite; nur aktuell gültige
Vorlagen anzeigen, mit „gültig seit".

Umgesetzt (08.10.2026):
- **Fenster „Vertrag aus Vorlage"** (Knopf „+ Vertrag aus Vorlage"): Vorlage
  (Kürzel, Version, gültig seit) → Angebot (mit Positionen, „ohne") und
  Ansprechpartner für Anrede/Name → **Prüfen** mit den tatsächlich
  eingesetzten Werten, Warnungen und unbekannten Platzhaltern (Server-
  Vorschau, gleiche Logik wie die Erzeugung) → Ergebnis mit „Zur Vertragsakte".
- **Dateitabelle im Vorlagenbereich** (Compliance): jede Datei mit Status
  neu / geändert seit Freigabe / aktiv / gilt künftig / ersetzt /
  zurückgezogen (Zuordnung per SHA-256 und gemerkter Quelldatei), Spalte
  Platzhalter (unbekannte `{{…}}` vor der Freigabe — Punkt 3 aus Nr. 17),
  Aktion „Freigeben …" bzw. „Neue Version …" im Fenster. Prüfung der
  eingefrorenen Kopien („Freigegeben": vorhanden + unverändert).
  Inhaltsgleiche Datei wird nicht erneut freigegeben.
- Vorlagen-Übersicht als Tabelle mit aufklappbaren Details (Versionen, wer
  hat welchen Stand, Dokumentart/Rollen, Zurückziehen).

Offen: **Probe-PDF** mit Testkunde vor der Freigabe.

Status: umgesetzt · Probe-PDF offen

## Nr. 22 · Wiki — Start mit Sanktionslisten (2026-10-14, MP)

Die Mitarbeiter sollen in der Kundenzentrale nachlesen können, wie bei uns was
funktioniert und wie wir was bezeichnen. Erstes Thema: Sanktionslisten —
gruppiert nach Land/Region (DE, EU, US …), je Liste: offizielle Bezeichnung,
wie sie bei uns und bei Kunden/Wettbewerbern heißt, Beschreibung,
Download-Link, Import (automatisch über den Sanction Admin oder von Hand),
wer überwacht + Vertretung, Prozess.

Umgesetzt (14.10.2026): Bereich **Wiki** (Navigation) mit Themenübersicht;
Katalog **Sanktionslisten** gruppiert nach Region, Suche über Name, Kürzel,
interne und andere Bezeichnungen, Filter (Standardumfang, Sanction Admin, von
Hand, Import offen, ohne Verantwortliche), aufklappbare Details, Pflege im
Fenster (Compliance/Admin; lesen alle). Verantwortlich/Vertretung als Auswahl
aus den Benutzern. Startbestand: 28 Listen aus der Sanktionslisten-Übersicht
von sanktionslisten.de (Stand 16.12.2025, P:\01_Vertrieb\…) — Fakten und
Links übernommen, Beschreibungen als eigene Kurzfassung. Offen für MP:
interne Bezeichnungen, Import, Verantwortliche/Vertretung und Prozesse je
Liste pflegen.

**Standardprozess je Importart** (14.10.2026, MP: ja): eigener Abschnitt
„Standardprozesse"; Listen ohne eigenen Prozess zeigen den Standard ihrer
Importart (mit Hinweis), ein eigener Prozess hat Vorrang und wird als
Abweichung gekennzeichnet.

**Pflege-Rechte** (14.10.2026, MP: Variante 2 mit Themen-Zuschnitt): neue Rolle
**Wiki-Redaktion**; je Redakteur werden die bearbeitbaren Wiki-Themen einzeln
freigegeben (Benutzer & Rollen, Feld `WikiThemen`), damit z. B. eine Person nur
Sanktionslisten pflegt und eine andere später Entwicklung oder Buchhaltung.
Admin und Compliance dürfen alle Themen. Neue Themen werden in
`Domain/Wiki/WikiThema.cs` registriert und tauchen dann automatisch in der
Themen-Auswahl auf. Serverseitig geprüft (`Dienste/WikiBerechtigung`).

**Texte und Ausrichtung** (14.10.2026, MP): Das Wiki wird die Quelle, aus der
später die eigene Sanktionslisten-Übersicht abgeleitet wird. Dafür eigenes Feld
**Relevanz** (getrennt von der Beschreibung) und ausführliche Texte in eigenen
Worten für alle 28 Listen (Migration; Fakten aus der Übersicht von
sanktionslisten.de, keine Übernahme der Fremdtexte). Wiki-Startseite nach
**Bereichen** (Compliance, Vertrieb). Nächstes Thema: **Preisliste** unter
Vertrieb (angelegt als Thema, Seite in Vorbereitung — Struktur mit MP klären;
interne Preise bleiben vertraulich, vgl. CLAUDE.md). Offen: Export der
Übersicht aus dem Wiki (Word/PDF).

**Preisliste** (14.10.2026, MP): Die Preislisten (intern + extern) entstehen
weiter im eigenen Preislisten-Projekt (das auch das Management Summary
erzeugt); das Wiki ersetzt es nicht, sondern zeigt den aktuellen Stand und das
Wissen drumherum. Dafür liefert das Projekt je Version zusätzlich eine JSON
(Schema `rausoft.preisliste/1`, Prompt und Schema in
`ANLEITUNG-PREISLISTEN-EXPORT.md`) mit fortlaufender Versionsnummer; erste
Lieferung v22 liegt unter `P:\01_Vertrieb\Preisliste`. Kundenzentrale:
**Import per Datei-Upload** (Wiki-Redaktion Thema Preisliste), Speicherung der
JSON unverändert mit Prüfsumme, Historie; Seite `/wiki/preisliste` mit Stufen,
Volumenpreisen, Add-ons, Sanktionslisten-Paketen, Benutzer-Paketen, Begriffen
intern ↔ extern, Sicherheit, Argumenten; **interne Teile** (WorldCheck,
Volumen-Pool, Vertriebshinweise, interne Hinweise, interne PDF) sehen nur
**Vertrieb, Admin, Compliance** — serverseitig gefiltert, mit Unit-Tests.
Sanktionslisten-Wiki zeigt je Liste, in welchem Preislisten-Paket sie steckt.
Zuständigkeit/Vertretung/Prozess je Wiki-Thema (`WikiThemaInfo`). Ablage
bleibt das P-Laufwerk (Einstellung `Preisliste.Verzeichnis`); ob das Wiki
später der Freigabe-Ort für alle Dokumente wird, ist offen. Für Phase 3
(Angebote) liegen die Preise damit bereits strukturiert vor.

**Struktur der Preislisten-Seite** (14.10.2026, MP: unübersichtlich): Die
Abschnitte (Stufen, Add-ons, Pakete, Benutzer, WorldCheck, Volume-Pool,
Begriffe, Vertriebshinweise, Sicherheit, Argumente) sind jetzt **anordenbar**
— Knopf „Abschnitte anordnen" (Wiki-Redaktion/Compliance/Admin), ▲/▼ je
Abschnitt, gilt für alle Leser; gespeichert in `WikiThemaInfo.Abschnitte`
(Schlüssel durch Komma), „Standardreihenfolge" setzt zurück. Standard stellt
WorldCheck jetzt vor die Begriffe intern ↔ extern. Die Listen Thema | Text
(Sicherheit, Vertriebshinweise, Argumente) stehen **linksbündig** in zwei
Spalten statt rechtsbündig; interne Texte als eigene Zeile mit Kennzeichen.

**Neuerungen, Lesebestätigung, Meldungen** (14.10.2026, MP): Abschnitte der
Preisliste sind standardmäßig **eingeklappt**; die Redaktion wählt im
Anordnen-Fenster je Abschnitt „ausgeklappt". Oben auf der Themenseite stehen
**Neuerungen** (Titel, Text, Kennzeichen „Lesebestätigung erforderlich"):
beim Import wird „Was ist neu" abgefragt (plus optionale Liste `aenderungen`
aus dem Export), Neuerungen sind auch nachträglich erfassbar/änderbar. Ohne
Pflicht wird nur protokolliert, wer sie gesehen hat; mit Pflicht bleibt der
Hinweis stehen, bis „Gelesen — bestätigen" gedrückt wurde. Zuständige sehen
**wer gelesen/bestätigt hat und wer fehlt** (Tabelle je Neuerung).
**Automatischer Vergleich** mit der Vorversion (neu / entfernt / geändert je
Abschnitt, auf die Sichtbarkeit des Lesers gefiltert, Unit-Tests). **Meldungen**:
jeder Mitarbeiter meldet auf der Themenseite, dass etwas fehlt oder falsch ist
(Bezug + Text); Verantwortlicher, Vertretung und Redaktion sehen offene
Meldungen als Abzeichen in der Navigation, auf der Wiki-Startseite und auf der
Seite und erledigen sie mit Antwort. Unbestätigte Pflicht-Neuerungen zählen
beim Betroffenen ebenfalls ins Abzeichen. Bausteine sind je Thema
wiederverwendbar (`WikiNeuerungen`, `WikiMeldungen`). **Offen:** E-Mail an den
Verantwortlichen, sobald SMTP eingerichtet ist (heute nur In-App-Hinweis).

**Löschen von Fehlanlagen** (15.10.2026, MP: doppelt angelegte Liste): im
Bearbeitungsfenster einer Sanktionsliste „Löschen …" mit Rückfrage (Redaktion/
Compliance/Admin); echte, nicht mehr geltende Listen weiterhin nur „eingestellt".

**Alle Länder wählbar** (04.12.2026, MP: Ukraine fehlte und ließ sich nicht
ergänzen): Die Auswahl „Land / Region" bietet jetzt alle Länder nach ISO 3166
mit deutschem Namen — oben „Häufig" in fester Reihenfolge (neu dabei: Ukraine),
darunter „Weitere Länder (A–Z)". Name steht vorn, Tippen springt zum Land. Kein
Anlegen nötig, keine Datenbankänderung (`Domain/Wiki/SanktionslistenRegionen`);
ein Land erscheint im Katalog, sobald die erste Liste dafür erfasst ist.

Status: umgesetzt · Pflege der Inhalte offen · Dokument-Freigabe über das Wiki offen · E-Mail-Benachrichtigung offen (SMTP)

## Nr. 23 · SSL-Zertifikate aller Server mit Ablauf-Erinnerung (2026-10-21, MP)

Anforderung (MP): Verwaltung der SSL-Zertifikate aller produktiven Server
(nicht nur ID.prove-SaaS). Zertifikate liegen bei IONOS, Laufzeit 6 Monate;
ca. 2 Wochen vor Ablauf per E-Mail erinnern, Empfänger einstellbar; die
Erinnerung wiederholt sich, bis bestätigt wurde, dass das neue Zertifikat
online ist.

Umgesetzt (21.10.2026):
- Seite **Server → SSL-Zertifikate** (`/zertifikate`): je Zertifikat
  Bezeichnung, Hostname/Port für die Live-Prüfung, optional ID.prove-Server,
  Anbieter (Standard IONOS), Laufzeit (6 Monate), Gültig bis, Vorlauf (14
  Tage), Empfänger (leer = Standardempfänger), Notiz, aktiv. Pflegen und
  bestätigen: **Support und Admin** (Policy „Betrieb"), lesen alle.
- **Erinnerung:** Hintergrunddienst stündlich; ab dem Vorlauf E-Mail an die
  Empfänger, wiederholt alle n Tage (Einstellung
  `Zertifikate.ErinnerungIntervallTage`, Standard 1) — auch nach Ablauf —
  bis jemand **„Neues Zertifikat ist online"** bestätigt und das neue
  Ablaufdatum einträgt (Vorschlag: Live-Datum, sonst bisher + Laufzeit).
  Versandfehler stehen am Zertifikat. „Erinnerungen jetzt prüfen und senden"
  stößt den Lauf manuell an.
- **Live-Prüfung:** TLS-Handshake zu Hostname:Port liest Ablaufdatum und
  Aussteller des tatsächlich ausgelieferten Zertifikats (täglich + „jetzt
  prüfen"); Abweichung zum eingetragenen Datum wird markiert („neuer als
  eingetragen — bitte bestätigen").
- **E-Mail-Versand (neu):** Administration → „E-Mail-Versand und
  Zertifikats-Erinnerungen": SMTP-Server, Port, Benutzer, SSL, Absender,
  Passwort verschlüsselt (Geheimnis `Mail.SmtpPasswort`), Testmail.
  Grundlage auch für spätere Benachrichtigungen (z. B. Wiki-Meldungen).
- Unit-Tests für die Erinnerungslogik (fällig/Intervall/Bestätigung/Vorschlag).

**Ausbau 21.10.2026 (MP: „alles bis auf ACME"):**
- **Automatische Erkennung:** Liefert der Server bei der Live-Prüfung ein
  Zertifikat mit späterem Ablaufdatum, übernimmt die Kundenzentrale es selbst,
  beendet die Erinnerung und schickt „Erledigt: … erneuert" an die Empfänger.
  Je Zertifikat abschaltbar (dann Bestätigung von Hand wie bisher; ebenso für
  Zertifikate ohne Hostname).
- **Zertifikate aus der Serverliste:** täglich (Einstellung
  `Zertifikate.ServerAutomatisch`) und per Knopf „Aus Serverliste anlegen" —
  Hostname aus der Server-URL, Ablaufdatum aus der Live-Prüfung.
- **Überwachung der Überwachung:** scheitert die Live-Prüfung n Tage am Stück
  (`Zertifikate.PruefstoerungTage`, 3), Warnmail (höchstens wöchentlich);
  **Wochenbericht** am eingestellten Wochentag (`Zertifikate.WochenberichtTag`,
  Montag) als Lebenszeichen mit allen Zertifikaten, auch per Knopf.
- **Erweiterte Prüfung:** Hostname-Abweichung, unvollständige Kette,
  ausgehandeltes Protokoll, Angebot von TLS 1.0/1.1 → Warnungen am Zertifikat.
- **Eskalation:** ab `Zertifikate.EskalationTage` (3) vor Ablauf zusätzlich an
  `Zertifikate.EskalationEmpfaenger` (Betreff DRINGEND), nach Ablauf zusätzlich
  an `Zertifikate.AbgelaufenEmpfaenger`.
- **Abzeichen:** Navigation „Server" zählt Zertifikate mit Handlungsbedarf;
  Server-Übersicht zeigt je Server ein SSL-Pill.
- **Verlauf** je Zertifikat (angelegt, erinnert, eskaliert, erkannt/bestätigt,
  Prüfstörung, Warnung, Versandfehler) — aufklappbar in der Liste.
- Nicht umgesetzt (Entscheidung MP): automatische Erneuerung per ACME/Let's
  Encrypt — als Thema fürs nächste Hosting-Gespräch notiert.

Status: umgesetzt · auf dem Server SMTP einrichten, Empfängerstufen setzen, Zertifikate aus der Serverliste anlegen

## Sammlung für das nächste Paket (ab 2026-12-03, MP: „erst sammeln, dann umsetzen“)

MP am 03.12.2026: „Ja, umsetzen“ — Nr. 24 bis 27 sind am selben Tag gebaut und ins Testsystem
eingespielt; der Stand steht an jedem Punkt.

### Nr. 24 · Knopf „Kundennummer vergeben“ unleserlich (2026-12-03, MP, Screenshot)

Im Kopf der Akte steht der Knopf dunkel mit kaum lesbarer Schrift und wirkt gesperrt.
Ursache: `.knopf.klein` setzt die Schriftfarbe auf „gedämpft“ — gedacht für
`knopf sekundaer klein`, hier trifft es einen Hauptknopf (gedämpfte Schrift auf der
Akzentfarbe). Beim Beheben alle `knopf klein` ohne `sekundaer` durchsehen.

Behoben: Die gedämpfte Schrift gilt nur noch für `knopf sekundaer klein`. Damit sind auch die
anderen kleinen Hauptknöpfe lesbar (z. B. „Für alle sichtbar machen“ am Hinweis).

Status: umgesetzt · im Testsystem (03.12.2026)

### Nr. 25 · Kundenakte entschlacken — gemeinsames Lagebild der Bereiche (2026-12-03, MP)

Die Akte ist lang und verschachtelt geworden. **Von MP entschieden:**

- Die Akte wird von Vertrieb, Technik und BackOffice genutzt; jeder Bereich soll sehen, was
  die anderen gerade mit dem Kunden tun.
- Rechte Spalte bleibt der Steckbrief des Kunden (Abo, Verträge, alle Ansprechpartner,
  Stammdaten).
- **Zahlungswarnung** für alle sichtbar: ohne Betrag; frühestens nach 30 Tagen Verzug oder
  sobald die Buchhaltung gemahnt hat. Mahnungen kommen aus Odoo. Voraussetzung: „Mahnstatus
  prüfen“ (Administration → Odoo) gegen das echte Odoo laufen lassen — zeigt, welche Felder
  die Warnung lesen muss.
- MPs Idee: Blöcke je Benutzer nach oben/unten verschieben.

**Vorschläge (Claude) — von MP am 03.12.2026 anhand des Mockups alle acht mit Ja entschieden:**

- Warnungen (Hinweis für alle, Zahlungsverzug, Sperren) fest ganz oben, automatisch.
- Block „Lage“ statt „Was lief zuletzt?“: eine Zeile je Bereich (Vertrieb, Technik,
  BackOffice), Klick filtert den Verlauf.
- „Offen bei diesem Kunden“: Aufgaben, Vereinbarungen und offene Vorgänge in einer Liste
  statt in drei Blöcken; der Verlauf rückt damit nach oben.
- Verlauf: Kennzeichen des Bereichs an jedem Eintrag, Filter je Bereich.
- Leere Blöcke auf eine Zeile schrumpfen; jeder Block zeigt höchstens fünf Zeilen.
- Sprungleiste unter dem Kopf mit Zahlen (Offen · Verlauf · Verträge · Ansprechpartner).
- Doppelte Knöpfe streichen („+ Aufgabe“, „+ Vertrag aus Vorlage“ stehen oben und im Block).
- Zugeklappt merken je Benutzer; Reihenfolge je Benutzer nur unterhalb von Warnungen und
  „Lage“ (sonst schiebt ein Bereich die Sicht auf die anderen weg).
- Buchhaltung kann die Zahlungswarnung für einen Kunden aussetzen (Grund, Datum) —
  z. B. Ratenzahlung, strittige Rechnung.

**Wunsch MP (03.12.2026) zur Leiste:** Die Knöpfe zum Anlegen stehen nur noch oben, und die
Leiste soll beim Scrollen sichtbar bleiben („alles scrollt, aber die Leiste bleibt immer
sichtbar“). Im Mockup eingebaut (zweite Fassung): eine Leiste mit Sprungmarken und Knöpfen,
die oben stehen bleibt. Dazu Vorschlag Claude: sobald die Leiste steht, zeigt sie den
Kundennamen und kurze Marken für die Warnungen („Zahlung offen“, „Sperre“, „Hinweis“),
weil die Warnungen dann aus dem Blick sind. **Beides von MP am 03.12.2026 mit Ja
entschieden.** Beim Umsetzen beachten:
Leiste höchstens zwei Zeilen hoch; auf schmalem Bildschirm je Zeile eine Reihe zum Wischen
statt Umbruch; Sprungziele dürfen nicht unter der Leiste landen; Abstand zur Kopfzeile der
App prüfen.

**Umgesetzt (03.12.2026), Einzelheiten in ANFORDERUNGEN.md „Kundenakte als Lagebild“:** feste
Leiste mit Sprungmarken, Knöpfen und Marken; Warnungen fest oben; „Lage“ je Bereich; „Offen bei
diesem Kunden“; Verlauf mit Bereichsfilter; „Ansicht anpassen“ je Benutzer; Zahlungswarnung ab
30 Tagen Verzug mit Aussetzen durch die Buchhaltung.

Abweichungen vom Mockup, bewusst:

- Der Kasten „Status“ ist in „Offen“ aufgegangen: offene Vorgänge stehen in der Liste,
  abgeschlossene (und erledigte Aufgaben, Vereinbarungen) über „… abgeschlossen — anzeigen“.
- „Wer mit wem“ aus „Was lief zuletzt?“ ist jetzt ein Schalter in der Filterzeile des Verlaufs;
  die Zeiträume (14/30/90 Tage, Alles) stehen im Kopf des Verlaufs. Die Liste „Zuletzt“ (drei
  Gespräche) ist entfallen — die „Lage“ zeigt den letzten Kontakt je Bereich.
- Das Bereichs-Kennzeichen steht im Verlauf wie bisher am Namen, nicht in einer eigenen Spalte.
- Im schmalen Fenster bleibt die Leiste nicht stehen (dort steht schon die Navigation fest).
- Die „Lage“ zeigt nur Bereiche, die mit dem Kunden zu tun haben; Mitarbeiter ohne Bereich
  tauchen dort nicht auf (im Testsystem am 03.12.2026: zwei Benutzer ohne Bereich).

Geprüft: lokal mit erfundenen Daten alle Abläufe (anlegen, aussetzen, wieder warnen, Ansicht
verschieben und speichern, Sprünge, Lage-Klick); im Testsystem Aufbau und „Lage“ mit echten
Bereichen. **Nicht geprüft:** die Zahlungswarnung gegen echte Odoo-Daten — im Testsystem fehlt
der Odoo-API-Key („Jetzt abgleichen“ meldet „Odoo ist nicht eingerichtet“); der Mahnstatus
(„gemahnt“) ist noch nicht angebunden, bis „Mahnstatus prüfen“ die Felder gezeigt hat.

**Nachtrag 03.12.2026, abends:** MP wollte den Live-Key nicht ins Testsystem legen — das
Testsystem liest Odoo jetzt nur noch aus der Odoo-Testdatenbank („Ja, umstellen“). Damit lief
der Abgleich: 9 Kunden mit Warnung. „Mahnstatus prüfen“ fand das Feld `last_reminder` an der
Rechnung; „gemahnt am“ ist angebunden und steht in der Warnung (8 der 9 Kunden).

Status: umgesetzt · im Testsystem (03.12.2026) · offen: Buchhaltung bestätigt an einem Fall,
dass „Last Reminder“ in Odoo der Tag ihrer Mahnung ist

### Nr. 26 · Administration: rohe Schlüsselnamen, falsch einsortiert (2026-12-03, beim Test aufgefallen)

- Vier Felder zeigen den internen Namen statt einer Bezeichnung: `Odoo.LetzterImport`,
  `Anfragen.OdooVorbelegung`, `Preisliste.Verzeichnis`, `VertraulicheAblage.Verzeichnis`.
- Unter „Verzeichnisse“ stehen Einstellungen, die keine Verzeichnisse sind (Kampagnennamen,
  ausgeschlossene Verkaufschancen, Vorbelegung).

Behoben: Die vier Felder haben eine Bezeichnung. Die drei Einstellungen der Website-Anfragen
haben eine eigene Kachel „Website-Anfragen“; unter „Verzeichnisse“ stehen nur noch Ablagen.
Im Testsystem angesehen (03.12.2026).

Status: umgesetzt · im Testsystem (03.12.2026)

### Nr. 27 · Testen und Veröffentlichen — offene Punkte (2026-12-03)

- Build-Stand in der App anzeigen (Datum, Commit), damit Test und Produktiv vergleichbar sind.
  **Umgesetzt (03.12.2026):** steht in der Administration unter den Kacheln („Eingespielter
  Programmstand“), gelesen aus der `stand.txt` des Veröffentlichen-Skripts.
- Nächtlichen Odoo-Import in die App holen (Uhrzeit in der Administration) statt eigenem
  Import-Paket mit geplanter Aufgabe. **Nicht gebaut:** Vorher muss MP sagen, was nachts laufen
  soll (nur Kontakte und Abos wie der Knopf — oder auch Chatter und Anfragen); im Testsystem
  läuft nichts von selbst, prüfbar wäre es dort nur per Knopf.
- Freigabe für das Produktivsystem und erster Lauf `veroeffentlichen.ps1 -Ziel Produktiv`.
- ~~Odoo-API-Key im Testsystem neu eintragen (MP).~~ Entfällt seit 03.12.2026: Das Testsystem
  liest aus der Odoo-Testdatenbank; der Live-Key gehört dort nicht hin.
- Benutzerin ohne E-Mail-Adresse: im Testsystem bekommt sie keine Mails (MP, Administration →
  Benutzer & Rollen).
- Fachlich klären: „ALBA plc & Co. KG“ und „ALBA Europe Holding plc & Co. KG“ (Nr. 23250 im
  alten CRM) — derselbe Kunde?
- Zwei Benutzer haben keinen Bereich — sie erscheinen nicht in der „Lage“ der Kundenakte (MP,
  Administration → Benutzer & Rollen).

Status: Build-Stand umgesetzt · übrige Punkte offen (MP)

### Nr. 28 · Vertragspaket: PDF-Anlagen und mehrere Verträge mit einem Klick (2026-12-03, MP)

**Fehler dabei gefunden und behoben (03.12.2026):** „Vertrag aus Vorlage“ meldete im Testsystem
„Das Zielverzeichnis liegt außerhalb des Vertragsablage-Verzeichnisses“. Ursache: Nach dem
Auffrischen aus dem Echtbetrieb stellte das Testsystem Vertragsablage und Zielverzeichnis
nebeneinander unter die Test-Ablage. Jetzt liegt das Ziel in der Vertragsablage
(`…\Vertragsablage\Erzeugt`); ein falsch stehender Wert wird beim Start korrigiert.

**Wunsch MP:**

- Der AVV liegt als fertiges PDF vor und muss nicht verändert werden — er soll als Anlage an
  einen Vertrag gehängt werden können.
- Mehrere Verträge sollen sich kombinieren lassen, z. B. Lizenzbedingungen und Datenvertrag
  für World-Check.
- Der Kunde soll mit einem Klick Lizenzvertrag, AVV und World-Check-Datenvertrag bekommen —
  den Datenvertrag nur, wenn World-Check im Angebot steht bzw. bestellt ist.

**Stand heute:** Vorlagen sind Word-Dateien mit Platzhaltern; das Fenster erzeugt einen Vertrag
je Durchgang („+ Weiteren Vertrag erstellen“), danach lassen sich alle zusammen per E-Mail
senden. Die Vertragsakte kennt schon Bestandteile mit Anlagen (AVV als Dokumentart, „gehört
zu“) — nur von Hand.

**Vorschlag (Claude), von MP noch nicht entschieden:**

- **PDF als Vorlage:** Neben Word-Vorlagen gibt es fertige PDFs (AVV). Freigabe und Versionen
  wie bisher (eingefroren, Prüfsumme); beim Erzeugen wird das PDF unverändert beigelegt.
- **Regel je Vorlage**, gepflegt bei den Vorlagen (Compliance): „immer“, „als Anlage zu
  <Vorlage>“ oder „nur wenn im Angebot ein Produkt mit <Stichwort> vorkommt“.
- **Fenster:** erst das Angebot wählen, darunter eine Häkchenliste „Das bekommt der Kunde“,
  nach den Regeln vorbelegt und änderbar; ein Knopf „Erstellen und per E-Mail senden“ öffnet
  das Mail-Fenster mit allen PDFs.
- **Ablage:** Der AVV wird Anlage des Lizenzvertrags in derselben Vertragsakte; der
  World-Check-Datenvertrag bekommt eine eigene Vertragsakte (eigene Unterschrift, an ihr
  hängt die Sperre der World-Check-Freischaltung).

Annahmen, bitte bestätigen: Der AVV braucht keine eigene Unterschrift (er gilt mit dem
Lizenzvertrag); die PDFs gehen als einzelne Anhänge in einer Mail, nicht zusammengefügt;
„World-Check im Angebot“ wird am Produktnamen der Angebotsposition erkannt.

**MP 03.12.2026:** alle drei Annahmen bestätigt, „Ja so bauen“. Am selben Abend gebaut und ins
Testsystem eingespielt (Einzelheiten: ANFORDERUNGEN.md, „Vertragspaket“). Zusätzlich: Die
Anhänge der Mail heißen jetzt nach dem Dokument („AVV.pdf“) statt nach dem Ablagenamen
(„25774-1.pdf“) — von MP noch nicht gesehen.

Zum Ausprobieren im Testsystem (Schritte bei MP/Compliance): unter „Vorlagen“ das AVV-PDF
freigeben (Dokumentart AVV), dort „ist Anlage zu … Lizenzbedingungen“ einstellen, die
Lizenzbedingungen auf „gehört immer dazu“; den World-Check-Datenvertrag freigeben und auf
„nur wenn im Angebot … World-Check“ stellen.

**Nachtrag MP 03.12.2026, abends — drei Wünsche, am selben Abend gebaut:** Platzhalter
`{{Angebotsdatum}}` (Angebotsdatum aus Odoo); Vorschau an jeder Datei auf der Seite „Vorlagen“
(PDF mit Beispielwerten, dazu erkannte, nicht erkannte und nicht verwendete Platzhalter);
„Ansehen“ je Dokument im Fenster vor dem Erstellen, mit dem Namen, unter dem es an der Mail
hängt. Im Testsystem an MPs Dateien geprüft: Die Lizenzbedingungen V1.6 nutzen sieben
Platzhalter, alle erkannt; `{{Angebotsdatum}}` steht dort noch nicht drin.

**MP 03.12.2026, später:** „Zum Angebot … ist kein Datum aus Odoo bekannt“, obwohl das Angebot
in Odoo ein Datum hat. Ursache: Das Datum wird erst seit dem 02.12. gespeichert, der letzte
Import im Testsystem war vom 24.11. — nach „Import jetzt ausführen“ (03.12., 19:40) haben die
geprüften Angebote ein Datum. Auf MPs Wunsch ist das Angebotsdatum im Fenster zusätzlich von
Hand setzbar. **Für Produktiv merken:** nach dem Einspielen einmal den Odoo-Import laufen lassen.

Status: umgesetzt · im Testsystem (03.12.2026) · offen: Regeln je Vorlage setzen (MP),
Versand im Testsystem ausprobieren

### Nr. 29 · Entwürfe verwerfen und neu erzeugen; kürzere Auswahl an der Mail (2026-12-03, MP)

**Wunsch MP:** „Wir sollten auch erstellte Verträge löschen können. Beim Senden eines Vertrages
per E-Mail habe ich viel zu viele Dokumente in der Auswahl. Es kann ja immer mal passieren, dass
man etwas Falsches im Dokument entdeckt und das dann ändern will.“ (Anlass: beim Ausprobieren
des Vertragspakets lagen an einem Kunden drei Entwürfe V01223–V01225 nebeneinander.)

**Entscheidungen MP 03.12.2026** (auf Claudes Vorschlag mit vier Fragen):

1. Die Dateien eines verworfenen Entwurfs werden **verschoben**, nicht gelöscht (Unterordner
   „Verworfen“ neben der Datei, Vertragsnummer vorn am Namen).
2. Verwerfen darf, **wer den Vertrag erstellt hat, und Admins**.
3. Ein schon **gesendeter** Entwurf lässt sich trotzdem verwerfen — im Verlauf und in der Meldung
   steht dann „wurde am … an … gesendet“ (Claudes Empfehlung, von MP übernommen).
4. **„Neu erzeugen“ mitbauen:** dasselbe Dokument noch einmal, als nächste Fassung in derselben
   Akte und mit derselben Vertragsnummer.

**Gebaut (03.12.2026, im Testsystem ab Stand 20:06 Uhr):** An jedem Entwurf, den die
Kundenzentrale aus einer Vorlage erzeugt hat, stehen in der Kundenakte (Block „Verträge“) die
Knöpfe „Neu erzeugen“ und „Verwerfen“. Verwerfen verlangt einen Grund; die Akte verschwindet
samt Anlagen, im Verlauf bleibt eine Zeile (Filter „Meilensteine“). Beides endet mit der
Unterschrift oder dem Status „Aktiv“. Im Mail-Fenster stehen nur noch die Entwürfe ohne
Unterschrift (nach dem Erzeugen: nur die neuen Dokumente), der Rest ist einen Klick entfernt.
Einzelheiten: ANFORDERUNGEN.md, „Entwürfe: neu erzeugen und verwerfen“.

**Geprüft:** lokal an erfundenen Entwürfen (Fassung 2 in derselben Akte; verworfen, Datei in
`Erzeugt\Verworfen`, Zeile im Verlauf). Im Testsystem: Die Knöpfe stehen an V01223–V01225, an
V00803 (nicht aus einer Vorlage) stehen keine. **Nicht geprüft:** Verwerfen und Neu erzeugen im
Testsystem selbst (MPs Entwürfe nicht angefasst), die Meldung „wurde gesendet“ (braucht eine
wirklich gesendete Mail), der Fall „weder Ersteller noch Admin“ an der Oberfläche (nur als
Regel getestet).

**Grenzen:** „Wurde gesendet“ erkennt die Kundenzentrale nur für Mails ab diesem Stand — und
nur, wenn über die Kundenzentrale gesendet wurde. (Die Knöpfe standen zuerst nur in der
Kundenakte — siehe Nachtrag.)

**Nachtrag MP 03.12.2026, 20:15 Uhr (Bild der Vertragsakte mit v2/v1 je Dokument):** „auch in
der Vertragsakte und das sieht nicht gut aus. Zu unübersichtlich.“ Am selben Abend gebaut:

- **Knöpfe auch in der Vertragsakte:** „Neu erzeugen“ und „Verwerfen“ stehen im Kopf von
  „Bestandteile & Dokumente“. „… und per E-Mail senden“ wechselt in die Kundenakte, das
  Mail-Fenster geht dort mit dem Vertrag auf. Nach dem Verwerfen zeigt die Seite, was passiert
  ist (samt Hinweisen), mit Knopf zur Kundenakte.
- **Dokumentliste ruhiger:** je Dokument nur noch die **aktuelle Fassung**, eine Zeile: Name,
  darunter leise „erzeugt <Datum> · <wer> · Vorlage vN“, rechts drei kleine Knöpfe. Frühere
  Fassungen stehen hinter „▸ n frühere Fassungen“. Pfad und Prüfsumme zeigt der Mauszeiger auf
  dem Dateinamen (die Prüfsumme stand vorher abgeschnitten in jeder Zeile).
- **Kein doppeltes PDF mehr:** Ein fertiges PDF (AVV), dessen Vorlage unverändert ist, bleibt
  beim Neu-Erzeugen, wie es ist — vorher entstand eine zweite, Byte für Byte gleiche Fassung
  (im Bild: AVV v1 und v2 mit derselben Prüfsumme). Im Fenster steht dazu „bleibt, wie es ist“.
  Schon entstandene Doppel (V01226 im Testsystem) bleiben; sie sind jetzt eingeklappt.

Geprüft: lokal durchgespielt (neu erzeugt aus der Vertragsakte: NDA Fassung 3, AVV bleibt bei
2; Wechsel ins Mail-Fenster der Kundenakte; verworfen aus der Vertragsakte, alle Fassungen im
Ordner „Verworfen“). Im Testsystem nur angesehen (V01226). MP hat Verwerfen und Neu erzeugen
im Testsystem inzwischen selbst benutzt (V01223–V01225 verworfen, V01226 Fassung 2).

**Nachtrag MP 03.12.2026, 20:27 Uhr:** „Die Anlagen wie der AVV sollten als Anlagen sichtbar
sein. Mir gefällt das so nicht. Das sieht nach einem weiteren Vertrag aus, aber beides gehört
ja zusammen und wurde auch zusammen zum Kunden geschickt.“ Am selben Abend gebaut:

- **Vertragsakte:** Eine Anlage hat keinen eigenen Block mit Überschrift mehr. Unter dem
  Hauptdokument steht „📎 Anlage — gehört zum Dokument darüber“, darunter je Anlage **eine
  Zeile**: Kürzel, Titel, leise Datei und Herkunft, rechts Ansehen/Ordner/Pfad. Umbenennen,
  Zuordnen, frühere Fassungen und „Version hinzufügen“ stehen hinter „ändern“ an der Zeile.
- **Kundenakte und Vertragsliste:** Die Anlage steht als „📎 Anlage: AVV · <Titel>“ eingerückt
  und leise unter ihrem Dokument, ohne eigenes Kürzel-Schild; ein Datum nur, wenn sie später
  dazukam.
- **„Stand“ der Akte:** Eine Anlage vom selben Tag wie ihr Hauptdokument zählt nicht mehr für
  sich — vorher stand an Lizenzvertrag + AVV „Stand: AVV vom …“, jetzt „Stand: Lizenzvertrag
  vom …“. Eine später nachgereichte Anlage (z. B. ein neues Preisblatt) bleibt der Stand. Der
  Hinweis „jüngstes Dokument“ erscheint nur noch bei mehreren eigenständigen Dokumenten.
  (Die Regel zum Stand hat Claude dazugenommen — von MP nicht ausdrücklich verlangt.)

Geprüft: lokal an einem neuen Probevertrag mit AVV-Anlage (Kundenakte, Vertragsakte, „ändern“
mit Formular); im Testsystem V01226 angesehen (Stand „Lizenzvertrag“, AVV als Zeile). Nicht
geändert: die Schilder der Dokumentarten oben an der Vertragszeile („LV“, „AVV“) — dort steht
der AVV weiter neben dem Lizenzvertrag.

Status: umgesetzt · im Testsystem (03.12.2026, Stand 20:33 Uhr) · weiter in Nr. 30

### Nr. 30 · Vertragsverwaltung übersichtlicher (2026-12-04, MP)

**Gesammelt von MP (vier Punkte, erst nach „ok wir setzen um“ gebaut):**

1. In der Kundenakte keine Knöpfe „Neu erzeugen“/„Verwerfen“ — „das ist die Kundenübersicht.
   Das reicht, wenn wir das in der Vertragsverwaltung haben.“
2. „Erst den Hauptvertrag, dann die Anhänge“ — überall prüfen und korrigieren (Anlass: Kasten
   „Hauptvertrag & Anhänge“ fragte zuerst nach dem Anhang).
3. In der Vertragsakte dürfen Hauptdokument und Anlage nicht durch „+ Version hinzufügen“
   unterbrochen werden.
4. „Beim Kunden sehe ich alle Verträge übersichtlich, öffne ich einen, sehe ich nur diesen“ —
   immer zurück zum Kunden; in der Vertragsliste zwei Zeilen für denselben Kunden. Auf Claudes
   Vorschlag entschieden: **Übersicht und Details nebeneinander**, Vertragsliste **je Kunde mit
   Umschalter**.

**Gebaut (04.12.2026, im Testsystem ab Stand 09:04 Uhr):**

1. Kundenakte, Block „Verträge“: nur noch Übersicht, keine Knöpfe. Beides steht in der
   Vertragsakte.
2. Reihenfolge: Kasten „Hauptvertrag & Anhänge“ fragt zuerst „Hauptvertrag: dieser Vertrag
   gehört zu …“, dann „Oder: Anhang hinzufügen“. Die Kürzel-Schilder nennen erst die Arten der
   Hauptdokumente, dann die nur als Anlage vorkommenden („NDA AVV“ statt „AVV NDA“). Im
   Mail-Fenster steht je Vertrag erst das Hauptdokument, dann die Anlage (vorher kam der AVV
   zuerst, weil er Sekunden später erzeugt wird). Liste der Vertragsseite: Anhänge eingerückt
   unter ihrem Hauptvertrag.
3. Vertragsakte: „+ Version“ steht oben in der Zeile des Dokuments neben „Umbenennen ·
   Zuordnen“; „aktuelle Fassung · ▸ 1 frühere“ steht in der Dokumentzeile. Die Anlage folgt
   direkt auf das Hauptdokument.
4. Vertragsseite: links „Verträge“ der Vertragspartei (Nummer, Status, Bezeichnung, Ende;
   Anhänge eingerückt; der geöffnete markiert; „Kundenakte ›“), rechts die Details. Ein Klick
   links wechselt den Vertrag, die Liste bleibt stehen. Oben der Pfad „Verträge › Kunde ›
   Vertrag“. Neben der Liste stehen die Stammdaten unter den Dokumenten (bis 1600 px Breite);
   im schmalen Fenster steht die Liste oben. Vertragsliste: Standard **je Kunde** — Kopfzeile
   mit Kunde, Zahl der Verträge („n vom Filter ausgeblendet“) und „Kundenakte ›“, darunter seine
   Verträge; geblättert wird nach Kunden. Umschalter „je Kunde / einzeln“ (in der Adresse,
   `?ansicht=einzeln`); „einzeln“ ist die bisherige Liste. Neuer Endpunkt `api/vertraege/je-kunde`.

Geprüft: lokal (Liste je Kunde, Filter mit ausgeblendeten Verträgen, Umschalter, Wechsel über
die Liste ohne Neuladen, schmales Fenster ohne seitliches Scrollen, Kundenakte ohne Knöpfe);
im Testsystem nur angesehen: 1210 Kunden auf 49 Seiten, Antwort in rund 0,4 s; der Kunde aus
MPs Bild mit beiden Verträgen in einem Block, Wechsel zwischen ihnen über die Liste.

**Nachtrag MP 04.12.2026, vormittags (gesammelt, dann „ja wir setzen alles um“):**

1. Der Kopf des Vertrags steht über Liste und Details; „Verträge“ links und „Bestandteile &
   Dokumente“ beginnen darunter auf gleicher Höhe.
2. „Bestandteile & Dokumente sieht unten nicht sauber aus“ (Knöpfe der Anlage größer und
   versetzt, „ändern“ als loser Text, Titel mitten im Wort umbrochen, langer Hinweistext).
3. MPs Frage „brauchen wir dort alle Buttons?“ — auf Claudes Vorschlag: **keine Knopfreihe je
   Dokument mehr.** Der Name ist der Verweis zum Ansehen (mit Auge-Symbol), daneben „⧉ Pfad“ zum
   Kopieren; einmal je Vertrag unten „Alles ansehen (n)“ (Hauptdokument und Anlagen nacheinander
   in der Vorschau, umschaltbar) und „Ordner öffnen“ (der Ordner der meisten Dokumente; liegt
   eine Datei woanders, steht an ihr ein eigenes „Ordner“). „ändern“ an der Anlage steht als
   Verweis oben rechts wie „Umbenennen · Zuordnen“ am Hauptdokument. Lange Namen brechen an
   Unterstrich, Punkt und Bindestrich um. Der Hinweistext ist auf „Fassungen sind unveränderlich“
   gekürzt, der Rest steht im Hinweis daran.

Geprüft: lokal (Lage von Kopf, Liste und Karte; „Alles ansehen“ mit Umschalten; Ansehen über den
Namen); im Testsystem V01227 angesehen — beide Zeilen gleich hoch, der AVV-Titel in einer Zeile.
„Alles ansehen“ zeigt die PDFs nacheinander zum Umschalten, nicht zu einer Datei zusammengefügt.
Nebenbei behoben: Die Umschalter „je Kunde / einzeln“ zeigten nicht, welche Ansicht aktiv ist.

Status: umgesetzt · im Testsystem (04.12.2026, Stand 10:12 Uhr) · offen: Rückmeldung MP

### Nr. 31 · Abo, Kundenakte und Lizenzen — Punkte von MP zum Testbetrieb (2026-12-15, MP)

Gesammelt am Abend nach dem ersten Durchsehen; **noch nichts davon umgesetzt** — MP
liest erst alles durch, weiter am 16.12.2026.

1. **Im Abo ist nicht zu sehen, zu welchem Kunden es gehört.** Der Kunde steht bisher
   nur klein und grau in der Unterzeile der Überschrift („für … (Kundennummer)“). Er
   gehört deutlich nach oben — Name, Kundennummer, Sprung in die Akte.
2. **Lizenzen und Abos sind dasselbe.** Der Kunde hat eine Lizenz „Professional SaaS
   15.000“ — das ist sein Abo. Mit dem neuen Block „Angebote, Abos & Rechnungen“ steht
   es in der Akte jetzt zweimal: dort und unter „Betrieb & Lizenzen“.
   Dazu die Altkunden: **Wartungsvertrag und Sanktionslisten-Abo** plus eine
   **Kauflizenz** (z. B. GRID oder PLUS) — die Kauflizenz ist kein Abo, gehört aber zu
   den Lizenzen.
3. **Später wird alles bei „Lizenzen“ zusammengefasst.** Bis dahin muss deutlicher
   sichtbar sein, dass die neue Anzeige **nur für den Testbetrieb** ist — sonst sieht es
   „extrem unübersichtlich“ aus.
4. **Die rechte Spalte der Akte ist zu lang**, wenn alles offen ist — Beispiel Kunde
   4393.

5. **Deckblatt des Angebots-PDF:** Hat das Angebot nur monatliche Beträge, füllt der
   schwarze Kasten „Monatlich“ die ganze Breite — „das sieht nicht schön aus“. Es sollen
   **immer beide Kästen** dastehen, „Einmalig“ und „Monatlich“ (der leere dann mit 0,00 €).
   Heute so gebaut in `AngebotPdf.Deckblatt` (ein Kasten über die ganze Breite, wenn eine
   Art fehlt). Gilt sinngemäß auch für ein reines Einmalangebot.

**Entschieden von MP (15.12.2026):** Die alten Kauflizenzen (samt Wartungsverträgen usw.)
kommen **aus Odoo**. **Neue Kauflizenzen werden nicht mehr verkauft** — im Katalog und im
Angebot braucht es dafür nichts; Kauflizenzen sind reiner Bestand der Altkunden.
Nachsatz von MP: Es kann sein, dass ein Kunde irgendwann „unbedingt die Lizenz kaufen
will“ — der Verkauf im Ausnahmefall darf also nicht verbaut sein. Heute geht das über das
„Freie Angebot“ mit einmaliger Position; es fehlt die Kauflizenz als eigene Sache im
späteren Block „Lizenzen“ (ohne Laufzeit, kein Abo).
Geklärt außerdem: „Betrieb & Lizenzen“ zeigt heute schon die Positionen des Odoo-Abos —
Lizenz und Abo sind dasselbe; das eigene Abo ist das künftige Modell, nur die Probe-Abos
und der zweite Block in der Akte sind Testbetrieb. Offen: An welcher Stelle in Odoo steht
die Kauflizenz selbst (Position im Wartungs-Abo oder alter Einmalauftrag)? Der Import
holt bisher nur Abos.

Offen für das Gespräch: Wie sieht „Lizenzen“ am Ende aus (Abo-Lizenzen und Kauflizenzen
in einem Block)? Soll der Testblock standardmäßig zugeklappt sein, eine eigene Seite
bekommen oder nur ein Link in der Akte sein?

## Backlog (Aufgaben beim Nutzer / für später)

- **Entra + IIS:** Klick-Anleitung liegt in `DEPLOYMENT.md` — sobald die
  App-Registrierungen existieren (Tenant-/Client-IDs), baut Claude MSAL ins
  Frontend + Produktions-CORS ein und das Deployment kann laufen.
- Klärungsliste abarbeiten (Chip „Zu klären", 304): Kündigung gefunden →
  Vertragsstatus „Gekündigt"; echtes Abo → in Odoo pflegen + abos-Import.
- 37 nicht zugeordnete Vertragsdateien manuell erfassen (Liste per
  `vertragsscan --dry-run`; Namens-Zuordnung hat 36 Schweizer Bestellungen
  bereits automatisch erledigt).
- KundenNr-Dubletten in Odoo bereinigen. Stand 08.12.2026: 15 Nummern mit Anhang
  („5599-5870“). Etwa die Hälfte waren keine Dubletten, sondern Rechnungsadressen,
  die Odoo als Unternehmen meldet — die ordnet der Import jetzt dem Kunden zu und
  legt den leeren Eintrag ins Archiv. Echte zweite Firmen mit derselben Nummer
  bleiben in Odoo zu klären; danach zieht der Import die Nummer ohne Anhang nach.
  Liste vorab: Administration → Odoo → „Kontakte-Import: Probelauf“.
- Backup-Plan für die Produktiv-DB einrichten (Hinweise in DEPLOYMENT.md)
- SQL Server 2017 auf RS-W2019-01: Support endet Okt 2027, Upgrade einplanen
- 7 Odoo-Abos hängen am Ansprechpartner statt an der Firma — seit 08.12.2026
  ordnet der Abo-Import sie dem Kunden zu (über die Odoo-ID des Ansprechpartners
  bzw. der Rechnungsadresse); nach dem nächsten Import prüfen
