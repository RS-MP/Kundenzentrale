# Testdrehbuch — einrichten, ausprobieren, zurückmelden

Stand 17.12.2026 · zum Durchspielen im **Testsystem**:
https://rs-w2019-01:8443/Kundenzentrale-Test (vorher einmal Strg+F5)

Dieses Drehbuch gibt es in der Kundenzentrale als **Formular zum Ausfüllen**: Menü
**Testdrehbuch**. Dort haken Sie je Schritt ab, ob alles gepasst hat, vermerken ein Problem
oder einen Wunsch und fügen bei Bedarf ein Bildschirmfoto ein. Zu jedem Schritt lässt sich
eine Erklärung aufklappen.

Die Kapitel **S, M, T, V und W** richten den eigenen Arbeitsplatz ein und führen durch
E-Mail, Tickets, Verträge und Vorlagen. Die Kapitel **A bis G** gehen Schritt für Schritt
durch die Rechnungskette, **H** einmal durch den ganzen Rundlauf von der Website-Anfrage
bis zur Rechnung. Je Schritt steht da, was zu tun ist und was danach zu sehen sein muss —
auch Kleinigkeiten wie ein missverständlicher Text sind ein Befund.

**Wichtig vorab**

- Angebote, Abos und Rechnungen sind hier **Probe-Belege**: Es wird nichts versendet, nichts
  geht nach Odoo oder an DATEV. Fehler beim Testen richten keinen Schaden an.
- Im Testsystem gehen E-Mails und Ticket-Antworten **an Sie selbst**, nicht an den Kunden.
- Im Testsystem stehen echte Kundennamen. PDFs und XML-Dateien von dort bitte **nicht**
  in Online-Prüfportale hochladen. Bildschirmfotos im Formular sehen nur Sie und die Admins.
- Bitte einen Kunden nehmen, mit dem gerade niemand sonst testet, und ihn oben im Formular
  eintragen.
- Wer was darf: Angebote und Abos legen **Vertrieb und Admin** an; Rechnungslauf,
  Festschreiben, Gutschrift und Storno machen **Buchhaltung und Admin**; Tickets bearbeiten
  **Support und Admin**; Vertragsvorlagen gibt **Compliance** frei. Kapitel, die nicht zu
  Ihrer Rolle gehören, können Sie überspringen.

---

## S · Einrichten: mein Arbeitsplatz (alle)

**Beginnt auf der Seite:** `meine-einstellungen`

Diese Schritte richten die Kundenzentrale für Sie ein. Sie gelten je System: im Testsystem
zum Üben, im echten System einmal richtig.

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| S1 | Unten im Menü **Meine Einstellungen** öffnen und den Block „Mein Benutzer“ lesen | Name, E-Mail-Adresse, Bereich und Rollen stimmen | Aus den Rollen ergibt sich, welche Menüpunkte Sie sehen und welche Kapitel dieses Drehbuchs Sie betreffen. Ändern kann die Angaben nur ein Admin (Administration → Benutzer & Rollen) — stimmt etwas nicht, bitte hier als Problem vermerken. Steht bei der E-Mail-Adresse „keine hinterlegt“, kann die Kundenzentrale Ihnen keine Mails zuordnen. |
| S2 | Unter „Darstellung“ zwischen **Hell**, **Dunkel** und **Wie das Gerät** umschalten | Die Seite wechselt sofort; der Schalter unten im Menü zeigt dasselbe | Die Wahl gilt für diesen Browser auf diesem Rechner. „Wie das Gerät“ folgt der Einstellung von Windows. |
| S3 | Unter „E-Mail-Signatur“ **„Aus Odoo holen“** klicken — oder die Signatur in Outlook markieren, kopieren, ins gestrichelte Feld klicken und Strg+V drücken | Die Meldung „… bitte in der Vorschau prüfen und speichern“ erscheint; die Vorschau zeigt Ihre Signatur | Outlook setzt seine Signatur bei Mails aus der Kundenzentrale nicht selbst ein — deshalb hinterlegt sie jeder einmal hier. Aus Outlook: eine neue Mail öffnen, die Signatur mit der Maus markieren, Strg+C. Ein Logo kommt nur mit, wenn es über eine Internetadresse eingebunden ist; aus Outlook kopierte Bilder liegen auf Ihrem Rechner und fehlen beim Empfänger. Feinheiten lassen sich unter „Als HTML bearbeiten“ ändern. |
| S4 | **„Speichern“** | „Gespeichert.“ — die Vorschau zeigt, was wirklich gespeichert ist | Beim Speichern entfernt die Kundenzentrale Skripte und eingebettete Inhalte. Sieht die Signatur danach anders aus als erwartet, bitte mit Bildschirmfoto vermerken. |
| S5 | Eine Kundenakte öffnen und oben **„✉ E-Mail“** klicken | In der Vorschau der Mail steht unten Ihre Signatur | Sie müssen nichts senden — das Fenster einfach wieder schließen. Steht dort „Die Outlook-Anbindung ist noch nicht eingerichtet“, bitte als Problem vermerken; das richtet ein Admin ein. |
| S6 | In der Kundenakte in der rechten Spalte **„Ansicht anpassen“**: einen Block nach oben schieben, einen anderen zuklappen, dann **„Fertig“** | Reihenfolge und Zugeklapptes bleiben — auch bei einem anderen Kunden und nach neuem Laden der Seite | Die Kundenzentrale merkt sich Ihre Anordnung für Sie persönlich, bei jedem Kunden. Warnungen und die „Lage“ bleiben immer oben. **„Standard wiederherstellen“** setzt alles zurück. |
| S7 | In Outlook eine Mail eines Kunden öffnen und das Add-in **„Kundenzentrale“** aufrufen | Der Bereich der Kundenzentrale öffnet sich und zeigt den Kunden mit **„E-Mail in die Kundenakte übernehmen“** | Fehlt das Add-in in Outlook, bitte als Problem vermerken — es wird einmal je Postfach eingerichtet. Der Kunde wird über die E-Mail-Adresse des Absenders gefunden; wird keiner gefunden, fehlt die Adresse als Ansprechpartner am Kunden. |
| S8 | Menü **Hilfe** öffnen und im Suchfeld ein Stichwort eingeben; danach auf einer beliebigen Seite das **„?“** im Seitenkopf anklicken | Die Hilfe zeigt die passenden Abschnitte; das „?“ springt in den Abschnitt zur jeweiligen Seite | „Als Markdown herunterladen“ liefert die Anleitung als Textdatei — zum Beispiel, um sie in den eigenen KI-Assistenten zu laden und dort Fragen zu stellen. Die Datei enthält keine Kundendaten und keine Preise. |

