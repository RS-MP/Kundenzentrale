// Ticketsystem: Antwortfeld und Anzeige der Mails.
//
// Beides sind Rahmen (iframe) mit sandbox="allow-same-origin" und OHNE allow-scripts: Im Rahmen
// läuft nie ein Skript, auch keines aus einer Mail oder einem Textbaustein. Die Seite darf aber
// hineinsehen — um den geschriebenen Text zu lesen und um den Rahmen so hoch zu machen wie
// seinen Inhalt. Fremdes HTML wird nie in die Seite selbst eingehängt.
window.ticketEditor = {
    // Der formatierte Text aus dem Antwortfeld
    lesen: (rahmen) => rahmen?.contentDocument?.body?.innerHTML ?? "",

    // Schreibmarke ins Antwortfeld setzen
    fokus: (rahmen) => rahmen?.contentDocument?.body?.focus(),

    // Formatieren aus der Leiste über dem Feld (fett, kursiv, Liste, Formatierung entfernen): wirkt auf
    // das, was im Feld markiert ist. Der Befehl kommt von der Seite — im Rahmen selbst läuft weiterhin nichts.
    befehl: (rahmen, name) => {
        const dokument = rahmen?.contentDocument;
        if (!dokument) return;
        try { dokument.execCommand(name, false, null); } catch { /* vom Browser nicht unterstützt */ }
        dokument.body?.focus();
    },

    // Text an der Schreibmarke einsetzen (z. B. einen Platzhalter in eine Vorlage)
    einfuegen: (rahmen, text) => {
        const dokument = rahmen?.contentDocument;
        if (!dokument) return;
        dokument.body?.focus();
        try { dokument.execCommand("insertText", false, text); } catch { /* vom Browser nicht unterstützt */ }
    },

    // Ein Bild aus einer Mail groß über der Seite zeigen, mit „Herunterladen“ (z. B. um es in der
    // Windows-Fotoanzeige zu vergrößern). Die Adresse ist immer eine data:-Adresse eines Pixelbilds.
    gross: (adresse) => {
        if (typeof adresse !== "string" || !adresse.startsWith("data:image/")) return;
        document.querySelector(".ticket-bild-gross")?.remove();
        const flaeche = document.createElement("div");
        flaeche.className = "ticket-bild-gross";
        flaeche.setAttribute("role", "dialog");
        flaeche.setAttribute("aria-label", "Bild aus der Mail");
        const bild = document.createElement("img");
        bild.src = adresse;
        bild.alt = "Bild aus der Mail";
        const zeile = document.createElement("div");
        const laden = document.createElement("a");
        laden.className = "knopf sekundaer";
        laden.textContent = "Herunterladen";
        laden.href = adresse;
        const endung = (adresse.match(/^data:image\/([a-z]+)/) || [])[1] || "png";
        laden.download = "bild-aus-ticket." + (endung === "jpeg" ? "jpg" : endung);
        const zu = document.createElement("button");
        zu.className = "knopf";
        zu.textContent = "Schließen";
        const schliessen = () => { flaeche.remove(); document.removeEventListener("keydown", taste); };
        const taste = (e) => { if (e.key === "Escape") schliessen(); };
        zu.addEventListener("click", schliessen);
        flaeche.addEventListener("click", (e) => { if (e.target === flaeche) schliessen(); });
        document.addEventListener("keydown", taste);
        zeile.append(laden, zu);
        flaeche.append(bild, zeile);
        document.body.append(flaeche);
        zu.focus();
    },

    // Jede angezeigte Mail so hoch wie ihr Inhalt (begrenzt — lange Mails rollen im Rahmen)
    hoehen: () => {
        for (const rahmen of document.querySelectorAll("iframe.ticket-mail")) {
            const setzen = () => {
                try {
                    const dokument = rahmen.contentDocument;
                    const inhalt = dokument?.body;
                    if (!inhalt || dokument.readyState === "loading") return;
                    // Gemessen wird der Inhalt selbst, nicht das Dokument: Dessen Höhe ist nie kleiner als der
                    // Rahmen, ein kurzer Text bliebe sonst in einem zu hohen Rahmen. Der Rahmen wird dafür nicht
                    // erst klein gemacht — das ließ bei jeder Änderung am Ticket alle Mails kurz zusammenfallen
                    // und die Seite springen (MP 09.12.2026).
                    const stil = dokument.defaultView.getComputedStyle(inhalt);
                    const rand = (parseFloat(stil.marginTop) || 0) + (parseFloat(stil.marginBottom) || 0);
                    const hoehe = Math.ceil(Math.max(inhalt.offsetHeight, inhalt.scrollHeight) + rand) + 6;
                    // Volle Höhe: Im Ticket wird die Seite gerollt, nicht die einzelne Mail
                    const ziel = Math.min(Math.max(hoehe, 48), 8000) + "px";
                    if (rahmen.style.height !== ziel) rahmen.style.height = ziel;
                    // Lädt ein Bild nach oder ändert sich die Breite, stimmt die Höhe wieder
                    if (!rahmen.dataset.beobachtet && window.ResizeObserver) {
                        rahmen.dataset.beobachtet = "1";
                        new ResizeObserver(setzen).observe(inhalt);
                    }
                    // Eingebettete Bilder (Bildschirmfotos) lassen sich groß öffnen. Der Klick wird von der
                    // Seite aus behandelt — im Rahmen selbst läuft weiterhin kein Skript.
                    for (const bild of dokument.images) {
                        if (bild.dataset.gross || !bild.src.startsWith("data:image/")) continue;
                        bild.dataset.gross = "1";
                        bild.style.cursor = "zoom-in";
                        bild.title = "Bild groß ansehen";
                        bild.addEventListener("click", () => window.ticketEditor.gross(bild.src));
                    }
                } catch { /* Rahmen noch nicht bereit */ }
            };
            if (!rahmen.dataset.hoehe) {
                rahmen.dataset.hoehe = "1";
                // Neuer Inhalt im selben Rahmen: neu beobachten und messen
                rahmen.addEventListener("load", () => { delete rahmen.dataset.beobachtet; setzen(); });
            }
            setzen();
        }
    },
};

