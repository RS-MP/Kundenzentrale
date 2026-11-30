// Aufgabenbereich des Outlook-Add-ins „In Kundenakte“ (Durchstich).
// Liest die geöffnete Mail über Office.js — kein Zugriff auf das übrige Postfach — und fragt die
// Kundenzentrale, zu welchem Kunden sie gehört. An die Kundenzentrale gehen nur Absender,
// Empfänger, Betreff und die Kennung der Mail; der Text bleibt im Durchstich in Outlook.
(function () {
    const el = (id) => document.getElementById(id);
    const zeige = (id, text, klasse) => { const e = el(id); e.textContent = text; if (klasse !== undefined) e.className = klasse; };
    const adresse = (a) => (a && a.emailAddress) || "";

    Office.onReady((info) => {
        if (info.host !== Office.HostType.Outlook) {
            zeige("stand", "Diese Seite ist der Aufgabenbereich des Outlook-Add-ins. Außerhalb von Outlook gibt es hier nichts zu sehen.", "warn");
            return;
        }
        lesen();
        // Angehefteter Aufgabenbereich: beim Wechsel der Mail neu lesen
        try { Office.context.mailbox.addHandlerAsync(Office.EventType.ItemChanged, lesen); } catch { /* ältere Outlook-Fassungen */ }
    });

    function lesen() {
        const mail = Office.context.mailbox.item;
        el("ergebnis").hidden = true;
        if (!mail) {
            el("mail").hidden = true;
            zeige("stand", "Keine E-Mail ausgewählt.", "neben");
            return;
        }
        const empfaenger = [].concat(mail.to || [], mail.cc || []).map(adresse).filter((a) => a);
        const anhaenge = (mail.attachments || []).filter((a) => !a.isInline).map((a) => a.name);
        el("mail").hidden = false;
        zeige("von", mail.from ? `${mail.from.displayName || ""} <${adresse(mail.from)}>` : "—");
        zeige("an", empfaenger.join(", ") || "—");
        zeige("betreff", mail.subject || "(ohne Betreff)");
        zeige("anhaenge", anhaenge.length ? `${anhaenge.length}: ${anhaenge.join(", ")}` : "keine");
        zeige("kennung", mail.internetMessageId || "—");
        zeige("text", "wird gelesen …");
        mail.body.getAsync(Office.CoercionType.Text, (r) => {
            zeige("text", r.status === Office.AsyncResultStatus.Succeeded
                ? `${r.value.trim().length} Zeichen lesbar`
                : `nicht lesbar (${r.error && r.error.message})`);
        });
        zeige("stand", "Outlook hat die E-Mail gelesen. Frage die Kundenzentrale …", "neben");
        zuordnen({ absender: adresse(mail.from), empfaenger: empfaenger.slice(0, 50), betreff: mail.subject || "", messageId: mail.internetMessageId || "" });
    }

    async function zuordnen(daten) {
        try {
            // Gleiche Adresse wie die Kundenzentrale: Die Windows-Anmeldung des Mitarbeiters geht mit
            const antwort = await fetch("../api/outlook/zuordnung", {
                method: "POST",
                credentials: "include",
                headers: { "Content-Type": "application/json", "X-Requested-With": "Kundenzentrale" },
                body: JSON.stringify(daten),
            });
            if (antwort.status === 401 || antwort.status === 403) {
                zeige("stand", `Die Kundenzentrale hat die Anmeldung nicht angenommen (${antwort.status}). In diesem Outlook geht die Windows-Anmeldung nicht mit.`, "schlecht");
                return;
            }
            if (!antwort.ok) {
                zeige("stand", `Die Kundenzentrale antwortet mit Fehler ${antwort.status}.`, "schlecht");
                return;
            }
            const z = await antwort.json();
            el("ergebnis").hidden = false;
            const klar = z.art === "adresse" || z.art === "domaene";
            zeige("art", klar ? "Kunde gefunden" : z.art === "mehrdeutig" ? "Mehrere Kunden möglich" : "Kein Kunde gefunden", klar ? "gut" : "warn");
            zeige("hinweis", z.hinweis);
            const liste = el("kunden");
            liste.textContent = "";
            (z.kunden || []).forEach((k) => {
                const punkt = document.createElement("li");
                const verweis = document.createElement("a");
                verweis.href = `../kunden/${encodeURIComponent(k.id)}`;
                verweis.target = "_blank";
                verweis.rel = "noopener";
                verweis.textContent = `${k.firmenname} (${k.kundennummer})`;
                punkt.appendChild(verweis);
                if (k.ansprechpartner) punkt.appendChild(document.createTextNode(` · ${k.ansprechpartner}`));
                // Achtung-Hinweise am Kunden — nur als Text, nie als HTML
                (k.hinweise || []).forEach((h) => {
                    const band = document.createElement("div");
                    // Automatische Sperren (unterschriebener Vertrag fehlt) bringen ihr Schloss schon mit
                    const sperre = h.startsWith("🔒");
                    band.className = sperre ? "achtung sperre" : "achtung";
                    band.textContent = sperre ? h : `⚠ ${h}`;
                    punkt.appendChild(band);
                });
                vertragsBlock(k, punkt, z.dokumentarten, (z.kunden || []).length === 1);
                liste.appendChild(punkt);
            });
            zeige("wer", `Angemeldet an der Kundenzentrale als ${z.angemeldet}.`);
            zeige("stand", "Durchstich erfolgreich: Outlook liest die Mail, die Kundenzentrale antwortet.", "gut");
        } catch (e) {
            zeige("stand", `Die Kundenzentrale ist aus diesem Outlook nicht erreichbar (${e && e.message}). Im Firmennetz oder VPN?`, "schlecht");
        }
    }

    // --- Unterschriebenen Vertrag aus dem Anhang ablegen ---------------------------------
    // Kommt der Vertrag unterschrieben per Mail zurück, legt der Mitarbeiter den PDF-Anhang von
    // hier aus am Vertrag ab. Gelesen wird nur der gewählte Anhang der geöffneten Mail (Office.js);
    // er geht an die Kundenzentrale, sonst nirgendwohin. Alles wird als Text gesetzt, nie als HTML.

    const neu = (art, text, klasse) => { const e = document.createElement(art); if (text) e.textContent = text; if (klasse) e.className = klasse; return e; };

    function pdfAnhaenge(mail) {
        return (mail.attachments || []).filter((a) => !a.isInline && /\.pdf$/i.test(a.name || ""));
    }

    // Drei Ziele: ein Vertrag, auf dessen Unterschrift gewartet wird (der Entwurf kam aus der
    // Kundenzentrale) — oder, für Verträge von vor der Kundenzentrale, ein neues Dokument in einer
    // vorhandenen Vertragsakte des Kunden bzw. eine neue Vertragsakte.
    function vertragsBlock(k, punkt, arten, einziger) {
        const mail = Office.context.mailbox.item;
        if (!mail) return;
        const offene = k.vertraege || [];
        const akten = k.akten || [];
        const pdfs = pdfAnhaenge(mail);
        // Ohne PDF gibt es nichts abzulegen; erwähnt wird das nur, wenn auf einen Vertrag gewartet wird
        if (!pdfs.length && !offene.length) return;

        const block = neu("div", null, "vertrag");
        block.appendChild(neu("div", "Unterschriebenen Vertrag ablegen", "titel"));
        punkt.appendChild(block);
        if (!pdfs.length) {
            block.appendChild(neu("div", "Bei diesem Kunden fehlt noch ein unterschriebener Vertrag. Diese Mail hat keinen PDF-Anhang.", "neben"));
            return;
        }
        if (!Office.context.requirements || !Office.context.requirements.isSetSupported("Mailbox", "1.8")) {
            block.appendChild(neu("div", "Dieses Outlook gibt dem Add-in keine Anhänge. Bitte den Anhang speichern und in der Vertragsakte ablegen.", "warn"));
            return;
        }
        // Kommen mehrere Kunden in Frage, steht das Formular nur dort gleich offen, wo auf einen Vertrag gewartet wird
        if (!einziger && !offene.length) {
            const oeffnen = neu("button", "Bei diesem Kunden ablegen …");
            oeffnen.type = "button";
            oeffnen.addEventListener("click", () => { oeffnen.remove(); formular(); });
            block.appendChild(oeffnen);
            return;
        }
        formular();

        function formular() {
        const wahlAnhang = neu("select");
        pdfs.forEach((a, i) => { const o = neu("option", a.name); o.value = String(i); wahlAnhang.appendChild(o); });
        const wahlVertrag = neu("select");
        const gruppe = (titel) => { const g = document.createElement("optgroup"); g.label = titel; wahlVertrag.appendChild(g); return g; };
        const wahl = (wohin, wert, text) => { const o = neu("option", text); o.value = wert; wohin.appendChild(o); };
        if (offene.length) {
            const g = gruppe("Unterschrift fehlt noch");
            offene.forEach((v) => wahl(g, `b:${v.bestandteilId}`, `${v.vertragsnummer} · ${v.titel}${v.wartet ? " — Vorgang wartet darauf" : ""}`));
        }
        const alt = gruppe("Vertrag von vor der Kundenzentrale");
        akten.forEach((a) => wahl(alt, `a:${a.vertragId}`,
            `Neues Dokument in ${a.vertragsnummer}${a.bezeichnung ? ` · ${a.bezeichnung}` : ""} (${a.status})`));
        wahl(alt, "neu", "Neue Vertragsakte anlegen");
        // Vorgabe: der Vertrag, auf den gewartet wird — sonst die laufende Akte des Kunden — sonst eine neue
        wahlVertrag.value = offene.length ? `b:${offene[0].bestandteilId}` : akten.length ? `a:${akten[0].vertragId}` : "neu";

        // Nur für ein neues Dokument: Was ist es, und wie soll es in der Akte heißen?
        const wahlArt = neu("select");
        wahl(wahlArt, "", "— bitte wählen —");
        (arten || []).forEach((a) => wahl(wahlArt, a, a));
        const titel = neu("input");
        titel.type = "text";
        titel.maxLength = 200;
        titel.placeholder = "z. B. Software-Mietvertrag";
        let titelVonHand = false;
        titel.addEventListener("input", () => { titelVonHand = titel.value.trim() !== ""; });
        // Solange niemand einen Titel getippt hat, heißt das Dokument wie seine Art
        wahlArt.addEventListener("change", () => { if (!titelVonHand) titel.value = wahlArt.value; });

        const tag = neu("input");
        tag.type = "date";
        const empfangen = mail.dateTimeCreated instanceof Date ? mail.dateTimeCreated : new Date();
        const iso = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
        tag.value = iso(empfangen);
        tag.max = iso(new Date());

        const feld = (name, eingabe) => { const l = neu("label", name); l.appendChild(eingabe); block.appendChild(l); return l; };
        feld("Anhang", wahlAnhang);
        feld("Vertrag", wahlVertrag);
        const feldArt = feld("Dokumentart", wahlArt);
        const feldTitel = feld("Titel in der Vertragsakte", titel);
        feld("Unterzeichnet am", tag);
        const neuesDokument = () => !wahlVertrag.value.startsWith("b:");
        const felderZeigen = () => { feldArt.hidden = feldTitel.hidden = !neuesDokument(); };
        felderZeigen();

        const knopf = neu("button", "Als unterschrieben ablegen");
        knopf.type = "button";
        const meldung = neu("div", null, "neben");
        block.appendChild(knopf);
        block.appendChild(meldung);

        let bestaetigt = false;
        const zurueck = () => { bestaetigt = false; knopf.textContent = "Als unterschrieben ablegen"; };
        [wahlAnhang, wahlVertrag, wahlArt, titel, tag].forEach((e) => e.addEventListener("change", zurueck));
        titel.addEventListener("input", zurueck);
        wahlVertrag.addEventListener("change", () => { felderZeigen(); meldung.textContent = ""; });

        knopf.addEventListener("click", async () => {
            const anhang = pdfs[Number(wahlAnhang.value)];
            const ziel = wahlVertrag.value;
            const vertrag = offene.find((v) => `b:${v.bestandteilId}` === ziel);
            const akte = akten.find((a) => `a:${a.vertragId}` === ziel);
            const warnen = (text) => { meldung.textContent = text; meldung.className = "warn"; };
            if (!anhang || !tag.value || !(vertrag || akte || ziel === "neu")) { warnen("Bitte Anhang, Vertrag und Tag wählen."); return; }
            const name = titel.value.trim();
            if (neuesDokument() && !wahlArt.value) { warnen("Bitte die Dokumentart wählen."); return; }
            if (neuesDokument() && !name) { warnen("Bitte einen Titel für das Dokument angeben."); return; }
            // Zwei Klicks: Mit dem Ablegen gilt der Vertrag als unterschrieben — das gibt wartende Schritte frei
            if (!bestaetigt) {
                bestaetigt = true;
                knopf.textContent = "Wirklich ablegen?";
                const frei = "Damit wird freigegeben, was im Vorgang auf diese Unterschrift wartet.";
                warnen(vertrag
                    ? `„${anhang.name}“ wird als unterschriebene Fassung von ${vertrag.vertragsnummer} abgelegt. ${vertrag.wartet ? frei : "Der Vertrag gilt damit als unterschrieben."}`
                    : akte
                        ? `„${anhang.name}“ wird als unterschriebener Vertrag „${name}“ (${wahlArt.value}) in der Vertragsakte ${akte.vertragsnummer} abgelegt.${akte.wartet ? ` ${frei}` : ""}`
                        : `Für ${k.firmenname} wird eine neue Vertragsakte angelegt (Status „Aktiv“) und „${anhang.name}“ darin als unterschriebener Vertrag „${name}“ (${wahlArt.value}) abgelegt.`);
                return;
            }
            knopf.disabled = true;
            meldung.textContent = "Anhang wird gelesen …";
            meldung.className = "neben";
            try {
                const inhalt = await anhangLesen(mail, anhang);
                meldung.textContent = "Wird abgelegt …";
                const antwort = await fetch("../api/outlook/vertrag-ablegen", {
                    method: "POST",
                    credentials: "include",
                    headers: { "Content-Type": "application/json", "X-Requested-With": "Kundenzentrale" },
                    body: JSON.stringify({
                        kundeId: k.id, unterzeichnetAm: tag.value,
                        // Genau ein Ziel: Bestandteil — oder neues Dokument in einer Akte — oder neue Akte
                        bestandteilId: vertrag ? vertrag.bestandteilId : null,
                        vertragId: akte ? akte.vertragId : null,
                        neueAkte: !vertrag && !akte,
                        typ: neuesDokument() ? wahlArt.value : null,
                        titel: neuesDokument() ? name : null,
                        dateiname: anhang.name, inhaltBase64: inhalt,
                        absender: adresse(mail.from), betreff: mail.subject || "", empfangen: empfangen.toISOString(),
                    }),
                });
                if (!antwort.ok) {
                    // Die Kundenzentrale nennt den Grund im Klartext (kein PDF, schon abgelegt, unveränderte Fassung …)
                    const grund = antwort.status === 400 ? (await antwort.text()).replace(/^"|"$/g, "") : `Fehler ${antwort.status}`;
                    meldung.textContent = `Nicht abgelegt: ${grund}`;
                    meldung.className = "schlecht";
                    knopf.disabled = false;
                    zurueck();
                    return;
                }
                const e = await antwort.json();
                block.textContent = "";
                block.appendChild(neu("div", vertrag
                    ? `✔ Abgelegt: ${e.dateiname} als Version ${e.version} an ${e.vertragsnummer}.`
                    : e.akteNeu
                        ? `✔ Neue Vertragsakte ${e.vertragsnummer} angelegt und ${e.dateiname} als „${e.titel}“ abgelegt.`
                        : `✔ Abgelegt: ${e.dateiname} als „${e.titel}“ in der Vertragsakte ${e.vertragsnummer}.`, "gut"));
                if (e.akteNeu)
                    block.appendChild(neu("div", "Laufzeit und Kündigungsfrist kennt die Mail nicht — bitte in der Vertragsakte nachtragen.", "neben"));
                if (e.schritteErledigt > 0)
                    block.appendChild(neu("div", "Der wartende Schritt im Vorgang ist damit erledigt, der nächste ist freigegeben.", "neben"));
                (e.nochGesperrt || []).forEach((s) => block.appendChild(neu("div", `🔒 ${s}`, "achtung sperre")));
                const zurAkte = neu("a", "Vertragsakte öffnen");
                zurAkte.href = `../vertraege/${encodeURIComponent(e.vertragId)}`;
                zurAkte.target = "_blank";
                zurAkte.rel = "noopener";
                block.appendChild(zurAkte);
                // Das rote Band von oben stimmt nicht mehr — die Zuordnung neu lesen lohnt nicht, der Block sagt, was gilt
                punkt.querySelectorAll(".achtung.sperre").forEach((b) => { if (!block.contains(b)) b.remove(); });
            } catch (fehler) {
                meldung.textContent = `Nicht abgelegt: ${(fehler && fehler.message) || fehler}`;
                meldung.className = "schlecht";
                knopf.disabled = false;
                zurueck();
            }
        });
        }
    }

    function anhangLesen(mail, anhang) {
        return new Promise((fertig, fehler) => {
            // Angehefteter Aufgabenbereich: Wurde inzwischen eine andere Mail gewählt, gehört der Anhang nicht mehr dazu
            const jetzt = Office.context.mailbox.item;
            if (!jetzt || jetzt.itemId !== mail.itemId) { fehler(new Error("Es ist inzwischen eine andere Mail geöffnet.")); return; }
            mail.getAttachmentContentAsync(anhang.id, (r) => {
                if (r.status !== Office.AsyncResultStatus.Succeeded) { fehler(new Error(`Outlook gibt den Anhang nicht heraus (${r.error && r.error.message}).`)); return; }
                if (r.value.format !== Office.MailboxEnums.AttachmentContentFormat.Base64) { fehler(new Error("Der Anhang ist keine Datei.")); return; }
                fertig(r.value.content);
            });
        });
    }
})();