## M · E-Mail aus der Kundenakte und Textbausteine (alle)

**Beginnt auf der Seite:** `kunden`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| M1 | Kundenakte öffnen, oben **„✉ E-Mail“**, einen Ansprechpartner wählen | Das Fenster „E-Mail an …“ zeigt Empfänger und Vorschau; im Testsystem steht oben ein Hinweis, dass die Mail an Sie selbst geht | Weitere Adressen lassen sich mit Semikolon ergänzen. Ohne Ansprechpartner geht die Mail an die Adresse der Firma. Ein gelbes Band oben im Fenster ist ein „Hinweis für alle“ am Kunden. |
| M2 | Einen **Textbaustein** wählen und darüber einen eigenen Satz schreiben | Die Vorschau zeigt Anrede, Ihren Text, den Baustein und Ihre Signatur; Platzhalter wie die Anrede sind gefüllt | Die Vorschau zeigt genau, was verschickt wird. Kann ein Platzhalter nicht gefüllt werden (z. B. `{{Beleg.Nummer}}`), steht das da — dann geht nur „In Outlook öffnen“, und Sie ersetzen ihn dort von Hand. Hängt am Baustein eine Datei, steht sie als Anhang dabei. |
| M3 | **„Senden“** und die Rückfrage „Jetzt an … senden?“ bestätigen | „✓ Gesendet an …“; die Mail steht im Verlauf der Akte und liegt in Ihren gesendeten Elementen | Die Mail geht aus Ihrem eigenen Postfach. Beim ersten Mal fragt Microsoft kurz nach der Anmeldung. |
| M4 | Noch eine Mail vorbereiten, diesmal **„In Outlook öffnen“** | Der Entwurf öffnet sich in Outlook im Web (neuer Tab); im Verlauf der Akte steht „E-Mail vorbereitet“ | Dieser Weg ist richtig, wenn Sie den Text noch ändern oder weitere Dateien anhängen möchten. Fehlt in Outlook der Knopf „Senden“, ist die Mail nur zum Lesen geöffnet: oben auf den Stift klicken oder sie im Ordner „Entwürfe“ öffnen. |
| M5 | Die Mail in Outlook senden, zurück in der Kundenzentrale **„Stand prüfen“** | Im Verlauf der Akte steht jetzt die gesendete Fassung | Die Kundenzentrale holt die Fassung, die wirklich gesendet wurde — auch mit Ihren Änderungen aus Outlook. Löschen Sie den Entwurf in Outlook, verschwindet der Eintrag „vorbereitet“ wieder. |
| M6 | Menü **Vorlagen** → Reiter **E-Mail-Textbausteine**: einen Baustein anklicken, **„Text kopieren“**, in eine Outlook-Mail mit Strg+V einfügen | Der Text kommt mit Formatierung an; **„Betreff kopieren“** liefert die Betreffzeile | Für Mails, die Sie direkt in Outlook schreiben. Platzhalter wie `{{Kunde.Name}}` ersetzen Sie dort von Hand. Dateien nimmt „Text kopieren“ nicht mit — Anhang anklicken, herunterladen und in Outlook anhängen. |
| M7 | Nur Admin: **„+ Textbaustein“** — Name, Verwendung, Betreff und Text eingeben, einen Platzhalter über die Knöpfe einfügen, **„Speichern“** | Der Baustein steht in der Liste und im Mail-Fenster der Kundenakte zur Auswahl | Den Knopf sehen nur Admins; alle anderen überspringen diesen und den nächsten Schritt. Die Anrede gehört als Platzhalter `{{Briefanrede}}` in den Text, nicht ausgeschrieben. Die übrigen Bausteine kommen aus den eigenen Odoo-Mailvorlagen („Aus Odoo übernehmen“). |
| M8 | Nur Admin: den Probe-Baustein öffnen und mit **„Entfernen“** (zweimal klicken) wieder entfernen | Er verschwindet für alle aus der Liste und steht unter „Entfernt“; **„wiederherstellen“** holt ihn zurück | Entfernte Bausteine kommen bei der nächsten Übernahme aus Odoo nicht wieder. |

## T · Tickets (Support)

**Beginnt auf der Seite:** `tickets`