// Fenster „Antworten“ im Ticket (MP 10.12.2026): als Fenster über der Seite, das sich am Kopf verschieben
// und an der Ecke in der Größe ändern lässt, oder rechts angedockt neben dem Verlauf (breite Monitore).
// Anordnung, Platz und Größe merkt sich der Browser — sie gehören zum Bildschirm, nicht zur Person:
// Wer im Büro breit und unterwegs am Notebook arbeitet, braucht an beiden Orten etwas anderes.
// Gemerkt werden nur Zahlen und ein Schalter, nie Inhalte.
window.ticketFenster = (() => {
    const SCHLUESSEL = "kz.ticketAntwort";
    // Darunter ist kein Platz für zwei Spalten: Das Fenster steht dann immer über der Seite (wie in app.css)
    const breit = window.matchMedia("(min-width: 1600px)");
    const zahl = (w) => typeof w === "number" && isFinite(w);
    const lesen = () => {
        try { return JSON.parse(localStorage.getItem(SCHLUESSEL)) || {}; } catch { return {}; }
    };
    const schreiben = (stand) => {
        try { localStorage.setItem(SCHLUESSEL, JSON.stringify(stand)); } catch { /* Speicher gesperrt: gilt dann nur bis zum Neuladen */ }
    };
    const schicht = () => document.querySelector(".ticket-antwort-schicht");
    const fest = (s) => s.classList.contains("angedockt") && breit.matches;

    // Platz und Größe setzen — immer ganz im sichtbaren Bereich, auch nach einem Wechsel des Monitors
    const setzen = (f, p) => {
        const bw = window.innerWidth, bh = window.innerHeight;
        const w = Math.min(Math.max(p.w, 420), bw - 16), h = Math.min(Math.max(p.h, 360), bh - 16);
        const x = Math.max(8, Math.min(p.x, bw - w - 8)), y = Math.max(8, Math.min(p.y, bh - h - 8));
        f.style.position = "fixed";
        f.style.left = Math.round(x) + "px";
        f.style.top = Math.round(y) + "px";
        f.style.width = Math.round(w) + "px";
        f.style.height = Math.round(h) + "px";
    };

    const einpassen = () => {
        const s = schicht();
        const f = s?.querySelector(".fenster");
        if (!f || !s.classList.contains("offen") || fest(s)) return;
        const r = f.getBoundingClientRect();
        if (!r.width) return;
        if (f.dataset.platziert) {
            setzen(f, { x: r.left, y: r.top, w: r.width, h: r.height });
            return;
        }
        const g = lesen();
        setzen(f, {
            x: zahl(g.x) ? g.x : r.left, y: zahl(g.y) ? g.y : r.top,
            w: zahl(g.w) ? g.w : r.width, h: zahl(g.h) ? g.h : r.height,
        });
        f.dataset.platziert = "1";
    };

    const zuruecksetzen = (f) => {
        schreiben({ angedockt: !!lesen().angedockt });
        for (const name of ["position", "left", "top", "width", "height"]) f.style.removeProperty(name);
        delete f.dataset.platziert;
        einpassen();
    };

    const einrichten = (f) => {
        if (f.dataset.ziehbar) return;
        f.dataset.ziehbar = "1";
        const kopf = f.querySelector(".fenster-kopf");
        if (!kopf) return;
        kopf.addEventListener("pointerdown", (e) => {
            const s = f.closest(".ticket-antwort-schicht");
            if (e.button !== 0 || !s || fest(s) || e.target.closest("button, a, input, select")) return;
            const r = f.getBoundingClientRect();
            const dx = e.clientX - r.left, dy = e.clientY - r.top;
            // Der Zeiger bleibt am Kopf, auch wenn er über das Antwortfeld (einen Rahmen) fährt
            kopf.setPointerCapture(e.pointerId);
            const bewegen = (ev) => setzen(f, { x: ev.clientX - dx, y: ev.clientY - dy, w: r.width, h: r.height });
            const ende = () => {
                kopf.removeEventListener("pointermove", bewegen);
                kopf.removeEventListener("pointerup", ende);
                kopf.removeEventListener("pointercancel", ende);
                const n = f.getBoundingClientRect();
                schreiben({ ...lesen(), x: Math.round(n.left), y: Math.round(n.top) });
            };
            kopf.addEventListener("pointermove", bewegen);
            kopf.addEventListener("pointerup", ende);
            kopf.addEventListener("pointercancel", ende);
            e.preventDefault();
        });
        // Doppelklick auf den Kopf: zurück in die Mitte, in der üblichen Größe
        kopf.addEventListener("dblclick", (e) => {
            const s = f.closest(".ticket-antwort-schicht");
            if (!s || fest(s) || e.target.closest("button, a, input, select")) return;
            zuruecksetzen(f);
        });
        // Größe an der Ecke geändert: merken
        if (window.ResizeObserver) {
            let warten = 0;
            new ResizeObserver(() => {
                clearTimeout(warten);
                warten = setTimeout(() => {
                    const s = f.closest(".ticket-antwort-schicht");
                    const r = f.getBoundingClientRect();
                    if (!s || !f.dataset.platziert || fest(s) || !s.classList.contains("offen") || !r.width) return;
                    schreiben({ ...lesen(), w: Math.round(r.width), h: Math.round(r.height) });
                }, 300);
            }).observe(f);
        }
    };

    window.addEventListener("resize", einpassen);
    breit.addEventListener("change", einpassen);

    // Merkt am Antwortfeld, dass getippt wurde — damit die Seite vor dem Verlassen fragen kann
    const horchen = (rahmen) => {
        if (!rahmen || rahmen.dataset.horcht) return;
        rahmen.dataset.horcht = "1";
        const an = () => {
            try { rahmen.contentDocument?.addEventListener("input", () => { rahmen.dataset.geaendert = "1"; }); } catch { /* Rahmen noch nicht bereit */ }
        };
        rahmen.addEventListener("load", an);
        if (rahmen.contentDocument?.readyState === "complete") an();
    };

    return {
        // Nach jedem Zeichnen der Seite: Fenster verschiebbar machen und an seinen Platz setzen
        stand: () => {
            const f = schicht()?.querySelector(".fenster");
            if (!f) return;
            einrichten(f);
            einpassen();
            horchen(f.querySelector("iframe.ticket-editor"));
        },
        geaendert: () => !!schicht()?.querySelector("iframe.ticket-editor")?.dataset.geaendert,
        angedockt: () => !!lesen().angedockt,
        andocken: (an) => schreiben({ ...lesen(), angedockt: !!an }),
    };
})();
