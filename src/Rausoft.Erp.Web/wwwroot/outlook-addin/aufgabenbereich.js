// Aufgabenbereich des Outlook-Add-ins „In Kundenakte“.
// Liest die geöffnete Mail über Office.js — kein Zugriff auf das übrige Postfach — und fragt die
// Kundenzentrale, zu welchem Kunden sie gehört. Dafür gehen nur Absender, Empfänger, Betreff und
// die Kennung der Mail an die Kundenzentrale; Text und Anhänge erst, wenn der Mitarbeiter die
// Mail übernimmt oder einen Vertrag ablegt.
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

    // Zählt jede neue Frage an die Kundenzentrale: Kommt eine ältere Antwort später an (andere Mail,
    // anderer Kunde gewählt), wird sie nicht mehr gezeigt.
    let lauf = 0;

    function lesen() {
        const mail = Office.context.mailbox.item;
        lauf++;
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

    // daten.kundeId: Der Mitarbeiter hat den Kunden selbst gewählt — sonst sucht die Kundenzentrale über Adresse und Domäne
    async function zuordnen(daten) {
        const meiner = ++lauf;
        try {
            // Gleiche Adresse wie die Kundenzentrale: Die Windows-Anmeldung des Mitarbeiters geht mit
            const antwort = await fetch("../api/outlook/zuordnung", {
                method: "POST",
                credentials: "include",
                headers: { "Content-Type": "application/json", "X-Requested-With": "Kundenzentrale" },
                body: JSON.stringify(daten),
            });
            if (meiner !== lauf) return;
            if (antwort.status === 401 || antwort.status === 403) {
                zeige("stand", `Die Kundenzentrale hat die Anmeldung nicht angenommen (${antwort.status}). In diesem Outlook geht die Windows-Anmeldung nicht mit.`, "schlecht");
                return;
            }
            if (!antwort.ok) {
                // Bei einer Wahl von Hand nennt die Kundenzentrale den Grund im Klartext (Kunde gibt es nicht mehr)
                zeige("stand", antwort.status === 400 && daten.kundeId
                    ? (await antwort.text()).replace(/^"|"$/g, "")
                    : `Die Kundenzentrale antwortet mit Fehler ${antwort.status}.`, "schlecht");
                return;
            }
            const z = await antwort.json();
            if (meiner !== lauf) return;
            el("ergebnis").hidden = false;
            const klar = z.art === "adresse" || z.art === "domaene" || z.art === "gewaehlt";
            zeige("art", z.art === "gewaehlt" ? "Kunde gewählt" : klar ? "Kunde gefunden" : z.art === "mehrdeutig" ? "Mehrere Kunden möglich" : "Kein Kunde gefunden", klar ? "gut" : "warn");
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
                uebernahmeBlock(k, punkt, (z.kunden || []).length === 1);
                vertragsBlock(k, punkt, z.dokumentarten, (z.kunden || []).length === 1);
                liste.appendChild(punkt);
            });
            kundenWahl(daten, z);
            zeige("wer", `Angemeldet an der Kundenzentrale als ${z.angemeldet}.`);
            zeige("stand", "Outlook hat die Mail gelesen, die Kundenzentrale hat geantwortet.", "gut");
        } catch (e) {
            if (meiner !== lauf) return;
            zeige("stand", `Die Kundenzentrale ist aus diesem Outlook nicht erreichbar (${e && e.message}). Im Firmennetz oder VPN?`, "schlecht");
        }
    }

    // --- Kunden selbst wählen (MP 08.12.2026) ---------------------------------------------
    // Findet die Kundenzentrale über Adresse und Domäne keinen Kunden — oder den falschen —, sucht
    // der Mitarbeiter ihn hier nach Firmenname oder Kundennummer und wählt ihn. Danach steht
    // dasselbe da wie bei einem gefundenen Kunden: übernehmen, Aufgabe, Vertrag ablegen.
    // An die Kundenzentrale geht dafür nur der Suchtext. Alles wird als Text gesetzt, nie als HTML.
    function kundenWahl(daten, z) {
        const platz = el("wahl");
        platz.textContent = "";
        const gefunden = (z.kunden || []).length > 0;
        const block = neu("div", null, "vertrag");
        block.appendChild(neu("div", gefunden ? "Anderen Kunden wählen" : "Kunden selbst wählen", "titel"));

        const feld = neu("input");
        feld.type = "search";
        feld.maxLength = 100;
        feld.placeholder = "Firmenname oder Kundennummer";
        feld.setAttribute("aria-label", "Kunden suchen: Firmenname oder Kundennummer");
        const stand = neu("div", null, "neben");
        const treffer = neu("div", null, "treffer");
        block.appendChild(feld);
        block.appendChild(stand);
        block.appendChild(treffer);

        let wartet = null, frage = 0;
        const suchen = async () => {
            const text = feld.value.trim();
            const meine = ++frage;
            treffer.textContent = "";
            if (text.length < 2) { stand.textContent = text ? "Bitte mindestens zwei Zeichen." : ""; stand.className = "neben"; return; }
            stand.textContent = "Sucht …";
            stand.className = "neben";
            try {
                const antwort = await fetch(`../api/outlook/kunden?suche=${encodeURIComponent(text)}`, {
                    credentials: "include", headers: { "X-Requested-With": "Kundenzentrale" },
                });
                if (meine !== frage) return;
                if (!antwort.ok) throw new Error(`Fehler ${antwort.status}`);
                const e = await antwort.json();
                if (meine !== frage) return;
                const liste = e.treffer || [];
                stand.textContent = !liste.length ? "Kein Kunde mit diesem Namen oder dieser Nummer. Archivierte Kunden werden nicht gezeigt."
                    : e.mehr ? `Die ersten ${liste.length} Treffer — für weitere bitte genauer suchen.` : "";
                liste.forEach((k) => {
                    const knopf = neu("button", `${k.firmenname} (${k.kundennummer})${k.ort ? ` · ${k.ort}` : ""}`);
                    knopf.type = "button";
                    knopf.addEventListener("click", () => {
                        zeige("stand", "Frage die Kundenzentrale …", "neben");
                        zuordnen({ ...daten, kundeId: k.id });
                    });
                    treffer.appendChild(knopf);
                });
            } catch (fehler) {
                if (meine !== frage) return;
                stand.textContent = `Die Suche ging nicht (${(fehler && fehler.message) || fehler}).`;
                stand.className = "schlecht";
            }
        };
        feld.addEventListener("input", () => { clearTimeout(wartet); wartet = setTimeout(suchen, 300); });
        feld.addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); clearTimeout(wartet); suchen(); } });

        // Nach einer Wahl von Hand führt ein Knopf zurück zu dem, was die Kundenzentrale selbst gefunden hat
        if (daten.kundeId) {
            const zurueck = neu("button", "Zurück zur Zuordnung über die Adresse");
            zurueck.type = "button";
            zurueck.addEventListener("click", () => {
                const ohne = { ...daten };
                delete ohne.kundeId;
                zeige("stand", "Frage die Kundenzentrale …", "neben");
                zuordnen(ohne);
            });
            block.appendChild(zurueck);
        }
        platz.appendChild(block);
    }

    // --- Mail in den Verlauf der Kundenakte übernehmen ------------------------------------
    // Text und gewählte Anhänge der geöffneten Mail gehen an die Kundenzentrale, sonst nirgendwohin.
    // Dieselbe Mail landet je Kunde nur einmal in der Akte. Alles wird als Text gesetzt, nie als HTML.

    const MAX_ANHANG = 15 * 1024 * 1024;   // je Datei — wie die Kundenzentrale
    const MAX_GESAMT = 18 * 1024 * 1024;   // alle Anhänge einer Mail zusammen
    const mb = (bytes) => bytes >= 1024 * 1024 ? `${(bytes / 1024 / 1024).toFixed(1).replace(".", ",")} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;

    function uebernahmeBlock(k, punkt, einziger) {
        const mail = Office.context.mailbox.item;
        if (!mail) return;
        const block = neu("div", null, "vertrag");
        block.appendChild(neu("div", "E-Mail in die Kundenakte übernehmen", "titel"));
        punkt.appendChild(block);
        const zurAkte = () => {
            const a = neu("a", "Kundenakte öffnen");
            a.href = `../kunden/${encodeURIComponent(k.id)}`;
            a.target = "_blank";
            a.rel = "noopener";
            return a;
        };
        const kopf = () => ({
            kundeId: k.id,
            absender: adresse(mail.from), absenderName: (mail.from && mail.from.displayName) || "",
            an: (mail.to || []).map(adresse).filter((a) => a).slice(0, 40),
            cc: (mail.cc || []).map(adresse).filter((a) => a).slice(0, 10),
            betreff: mail.subject || "", messageId: mail.internetMessageId || "",
            empfangen: (mail.dateTimeCreated instanceof Date ? mail.dateTimeCreated : new Date()).toISOString(),
        });
        const senden = (daten) => fetch("../api/outlook/uebernehmen", {
            method: "POST",
            credentials: "include",
            headers: { "Content-Type": "application/json", "X-Requested-With": "Kundenzentrale" },
            body: JSON.stringify(daten),
        });
        const grundVon = async (antwort) => antwort.status === 400 ? (await antwort.text()).replace(/^"|"$/g, "")
            : antwort.status === 413 ? "Die Mail ist mit ihren Anhängen zu groß." : `Fehler ${antwort.status}`;

        if (k.schonUebernommen) {
            block.appendChild(neu("div", "✔ Diese Mail steht schon in der Akte.", "gut"));
            block.appendChild(zurAkte());
            // Aufgabe zur Mail — auch nachträglich
            const aufgabe = aufgabenTeil(k, mail, block, true);
            const anlegen = neu("button", "Aufgabe anlegen");
            anlegen.type = "button";
            const info = neu("div", null, "neben");
            block.appendChild(anlegen);
            block.appendChild(info);
            anlegen.addEventListener("click", async () => {
                const fehlt = aufgabe.fehler();
                if (fehlt) { info.textContent = fehlt; info.className = "warn"; return; }
                anlegen.disabled = true;
                try {
                    await aufgabe.anlegen();
                    aufgabe.element.remove();
                    anlegen.remove();
                    info.textContent = `✔ Aufgabe angelegt: ${aufgabe.kurz()}`;
                    info.className = "gut";
                } catch (fehler) {
                    info.textContent = `Aufgabe nicht angelegt: ${(fehler && fehler.message) || fehler}`;
                    info.className = "schlecht";
                    anlegen.disabled = false;
                }
            });
            // Früh übernommene Mails stehen ohne Zeilenumbrüche in der Akte — der Text lässt sich neu einlesen
            const neuLesen = neu("button", "Text der Mail neu einlesen");
            neuLesen.type = "button";
            const stand = neu("div", null, "neben");
            block.appendChild(neuLesen);
            block.appendChild(stand);
            neuLesen.addEventListener("click", async () => {
                neuLesen.disabled = true;
                try {
                    const inhalt = await inhaltLesen(mail);
                    const antwort = await senden({ ...kopf(), ...inhalt, neuEinlesen: true });
                    if (!antwort.ok) throw new Error(await grundVon(antwort));
                    stand.textContent = "✔ Der Text steht jetzt mit Absätzen in der Akte.";
                    stand.className = "gut";
                } catch (fehler) {
                    stand.textContent = `Nicht neu eingelesen: ${(fehler && fehler.message) || fehler}`;
                    stand.className = "schlecht";
                    neuLesen.disabled = false;
                }
            });
            return;
        }

        // Bilder im Text (Signatur-Logos) gehören nicht in die Akte
        const dateien = (mail.attachments || []).filter((a) => !a.isInline);
        const kannAnhaenge = !!(Office.context.requirements && Office.context.requirements.isSetSupported("Mailbox", "1.8"));
        const wahl = [];
        if (dateien.length) {
            block.appendChild(neu("div", kannAnhaenge ? "Anhänge, die mit in die Akte sollen:" : "Dieses Outlook gibt dem Add-in keine Anhänge — übernommen wird nur der Text.", kannAnhaenge ? "neben" : "warn"));
            if (kannAnhaenge) dateien.forEach((a) => {
                const zeile = neu("label", null, "haken");
                const haken = neu("input");
                haken.type = "checkbox";
                const zuGross = (a.size || 0) > MAX_ANHANG;
                haken.checked = !zuGross;
                haken.disabled = zuGross;
                zeile.appendChild(haken);
                zeile.appendChild(document.createTextNode(`${a.name} (${mb(a.size || 0)})${zuGross ? " — zu groß, bleibt in Outlook" : ""}`));
                block.appendChild(zeile);
                wahl.push({ anhang: a, haken });
            });
        }

        // Gleich eine Aufgabe dazu: ein Haken, die Felder stehen dann darunter
        const mitAufgabe = neu("input");
        mitAufgabe.type = "checkbox";
        const aufgabeZeile = neu("label", null, "haken");
        aufgabeZeile.appendChild(mitAufgabe);
        aufgabeZeile.appendChild(document.createTextNode("Gleich eine Aufgabe dazu anlegen"));
        aufgabeZeile.style.marginTop = "8px";
        block.appendChild(aufgabeZeile);
        const aufgabe = aufgabenTeil(k, mail, block, false);
        mitAufgabe.addEventListener("change", () => aufgabe.zeigen(mitAufgabe.checked));

        const knopf = neu("button", einziger ? "In die Akte übernehmen" : "Bei diesem Kunden übernehmen");
        knopf.type = "button";
        const meldung = neu("div", null, "neben");
        block.appendChild(knopf);
        block.appendChild(meldung);
        const warnen = (text, klasse) => { meldung.textContent = text; meldung.className = klasse || "warn"; };

        knopf.addEventListener("click", async () => {
            const gewaehlt = wahl.filter((w) => w.haken.checked).map((w) => w.anhang);
            const summe = gewaehlt.reduce((s, a) => s + (a.size || 0), 0);
            if (summe > MAX_GESAMT) {
                warnen(`Die gewählten Anhänge sind zusammen ${mb(summe)} groß — höchstens ${mb(MAX_GESAMT)}. Bitte einen abwählen und in der Akte von Hand ablegen.`);
                return;
            }
            const aufgabeFehlt = mitAufgabe.checked ? aufgabe.fehler() : null;
            if (aufgabeFehlt) { warnen(aufgabeFehlt); return; }
            knopf.disabled = true;
            wahl.forEach((w) => { w.haken.disabled = true; });
            const wiederFrei = () => { knopf.disabled = false; wahl.forEach((w) => { w.haken.disabled = (w.anhang.size || 0) > MAX_ANHANG; }); };
            try {
                warnen("Text wird gelesen …", "neben");
                const inhalt = await inhaltLesen(mail);
                // Nicht gewählte und nicht lesbare Anhänge nennt der Eintrag beim Namen — sie liegen dann nur in Outlook
                const ausgelassen = kannAnhaenge ? wahl.filter((w) => !w.haken.checked).map((w) => w.anhang.name) : dateien.map((a) => a.name);
                const anhaenge = [];
                for (let i = 0; i < gewaehlt.length; i++) {
                    warnen(`Anhang ${i + 1} von ${gewaehlt.length} wird gelesen …`, "neben");
                    try {
                        anhaenge.push(await dateiLesen(mail, gewaehlt[i]));
                    } catch (fehler) {
                        if (fehler && fehler.andereMail) throw fehler;
                        ausgelassen.push(gewaehlt[i].name);
                    }
                }
                warnen("Wird übernommen …", "neben");
                const antwort = await senden({ ...kopf(), ...inhalt, anhaenge, ausgelassen });
                if (!antwort.ok) {
                    // Die Kundenzentrale nennt den Grund im Klartext (schon in der Akte, Ablage nicht erreichbar …)
                    warnen(`Nicht übernommen: ${await grundVon(antwort)}`, "schlecht");
                    wiederFrei();
                    return;
                }
                const e = await antwort.json();
                // Die Mail ist drin — die Aufgabe ist ein zweiter Schritt, ihr Fehler nimmt die Mail nicht zurück
                let aufgabeText = null, aufgabeKlasse = "gut";
                if (mitAufgabe.checked) {
                    try {
                        await aufgabe.anlegen();
                        aufgabeText = `✔ Aufgabe angelegt: ${aufgabe.kurz()}`;
                    } catch (fehler) {
                        aufgabeText = `Die Aufgabe wurde nicht angelegt (${(fehler && fehler.message) || fehler}) — bitte in der Kundenakte anlegen.`;
                        aufgabeKlasse = "schlecht";
                    }
                }
                block.textContent = "";
                block.appendChild(neu("div", `✔ In die Akte übernommen: ${e.richtung === "Ausgehend" ? "gesendete" : "eingegangene"} Mail`
                    + (e.anhaenge > 0 ? ` mit ${e.anhaenge} ${e.anhaenge === 1 ? "Anhang" : "Anhängen"}.` : ", ohne Anhänge."), "gut"));
                if (ausgelassen.length)
                    block.appendChild(neu("div", `Nicht übernommen, liegt nur in Outlook: ${ausgelassen.join(", ")}`, "neben"));
                if (aufgabeText)
                    block.appendChild(neu("div", aufgabeText, aufgabeKlasse));
                block.appendChild(zurAkte());
            } catch (fehler) {
                warnen(`Nicht übernommen: ${(fehler && fehler.message) || fehler}`, "schlecht");
                wiederFrei();
            }
        });
    }

    // Felder einer Aufgabe zur geöffneten Mail: Titel (Vorgabe: Betreff), Fällig, Zuständig, Beschreibung.
    // Angelegt wird sie über denselben Weg wie in der Kundenakte — Ersteller ist, wer angemeldet ist.
    function aufgabenTeil(k, mail, block, offen) {
        const teil = neu("div");
        teil.hidden = !offen;
        block.appendChild(teil);
        const feld = (name, eingabe) => { const l = neu("label", name); l.appendChild(eingabe); teil.appendChild(l); return l; };
        const iso = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;

        const titel = neu("input");
        titel.type = "text";
        titel.maxLength = 300;
        titel.value = (mail.subject || "").replace(/^\s*((AW|RE|WG|FW|FWD|SV|TR)\s*:\s*)+/i, "").trim().slice(0, 300);
        const faellig = neu("input");
        faellig.type = "date";
        const inEinerWoche = new Date();
        inEinerWoche.setDate(inEinerWoche.getDate() + 7);
        faellig.value = iso(inEinerWoche);
        const zustaendig = neu("select");
        const beschreibung = neu("textarea");
        beschreibung.rows = 2;
        beschreibung.maxLength = 3000;
        beschreibung.placeholder = "optional — was genau zu tun ist";
        feld("Aufgabe", titel);
        feld("Fällig", faellig);
        feld("Zuständig", zustaendig);
        feld("Beschreibung", beschreibung);
        const ladeStand = neu("div", null, "neben");
        teil.appendChild(ladeStand);

        let geladen = false;
        async function laden() {
            if (geladen) return;
            geladen = true;
            ladeStand.textContent = "Kollegen werden geladen …";
            try {
                const antwort = await fetch(`../api/kunden/${encodeURIComponent(k.id)}/erfassung`, {
                    credentials: "include", headers: { "X-Requested-With": "Kundenzentrale" },
                });
                if (!antwort.ok) throw new Error(`Fehler ${antwort.status}`);
                const a = await antwort.json();
                const wahl = (wert, text) => { const o = neu("option", text); o.value = wert; zustaendig.appendChild(o); };
                (a.mitarbeiter || []).forEach((m) => wahl(`m:${m.id}`, m.zusatz ? `${m.name} (${m.zusatz})` : m.name));
                (a.bereiche || []).forEach((b) => wahl(`b:${b.id}`, `Pool ${b.name}`));
                if (a.ichId) zustaendig.value = `m:${a.ichId}`;
                ladeStand.textContent = "";
            } catch (fehler) {
                geladen = false;
                ladeStand.textContent = `Die Kollegen ließen sich nicht laden (${(fehler && fehler.message) || fehler}).`;
                ladeStand.className = "schlecht";
            }
        }
        if (offen) laden();

        const name = () => (zustaendig.selectedOptions[0] && zustaendig.selectedOptions[0].textContent) || "";
        return {
            element: teil,
            zeigen: (an) => { teil.hidden = !an; if (an) laden(); },
            fehler: () => !titel.value.trim() ? "Bitte einen Titel für die Aufgabe angeben."
                : !/^[mb]:\d+$/.test(zustaendig.value) ? "Bitte wählen, wer für die Aufgabe zuständig ist."
                : null,
            kurz: () => `„${titel.value.trim()}“ für ${name()}${faellig.value ? `, fällig ${faellig.value.split("-").reverse().join(".")}` : ""}`,
            anlegen: async () => {
                const id = Number(zustaendig.value.slice(2));
                const wann = mail.dateTimeCreated instanceof Date ? mail.dateTimeCreated : new Date();
                // Woher die Aufgabe kommt, steht immer dabei — die Mail selbst steht im Verlauf der Akte
                const herkunft = `Aus der E-Mail „${mail.subject || "(ohne Betreff)"}“ von ${(mail.from && (mail.from.displayName || adresse(mail.from))) || "unbekannt"} vom ${wann.toLocaleDateString("de-DE")}.`;
                const antwort = await fetch(`../api/kunden/${encodeURIComponent(k.id)}/aufgaben`, {
                    method: "POST",
                    credentials: "include",
                    headers: { "Content-Type": "application/json", "X-Requested-With": "Kundenzentrale" },
                    body: JSON.stringify({
                        titel: titel.value.trim(), art: "To-do", faellig: faellig.value || null,
                        zustaendigId: zustaendig.value.startsWith("m:") ? id : null,
                        zustaendigBereichId: zustaendig.value.startsWith("b:") ? id : null,
                        vorgang: null,
                        beschreibung: (beschreibung.value.trim() ? `${beschreibung.value.trim()}\n\n` : "") + herkunft,
                    }),
                });
                if (!antwort.ok)
                    throw new Error(antwort.status === 400 ? (await antwort.text()).replace(/^"|"$/g, "") : `Fehler ${antwort.status}`);
            },
        };
    }

    // Text der Mail: als HTML (daraus macht die Kundenzentrale Absätze und Zeilen) und als reiner
    // Text für den Fall, dass Outlook kein HTML herausgibt. Outlooks reiner Text allein hängt je
    // nach Fassung alles in eine Zeile.
    async function inhaltLesen(mail) {
        const text = await textLesen(mail);
        let html = null;
        try { html = await textLesen(mail, Office.CoercionType.Html); } catch (fehler) { if (fehler && fehler.andereMail) throw fehler; }
        return { text, html: html && html.length <= 1500000 ? html : null };
    }

    function andereMail(mail) {
        // Angehefteter Aufgabenbereich: Wurde inzwischen eine andere Mail gewählt, gehört nichts mehr dazu
        const jetzt = Office.context.mailbox.item;
        if (jetzt && jetzt.itemId === mail.itemId) return null;
        const fehler = new Error("Es ist inzwischen eine andere Mail geöffnet.");
        fehler.andereMail = true;
        return fehler;
    }

    function textLesen(mail, art) {
        return new Promise((fertig, fehler) => {
            const anders = andereMail(mail);
            if (anders) { fehler(anders); return; }
            mail.body.getAsync(art || Office.CoercionType.Text, (r) => {
                if (r.status !== Office.AsyncResultStatus.Succeeded) { fehler(new Error(`Outlook gibt den Text nicht heraus (${r.error && r.error.message}).`)); return; }
                fertig(r.value || "");
            });
        });
    }

    // Datei als Base64; eine angehängte Mail kommt von Outlook als Text und wird zur .eml-Datei
    function dateiLesen(mail, anhang) {
        return new Promise((fertig, fehler) => {
            const anders = andereMail(mail);
            if (anders) { fehler(anders); return; }
            mail.getAttachmentContentAsync(anhang.id, (r) => {
                if (r.status !== Office.AsyncResultStatus.Succeeded) { fehler(new Error(`Outlook gibt den Anhang nicht heraus (${r.error && r.error.message}).`)); return; }
                const formate = Office.MailboxEnums.AttachmentContentFormat;
                if (r.value.format === formate.Base64) { fertig({ dateiname: anhang.name, inhaltBase64: r.value.content }); return; }
                if (r.value.format === formate.Eml) {
                    const bytes = new TextEncoder().encode(r.value.content);
                    let roh = "";
                    for (let i = 0; i < bytes.length; i += 0x8000) roh += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
                    fertig({ dateiname: /\.eml$/i.test(anhang.name || "") ? anhang.name : `${anhang.name || "Mail"}.eml`, inhaltBase64: btoa(roh) });
                    return;
                }
                fehler(new Error("Der Anhang ist keine Datei."));
            });
        });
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