Für dieses Kapitel braucht es das eingerichtete Ticket-Postfach des Testsystems
(Administration → Ticket-Postfach). An welche Adresse die Test-Mail geht, sagt Ihnen ein Admin.

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| T1 | Aus Ihrem Postfach eine Test-Mail an das Support-Postfach schicken, kurz warten, Menü **Tickets** öffnen | Ein neues Ticket mit einer Nummer `T-…` liegt im **Pool** und ist als „ungelesen“ markiert; am Menüpunkt steht „neu“ | Jede neue Mail wird ein Ticket. „Ungelesen“ heißt: Es ist etwas eingegangen, das noch niemand geöffnet hat. Kommt nach einigen Minuten nichts an, ist das Postfach nicht eingerichtet oder wird nicht abgerufen — bitte vermerken. |
| T2 | Das Ticket öffnen und oben **„Übernehmen“** klicken | Rechts stehen Sie als zuständig; in der Liste steht das Ticket unter „Meine“ | Neue Tickets liegen im Pool, bis sie jemand nimmt. Zuständigkeit und Status lassen sich rechts jederzeit ändern. |
| T3 | Rechts den Kunden prüfen; ist keiner zugeordnet, über das Suchfeld zuordnen | Der Kunde steht rechts; das Ticket erscheint in seiner Akte unter „Lage“, „Offen bei diesem Kunden“ und im Verlauf | Erkannt wird der Kunde über die Absender-Adresse. In der Akte können alle Mitarbeiter das Ticket lesen; bearbeiten können es Support und Admin. Rechts stehen auch frühere Tickets des Kunden. |
| T4 | **„✉ Antworten“** | Ein Fenster öffnet sich mit Anrede und Signatur (Ihr Name, darunter die Support-Angaben); darüber stehen **An** und **Cc** und der Hinweis „Testsystem“ bzw. „Probebetrieb“ | Die Signatur im Ticket ist die des Supports, nicht Ihre persönliche aus „Meine Einstellungen“. An und Cc lassen sich ändern und gelten dann für alle weiteren Antworten des Tickets. Ist „Antworten“ grau, ist der Versand des Postfachs nicht eingerichtet. |
| T5 | Das Fenster am Kopf verschieben und an der Ecke unten rechts größer ziehen; dann **„Rechts andocken“** und wieder **„Als Fenster“** | Das Ticket dahinter bleibt lesbar; angedockt steht die Antwort als Spalte neben dem Verlauf; beim nächsten Öffnen ist die Anordnung noch da | So richten Sie sich das Antworten so ein, wie es Ihnen liegt. Der Browser merkt sich die Anordnung für diesen Rechner. Ein Doppelklick auf den Kopf setzt das Fenster zurück in die Mitte. Andocken gibt es nur auf breiten Bildschirmen. |
| T6 | Einen Antworttext schreiben, mit **„Datei anhängen“** eine Datei mitgeben, **„Senden“** | Die Antwort steht im Verlauf (eingerückt und farbig); der Status ist „Wartet auf Kunde“; die Mail kommt bei Ihnen an | Gesendet wird über das Support-Postfach. Im Testsystem geht die Antwort an Sie selbst statt an den Kunden. „Erledigt“ setzen Sie später selbst. |
| T7 | In Outlook auf die eben erhaltene Mail antworten | Die Antwort landet im **selben** Ticket; es ist wieder offen und „ungelesen“ | Schreibt der Kunde wieder, öffnet sich das Ticket von selbst. Von einer Antwort ist nur der neue Text zu sehen; „Frühere Mails anzeigen“ zeigt, was darunter zitiert ist. |
| T8 | **„Interne Notiz“**, Text eingeben, **„Notiz speichern“** | Die Notiz steht im Verlauf und ist als intern erkennbar; es geht keine Mail hinaus | Eine interne Notiz bleibt im Ticket und geht nie an den Kunden — für Absprachen im Team. |
| T9 | An der gesendeten Antwort aus T6 **„Als Vorlage übernehmen …“** — Namen und Einzelheiten des Kunden herausnehmen, einen Namen vergeben, **„Speichern“** | Die Vorlage steht in der Liste der **Antwortvorlagen** | So wird aus einer gelungenen Antwort eine Vorlage für alle im Support. Kundennamen gehören nicht hinein — dafür gibt es Platzhalter. |
| T10 | Seite **Tickets** → **„Antwortvorlagen“** → **„+ Neue Vorlage“**: Name und Text eingeben, einen Platzhalter über die Knöpfe einfügen, **„Speichern“** | Die neue Vorlage steht in der Liste | Platzhalter füllt die Kundenzentrale beim Verwenden. Anrede und Signatur setzt das Antwortfenster selbst — sie gehören nicht in die Vorlage. Hier lassen sich Vorlagen auch ändern und löschen. |
| T11 | In einem Ticket **„✉ Antworten“** und unter „Vorlage“ die neue Vorlage wählen | Der Text steht im Antwortfeld zwischen Anrede und Signatur und bleibt bearbeitbar; Dateien der Vorlage sind angehakt | Die Vorlage ist nur ein Anfang — den Text passen Sie für den Kunden an. Bitte vermerken, wenn beim Wählen einer Vorlage ein schon geschriebener Text verloren geht, den Sie behalten wollten. |
| T12 | Rechts den Status auf **Erledigt** setzen | Das Ticket steht in der Liste unter „Erledigt“ und nicht mehr unter den offenen | Alle vier Zustände sind jederzeit wählbar. Schreibt der Kunde auf ein erledigtes Ticket, öffnet es sich wieder. |
| T13 | In der Ticketliste im Suchfeld ein Wort aus dem Text Ihrer Test-Mail suchen | Das Ticket wird gefunden — auch wenn es erledigt ist — und die Fundstelle ist markiert | Die Suche geht über alle Tickets bis in den Text der Mails. Nützlich für „hatten wir das schon einmal?“. |
| T14 | In Outlook eine Mail aus dem eigenen Postfach **weiterleiten** an das Support-Postfach und ganz oben **Support Weiterleitung** schreiben | Das neue Ticket gehört dem ursprünglichen Absender der Mail; die übrigen Empfänger stehen in Cc | So wird aus einer Kundenmail, die bei Ihnen persönlich gelandet ist, ein Ticket. Ohne die zwei Wörter wird es ein Ticket von Ihnen selbst. |
| T15 | Ein Probe-Ticket, auf das noch niemand geantwortet hat, mit **„Löschen“** oben rechts entfernen | Das Ticket ist ganz verschwunden | Gedacht für Spam: Auch die Mail im Postfach wird gelöscht. Hat schon jemand geantwortet, kann nur ein Admin löschen — sonst auf „Erledigt“ setzen. |

## V · Vertrag aus Vorlage (alle, vor allem Vertrieb)

**Beginnt auf der Seite:** `kunden`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| V1 | Kundenakte öffnen, in der Leiste oben **„+ Vertrag aus Vorlage“** | Das Fenster „Verträge für den Kunden“ öffnet sich mit „1 · Angebot & Ansprechpartner“ | Zur Auswahl stehen nur Vorlagen, die aktuell gültig und für Ihre Rolle freigegeben sind. Fehlt eine, die Sie erwarten, bitte vermerken — die Freigabe macht Compliance (Kapitel W). |
| V2 | Das Angebot wählen (oder „ohne Angebotsnummer“) und den Ansprechpartner | Die zum Angebot passenden Vorlagen sind schon angehakt, mit dem Grund daneben | Die Angebotsnummer erscheint im Vertrag; „ohne Angebotsnummer“ lässt dort eine Lücke. Der Ansprechpartner bestimmt Anrede und Name. Was vorab angehakt ist, folgt den Regeln der Vorlagen: gehört immer dazu, nur bei einem bestimmten Produkt, oder Anlage zu einem Vertrag. |
| V3 | Vorlagen nach Bedarf an- oder abhaken und den Teil „Prüfen“ lesen | Dort stehen genau die Werte, die eingesetzt werden; fehlt etwas (z. B. die Anschrift), steht eine Warnung da | Was Sie von Hand an- oder abhaken, bleibt so, auch wenn Sie ein anderes Angebot wählen. Eine Warnung hier heißt: besser erst den Kunden ergänzen, sonst bleibt im Vertrag eine Lücke. |
| V4 | **„Nur erstellen“** | „✓ Vertrag erstellt“ (oder „… Verträge erstellt“) mit den Vertragsnummern zum Anklicken und „abgelegt als …“; Anlagen stehen mit Büroklammer darunter | Die Kundenzentrale füllt die Kundendaten in die Vorlage und legt den Vertrag als PDF ab; die bearbeitbare Word-Datei liegt gleichnamig daneben. Die Vertragsakte steht im Status **Entwurf**. Steht „Nicht gefüllt: …“ dabei, blieb ein Platzhalter offen. |
| V5 | Im selben Fenster **„✉ Per E-Mail senden“** | Das Mail-Fenster öffnet sich; die eben erzeugten Verträge und ihre Anlagen hängen als PDF schon an | Gehören mehrere Verträge zur Bestellung, vorher „+ Weiteren Vertrag erstellen“ — dann hängen alle an. Gesendet wird erst im Mail-Fenster; im Testsystem an Sie selbst. |
| V6 | Die Vertragsakte öffnen (Vertragsnummer anklicken) und das Dokument **ansehen** | Firma, Anschrift, Anrede, Angebotsnummer und Datum sind richtig eingesetzt | Neben „Ansehen“ gibt es „Ordner“ (öffnet die Ablage im Explorer) und das Pfad-Symbol (kopiert den Dateipfad). Stimmt ein Wert nicht, bitte mit Bildschirmfoto vermerken. |
| V7 | Am Entwurf **„Neu erzeugen“** und im Fenster bestätigen | Der Vertrag behält seine Nummer und bleibt Entwurf; die bisherige Fassung bleibt in der Akte | Für den Fall, dass am Kunden etwas korrigiert wurde. Hat der Kunde die alte Fassung schon bekommen, die neue noch einmal senden. |
| V8 | Unterschrift erfassen: am Bestandteil „Unterzeichnet am“ eintragen und die unterschriebene Datei mit **„+ Version hinzufügen“** registrieren | Der Vertrag gilt als unterschrieben; ein rotes Band „Noch nicht erlaubt …“ am Kunden verschwindet, falls eines da war | Erst mit **beidem** — Datum und Datei — gilt der Vertrag als unterschrieben. Kommt er per E-Mail zurück, geht es schneller über das Outlook-Add-in: „Unterschriebenen Vertrag ablegen“. Danach Status auf „Aktiv“ stellen und die Laufzeit pflegen. |
| V9 | Einen zweiten Entwurf anlegen (V1–V4), in seiner Vertragsakte **„Verwerfen“**, einen Grund eintragen, **„Entwurf verwerfen“** | „Entwurf … verworfen“; im Verlauf des Kunden bleibt ein Eintrag; in der Akte des Kunden steht der Vertrag nicht mehr | Für Entwürfe, die falsch angelegt wurden. Die Dateien wandern in den Ordner „Verworfen“ und werden nicht gelöscht. Verwerfen dürfen der Ersteller und Admins; ist der Knopf grau, steht der Grund darunter. |

## W · Vertragsvorlagen anlegen und freigeben (Compliance)

**Beginnt auf der Seite:** `vorlagen`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| W1 | Eine Word-Datei mit Platzhaltern (z. B. `{{Firmenname}}`, `{{Briefanrede}}`) ins Vorlagen-Verzeichnis legen, dann Menü **Vorlagen** → **„Aktualisieren“** | Die Datei steht unter „Dateien im Vorlagen-Verzeichnis“ mit dem Status **neu**; die Spalte „Platzhalter“ zeigt, was erkannt wurde | Das Verzeichnis ist `…\Kunden Archiv\0_Vorlagen`; das Testsystem hat einen eigenen Ordner — den Pfad nennt Ihnen ein Admin. Eine Datei dort ist zunächst nur ein Entwurf und für niemanden wählbar. Welche Platzhalter es gibt, steht auf der Seite unter „Bekannte Platzhalter“. |
| W2 | An der Datei **„Vorschau“** | Ein PDF mit erfundenen Beispielwerten; daneben, was erkannt und ersetzt wurde | Die Vorschau legt nichts ab. Sie zeigt vor der Freigabe, ob jeder Platzhalter erkannt wird und an der richtigen Stelle steht. |
| W3 | In der Word-Datei einen Platzhalter absichtlich falsch schreiben (z. B. `{{Firmename}}`), speichern, „Aktualisieren“, **„Vorschau“** | Der falsche Platzhalter steht unter „Nicht erkannt — bliebe im Vertrag stehen“ und als Warnung in der Liste | Genau davor schützt die Prüfung. Danach den Tippfehler wieder berichtigen. |
| W4 | **„Freigeben …“**: „— neue Vorlage —“, Name und Dokumentart eingeben, „Gültig ab“ leer lassen, Änderungsnotiz, **„Freigeben“** | Die Vorlage steht unter „Vorlagen“ mit Version v1; die Datei trägt den Status **aktiv** | Die Freigabe friert eine Kopie der Datei als nummerierte Version ein. „Gültig ab“ leer heißt sofort; mit Datum bleibt bis dahin die Vorversion wählbar. Die Dokumentart bestimmt, wie der erzeugte Vertrag eingeordnet wird. |
| W5 | An der Vorlage einstellen, welche Rollen sie verwenden dürfen und wann sie zum Vertragspaket gehört, **„Speichern“** | „✓ gespeichert“; die Regel steht als Text an der Vorlage (z. B. „Paket: gehört immer dazu“) | Keine Rolle gewählt heißt alle; Compliance und Admin dürfen immer. Die Paket-Regel bestimmt, was im Fenster „Verträge für den Kunden“ schon angehakt ist: immer, nur wenn im Angebot ein Stichwort vorkommt, oder als Anlage zu einem anderen Vertrag. |
| W6 | Eine Kundenakte öffnen, **„+ Vertrag aus Vorlage“** | Die neue Vorlage steht zur Auswahl bzw. ist nach ihrer Regel schon angehakt | Mit einem Benutzer ohne die freigegebene Rolle dürfte sie nicht erscheinen — wer das mit einer Kollegin oder einem Kollegen prüfen kann, bitte vermerken. |
| W7 | Die Word-Datei ändern, speichern, **„Aktualisieren“** | Die Datei trägt den Status **geändert seit Freigabe** und den Knopf „Neue Version …“ | Solange nicht neu freigegeben ist, entstehen Verträge weiter aus der eingefrorenen Version v1 — die Änderung an der Datei wirkt noch nicht. |
| W8 | **„Neue Version …“**, die bestehende Vorlage wählen, Änderungsnotiz, **„Freigeben“** | Die Vorlage steht auf v2; an der Vorlage ist zu sehen, welcher Kunde welchen Stand bekommen hat | Neue Verträge entstehen ab jetzt aus v2. Schon erstellte und unterschriebene Verträge behalten ihren Stand und bleiben gültig — es wird nichts als „veraltet“ markiert. |
| W9 | An der Vorlage **„Vorlage zurückziehen“**, in einer Kundenakte nachsehen, danach **„Wieder aktivieren“** | Zurückgezogen ist die Vorlage in der Kundenakte nicht mehr wählbar; nach dem Aktivieren wieder | Zurückziehen löscht nichts: Versionen und die Zuordnung zu Kunden bleiben erhalten. |
| W10 | Ein fertiges PDF (z. B. eine Anlage) ins Vorlagen-Verzeichnis legen, freigeben und als Regel **Anlage zu** einem Vertrag einstellen; dann diesen Vertrag für einen Kunden erstellen | Das PDF wird beim Erstellen mit abgelegt und hängt beim Versand als eigene Datei an — unverändert, ohne Kundendaten | Fertige PDFs werden dem Kunden genau so beigelegt, wie sie im Verzeichnis liegen. So entsteht mit einem Klick das ganze Vertragspaket. |

## A · Angebot und Bestellung (Vertrieb)

**Beginnt auf der Seite:** `kunden`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| A1 | Kundenakte öffnen, rechts im Block „Angebote, Abos & Rechnungen“ auf **„Neues Angebot“** | Der Produktkatalog öffnet sich, der Kunde ist vorbelegt | Den Block sehen Vertrieb, Admin, Compliance und Buchhaltung. Fehlt er, fehlt Ihnen die Rolle — dann dieses Kapitel überspringen. |
| A2 | Stufe und Stammdaten-Volumen markieren, Angebot anlegen | Das Angebot öffnet sich mit den Positionen; die Schulung ist als einmalige Position dabei | Im Katalog wird nur markiert, was der Kunde bekommen soll; Staffeln stehen als Tabelle. Aus der Auswahl ergeben sich die Positionen von selbst. |
| A3 | An einer Position einen **Rabatt** eintragen (z. B. 10 %, für 12 Monate), speichern | In der Summe ist der Rabatt abgezogen | Rabatt geht je Position oder über „Rabatt …“ für mehrere auf einmal, in % oder als fester Betrag, dauerhaft oder für eine Zahl von Monaten. World-Check ist beim Sammelrabatt zunächst ausgenommen. |
| A4 | **„Speichern und Vorschau“** | Das PDF zeigt Deckblatt und Angebotsseite; der Rabatt steht als eigene Zeile unter seiner Position | Bitte das PDF wie ein Kunde lesen: Stimmen Anschrift, Ansprechpartner, Texte, Summen? Alles Auffällige mit Bildschirmfoto vermerken. |
| A5 | **„Kunde hat bestellt …“**, Bestellnummer eintragen, „Automatisch“ lassen, **„Abo anlegen“** | Die Seite des neuen Abos öffnet sich; es trägt die Kennung des Angebots und „Probe“ | „Automatisch“ heißt: Das Abo verlängert sich von selbst. Die anderen Wege sind „automatisch mit dauerhafter Bestellnummer“ und „nur mit neuer Bestellung“ (Abo mit Ablaufdatum). |
| A6 | Zurück in die Kundenakte | Im Block stehen das Angebot mit „bestellt“ und das Abo mit „läuft“ | So sehen auch Technik und Buchhaltung, was der Kunde bestellt hat. |

## B · Rechnungslauf (Buchhaltung)

**Beginnt auf der Seite:** `rechnungslauf`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| B1 | Menü **Rechnungslauf**, Stichtag heute | Die Vorschau zeigt die Rechnung zum Abo aus A5: das erste Jahr im Voraus und die Schulung, mit der Bestellnummer | Die Vorschau rechnet nur — es entsteht noch nichts. Sie zeigt auch, was zurückgehalten ist (Bestellung fehlt) und wo ein Preis fehlt. |
| B2 | Beträge mit dem Angebot vergleichen | Laufende Positionen × 12 Monate, Schulung einmal, Rabatt als eigene Zeile | Bitte wirklich nachrechnen — genau hier soll auffallen, wenn die Kundenzentrale anders rechnet als erwartet. |
| B3 | **„… Probe-Rechnung(en) erzeugen“** | Unter „Bisherige Läufe“ steht der Lauf; die Rechnung heißt „Probe-Rechnung n“ | Der Lauf legt die Rechnungen an und schiebt bei den Abos den Zeitraum weiter. Eine Rechnungsnummer gibt es erst beim Festschreiben. |
| B4 | Am Lauf **„Lauf zurücknehmen“** | Der Lauf ist weg; die Vorschau zeigt dieselbe Rechnung wieder | Zurücknehmen geht, solange der Lauf nicht festgeschrieben ist — für den Fall, dass vor dem Lauf noch etwas zu berichtigen war. |
| B5 | Rechnungen erneut erzeugen, dann **„Lauf festschreiben“** | Der Lauf trägt „festgeschrieben“; die Rechnung heißt jetzt `PROBE-2026-…`; „Lauf zurücknehmen“ gibt es nicht mehr | Mit dem Festschreiben sind die Rechnungen unveränderlich und bekommen ihre Nummer — im Probebetrieb `PROBE-Jahr-0001`, je Jahr neu ab 0001. Berichtigen geht danach nur über Gutschrift oder Storno. |
| B6 | Rechnung öffnen, **„PDF ansehen“** | Briefbogen wie das Angebot, oben „PROBE — NICHT VERSENDEN“, Rechnungsnummer, Leistungszeitraum, Bestellnummer, Fälligkeit | Die Rechnung sieht aus wie die Angebotsseite, ohne Deckblatt. Bitte auf Pflichtangaben achten: Anschrift, USt-IdNr., Leistungszeitraum, Zahlungsziel. |
| B7 | Vorschau im Rechnungslauf noch einmal ansehen | Für diesen Kunden ist nichts mehr zu berechnen | Nichts wird doppelt berechnet: Der Zeitraum des Abos ist weitergeschoben. |

## C · Gutschrift und Storno (Buchhaltung)

**Beginnt auf der Seite:** `rechnungslauf`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| C1 | An der festgeschriebenen Rechnung **„Gutschrift …“**, die Schulung ankreuzen, Betrag verkleinern, Grund eintragen, **„Gutschrift erstellen“** | Ein eigener Beleg mit der nächsten Nummer öffnet sich: „Gutschrift“, negativer Betrag, „Bezieht sich auf“ die Rechnung, der Grund steht da | Gutschrift und Storno gibt es nur an festgeschriebenen Rechnungen. Die Rechnung selbst bleibt immer unverändert stehen. |
| C2 | PDF der Gutschrift ansehen | Titel „Gutschrift“, „Zu Rechnung: …“, Grund, negativer Betrag | Die Gutschrift spricht die Sprache ihrer Rechnung. |
| C3 | Zurück zur Rechnung | Unten steht die Gutschrift und „von der Rechnung bleiben … netto“; „Stornieren …“ gibt es nicht mehr | Eine Rechnung mit Gutschrift lässt sich nicht mehr ganz stornieren — sonst würde mehr aufgehoben als berechnet. |
| C4 | Noch eine Gutschrift versuchen, die mehr ausmacht als der Rest | Die Kundenzentrale lehnt ab und sagt warum | Mehrere Gutschriften sind möglich, zusammen aber nie mehr, als die Rechnung netto ausmacht. Ist die Meldung verständlich? |
| C5 | Ein zweites Abo anlegen (A1–A5), berechnen und festschreiben (B3, B5). An dieser Rechnung **„Stornieren …“** mit Grund, Haken **„Neu berechnen lassen“** setzen | Ein Beleg „Storno“ öffnet sich: alle Zeilen mit Gegenbetrag, die Menge mit Minus; die Rechnung trägt „storniert“ | Das Storno hebt die Rechnung ganz auf. Mit „Neu berechnen lassen“ steht das Abo wieder wie vor der Rechnung — das geht nur bei der jüngsten Rechnung des Abos. |
| C6 | Rechnungslauf, Vorschau | Die Rechnung zu diesem Abo steht wieder zur Berechnung an | Der nächste Lauf stellt die berichtigte Rechnung. |

## D · Einmalangebot (Vertrieb, dann Buchhaltung)

**Beginnt auf der Seite:** `kunden`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| D1 | Ein Angebot anlegen, das **nur einmalige Positionen** enthält (z. B. eine Schulung) | Unter den Summen steht „Einmalangebot: … es entsteht kein Abo“ | Ohne laufende Position gibt es nichts zu verlängern — deshalb kein Abo. |
| D2 | **„Kunde hat bestellt …“**, **„Bestellung eintragen“** | Kein Abo; am Angebot steht „Bestellt am …“ und dass der nächste Rechnungslauf die Positionen in Rechnung stellt | Die Bestellung allein löst noch keine Rechnung aus; das macht der nächste Lauf. |
| D3 | Am Angebot **„Bestellung zurücknehmen“**, danach wieder bestellen | Das Angebot war zwischendurch wieder offen und änderbar | Zurücknehmen geht nur, solange es noch keine Rechnung dazu gibt. |
| D4 | Rechnungslauf: Vorschau, Rechnungen erzeugen | Eine Rechnung ohne Abo, mit „Einmalangebot“ und der Bestellnummer | Diesen Schritt macht die Buchhaltung. |
| D5 | Rechnung öffnen (noch nicht festgeschrieben), unter „Angaben“ die **Sprache des PDF** auf Englisch stellen, PDF ansehen | Das PDF ist englisch („Invoice“, „Payment terms“ …) | Die Rechnung übernimmt die Sprache des Angebots; bis zum Festschreiben lässt sie sich umstellen. |

## E · E-Rechnung und XRechnung (Buchhaltung)

**Beginnt auf der Seite:** `rechnungslauf`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| E1 | An einer Rechnung unter „Angaben“ die Zeile **„E-Rechnung (ZUGFeRD)“** ansehen | „im PDF enthalten“ — oder oben auf der Seite ein Hinweis, was am Kunden fehlt (PLZ, Ort, Land, bei EU die USt-IdNr.) | Das PDF trägt das Rechnungs-XML in sich. Fehlt etwas am Kunden, entsteht das PDF ohne XML, bis es ergänzt ist. |
| E2 | PDF herunterladen, im Adobe Reader öffnen, Büroklammer (Anhänge) | Dort liegt `factur-x.xml` | Die Datei bitte nicht in ein Online-Prüfportal laden — sie enthält echte Kundennamen. |
| E3 | **„XML holen“**, dann „XML speichern“ | Eine XML-Datei mit dem Namen des Belegs | Dasselbe XML wie im PDF, einzeln — falls ein Empfänger nur das XML möchte. |
| E4 | In der Kundenakte **„✎ Merkmale & Server“**, eine **Leitweg-ID** eintragen (z. B. `991-12345-67`), speichern | „✓ gespeichert“; die Leitweg-ID steht im Kopf der Akte | Die Leitweg-ID ist die Adresse einer Behörde für E-Rechnungen. Nur Kunden mit Leitweg-ID bekommen eine XRechnung. |
| E5 | Zurück zur Rechnung | Unter „Angaben“ gibt es **„XRechnung holen“** — oder oben den Hinweis, dass ein Ansprechpartner mit E-Mail-Adresse fehlt | Für die XRechnung braucht der Kunde einen Ansprechpartner mit E-Mail-Adresse und der Rolle Rechnungsempfang (oder einen Hauptansprechpartner). |
| E6 | „XRechnung holen“, speichern | Eine XML-Datei „…-xrechnung.xml“ | Diese Datei wird im Portal der Behörde hochgeladen. |
| E7 | Leitweg-ID am Kunden wieder leeren | Sie verschwindet aus dem Kopf der Akte; an der Rechnung gibt es keine XRechnung mehr | Aufräumen, damit der Testkunde wieder so ist wie vorher. |

## F · Abo im Lauf der Zeit (Vertrieb, dann Buchhaltung)

**Beginnt auf der Seite:** `abos`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| F1 | Am Abo **„Erweiterung anbieten (Upsell)“**, etwas dazunehmen, Angebot bestellen | Das Abo hat die neue Position; im Protokoll steht die Erweiterung | Im Katalog nur markieren, was dazukommt. Das Angebot rechnet anteilig nach Abo-Monaten bis zur nächsten Verlängerung; halbe Monate gibt es nicht. |
| F2 | Rechnungslauf, Vorschau | Eine Rechnung nur über die neue Position, für die restlichen Abo-Monate bis zur Verlängerung | Abo-Monate zählen ab dem Tag des Startdatums (Abo vom 11.12.: 11.12.–10.01. …). |
| F3 | Rechnungslauf mit Stichtag **am Tag der nächsten Verlängerung** (Datum steht am Abo) | Die Rechnung für das nächste Jahr; „neuer Zeitraum“; eine Bestellnummer, die nur fürs erste Jahr galt, steht nicht mehr drauf | Der Stichtag lässt sich frei wählen — so sieht man heute schon, was in einem Jahr berechnet wird. |
| F4 | Diesen Lauf erzeugen und festschreiben | Die Nummer beginnt mit `PROBE-` und dem **Jahr des Stichtags** | Der Nummernkreis läuft je Jahr. |
| F5 | Am Abo **„Kündigung eintragen / Abo beenden …“** zum Ende des Zeitraums | Das Abo zeigt „gekündigt“; es entsteht ein Vorgang mit „PROBE — NICHTS DEAKTIVIEREN“ | Der Vorgang sorgt dafür, dass der Kunde nach dem letzten Tag deaktiviert wird; seine Schritte starten erst dann. Bei einem Probe-Abo ist er deutlich als Probe gekennzeichnet. |
| F6 | Rechnungslauf mit Stichtag an der übernächsten Verlängerung, Vorschau | Für das gekündigte Abo wird nichts mehr berechnet | Nach dem Ende des Abos entsteht keine Rechnung mehr. |

## G · Aufräumen (Vertrieb, Buchhaltung)

**Beginnt auf der Seite:** `kunden`

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| G1 | An der Rechnung zum Einmalangebot **„Probe-Rechnung löschen“** | Die Rechnung ist weg; am Angebot lässt sich die Bestellung zurücknehmen | Löschen geht nur bei Probe-Belegen. Echte Rechnungen werden später nie gelöscht, nur storniert. |
| G2 | Die Probe-Abos löschen (auf der Seite des Abos) | Ihre Rechnungen, Gutschriften und Stornos sind mit weg; die Angebote stehen wieder auf „offen“ | So bleibt der Testkunde für den nächsten Durchgang sauber. |
| G3 | Die Probe-Angebote löschen | In der Kundenakte steht im Block nichts mehr von diesem Test | Steht doch noch etwas da, bitte mit Bildschirmfoto vermerken. |

## H · Rundlauf: von der Website-Anfrage bis zur Rechnung (Vertrieb, dann alle)

**Beginnt auf der Seite:** `anfragen`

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

| Nr. | Schritt | Das muss zu sehen sein | Erklärung |
|---|---|---|---|
| H1 | Menü **Anfragen**: den Text einer Website-Anfrage aus Outlook einfügen (Strg+A, kopieren), **„Auslesen“** | Formular, Firma, Ansprechpartner, E-Mail, Telefon und Herkunft sind erkannt. Steht die Firma schon im Bestand: „… mögliche Treffer im Bestand“ | Die Kundenzentrale liest kein Postfach — der Mailtext wird von Hand eingefügt. Wird ein Feld nicht erkannt, bitte den Fall vermerken (ohne den Mailtext selbst). |
| H2 | Firma im Bestand: **„Speichern und zuordnen“**. Firma unbekannt: **„Als Interessent anlegen und speichern“** | Die Anfrage steht in der Liste, mit Kunde bzw. Interessent. Der Interessent hat eine Nummer `I-…` und in der Akte die Marke „Interessent“; im Verlauf „Als Interessent angelegt“ und „Website-Anfrage: …“ | Ein Interessent steht nur in der Kundenzentrale, nicht in Odoo. Zum Kunden wird er erst in H17. |
| H3 | Denselben Text noch einmal einfügen und speichern | Abgelehnt: „Diese Anfrage ist bereits gespeichert.“ | Schutz davor, dass zwei Kollegen dieselbe Anfrage erfassen. |
| H4 | Die Anfrage in der Liste aufklappen, **„Verkaufschance anlegen“** | Die Seite der Verkaufschance öffnet sich: Titel „Formular – Firma“, Kunde und Kontakt übernommen, Stufe „Neu“; rechts im **Werdegang** „Anfrage: …“ und „Stufe Neu“ | Der Werdegang zeigt mit Datum alle Stationen einer Chance — er füllt sich in den nächsten Schritten. |
| H5 | Kundenakte öffnen | Block „Lage“: Zeile Vertrieb mit „Verkaufschance (Neu): …“. Unter „Offen bei diesem Kunden“ → „Verkaufschancen“ steht sie mit „kein nächster Schritt geplant“ | „Kein nächster Schritt geplant“ heißt: Niemand wird an diese Chance erinnert — deshalb gleich eine Aufgabe (H6). |
| H6 | An der Verkaufschance **„+ Aufgabe“**: z. B. „Infomappe nachfassen“, Art Anruf, fällig in drei Tagen, zuständig Sie selbst | Die Aufgabe steht an der Chance, im Menü **Meine Aufgaben** (mit Verweis auf die Chance) und in der Kundenakte als „nächster Schritt: …“ | Aufgaben lassen sich weitergeben oder in den Pool eines Bereichs legen. |
| H7 | An der Verkaufschance **„✉ E-Mail“**, die Vorlage aus der Vorbereitung wählen | Im Fenster steht „⚡ Nach dem Senden rückt die offene Verkaufschance des Kunden in die Stufe „Qualifiziert““ | Das Mailfenster kündigt an, was die Vorlage auslöst — nichts passiert unbemerkt. |
| H8 | **„Senden“** (im Testsystem geht die Mail an Sie selbst, nicht an den Kunden) | Die Verkaufschance steht in „Qualifiziert“; im Werdegang „Stufe Qualifiziert“ mit der Vorlage als Anlass; bei den Aufgaben ist **von selbst** „Hat der Kunde die Infomappe gelesen?“ entstanden, fällig in 5 Tagen | Die Aufgabe kommt aus der Einstellung der Stufe (Vorbereitung). Von selbst geht eine Chance nur nach vorn, nie zurück. |
| H9 | In Outlook eine Antwort des Kunden öffnen und mit dem **Outlook-Knopf in die Akte übernehmen** | Im Werdegang „Kunde hat geantwortet: …“. Die Stufe ist **nicht** gewechselt, es gibt keine neue Aufgabe | Eine Antwort wird nur vermerkt. Was sie bedeutet, entscheiden Sie. Hat der Kunde mehrere offene Chancen, wird nichts vermerkt — die Kundenzentrale rät nicht, welche gemeint ist. |
| H10 | Eine Buchungsbestätigung von MS Bookings öffnen und mit dem Outlook-Knopf in die Akte **dieses Kunden** übernehmen (Kunde von Hand wählen, wenn er nicht erkannt wird) | Die Verkaufschance steht in „Präsentation“; im Werdegang „Termin bestätigt: …“. Eine zweite Bestätigung ergibt einen zweiten Termin-Eintrag | Erkannt wird die Bestätigung an den Wörtern im Betreff (Vorbereitung). Bitte vermerken, was bei Ihnen wirklich im Betreff steht. |
| H11 | An der Verkaufschance **„€ Angebot“** — der Produktkatalog öffnet sich für den Kunden; Angebot anlegen wie in A2–A4 | Die Verkaufschance steht in „Angebot“; im Werdegang „Angebot … angelegt“ zum Anklicken | Dafür muss die Chance einem Kunden zugeordnet sein. |
| H12 | Am Angebot **„Kunde hat bestellt …“** wie in A5 | Das Abo ist da. An der Verkaufschance steht „Angebot … ist bestellt — bitte mit „Gewonnen …“ abschließen“; im Werdegang „Angebot … bestellt“. Die Chance ist **noch offen** | Eine Bestellung schließt die Chance nicht von allein ab — „Gewonnen“ klicken Sie selbst. |
| H13 | An der Verkaufschance **„Gewonnen …“** → „Neuen Vorgang anlegen“ → **„Weiter: Vorgang anlegen“**, Vorgangstyp „Neue Bestellung“, anlegen | Die Verkaufschance ist gewonnen und zeigt den Vorgang; die Schritte des Vorgangs sind Aufgaben der Bereiche | Der Vorgang verteilt die Arbeit nach der Bestellung auf die Bereiche. Läuft zum Kunden schon ein Vorgang, lässt er sich stattdessen auswählen. |
| H14 | Kundenakte öffnen | „Lage“ zeigt je Bereich, was offen ist; die Verkaufschance steht nicht mehr unter „offen“; im Verlauf „Verkaufschance gewonnen: …“ | Die Akte ist das Lagebild für alle: Jeder sieht, was die anderen Bereiche am Kunden tun. |
| H15 | Als Kollegin oder Kollege aus Technik bzw. Buchhaltung: **Meine Aufgaben** | Die Schritte des Vorgangs für den eigenen Bereich stehen im Pool | Wer diesen Schritt nicht selbst prüfen kann, bittet jemanden aus dem Bereich oder überspringt ihn. |
| H16 | Rechnungslauf wie in **B1–B6** | Die erste Rechnung zum Abo, mit der Bestellnummer aus H12 | Diesen Schritt macht die Buchhaltung. |
| H17 | Nur beim Interessenten, sobald er Kunde wird: in seiner Kundenakte oben **„Kunde in Odoo anlegen …“** | Ein Fenster zeigt, was Odoo schon kennt: passende Firmen zum Auswählen oder „Neue Firma … anlegen“, den Ansprechpartner, die Anrede zum Bestätigen. Nichts ist geschrieben | Erst ansehen, dann schreiben: Das Fenster zeigt vorab, was in Odoo entstehen würde. Bitte zuerst mit einem Probe-Interessenten. |
| H18 | Auswahl prüfen, **„In Odoo anlegen“** | Die Schritte stehen da (Firma, Ansprechpartner, Hauptansprechpartner) mit Verweis „Firma in Odoo öffnen ↗“. In Odoo gibt es **keine** neue Verkaufschance. Im Testsystem steht dabei „In der Odoo-Testdatenbank angelegt … nicht verbunden“ | Im Testsystem wird nur in die Odoo-Testdatenbank geschrieben. Stimmen in Odoo Name, Anschrift, USt-IdNr., die Kennzeichnung als Unternehmen und der Hauptansprechpartner? |
| H19 | Nur im echten Betrieb: Akte nach dem Anlegen | Oben steht „in Odoo angelegt (Kontakt …) — jetzt die Kundennummer vergeben“; im Verlauf „In Odoo als Kunde angelegt“. Mit „Kundennummer vergeben“ bekommt er seine echte Nummer | Im Testsystem überspringen. Die Kundennummer kommt aus dem alten CRM und lässt sich nicht zurücknehmen. |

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

## Was dieses Drehbuch nicht abdeckt

- **Versand** von Rechnungen an Kunde und DATEV — gibt es noch nicht.
- **Vergleich mit den echten Odoo-Rechnungen** — folgt, sobald die Odoo-Abos mit Preisen
  übernommen sind.
- **Zahlungseingang und Mahnung** zu eigenen Rechnungen — folgt.
- Kundennummern-Vergabe, Zahlungen aus dem Kontoauszug, Wiki: eigene Kapitel folgen.

Die Abläufe A bis E, F3/F4 und der Rundlauf H laufen in Kurzform auch automatisch bei jedem
Einspielen ins Testsystem mit — siehe `tests/Rausoft.Erp.AblaufTests`. Das Drehbuch prüft
zusätzlich, was nur ein Mensch sieht: ob die Seiten verständlich sind und die PDFs
stimmen.
