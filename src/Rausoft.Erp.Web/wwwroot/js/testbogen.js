// Testdrehbuch als Formular: Bildschirmfoto aus der Zwischenablage einfügen.
// Strg+V in der Karte eines Schritts (Element mit data-schritt) — liegt ein Bild in der
// Zwischenablage, geht es als Base64 an die Seite; die prüft und speichert es über die API.
// Text wird nicht angefasst: Ohne Bild läuft das Einfügen wie gewohnt.
(function () {
    const MAX = 5 * 1024 * 1024;
    let handler = null;

    window.testbogen = {
        anmelden: (empfaenger) => {
            window.testbogen.abmelden();
            handler = (e) => {
                const ziel = e.target && e.target.closest ? e.target.closest("[data-schritt]") : null;
                const dateien = e.clipboardData ? Array.from(e.clipboardData.files || []) : [];
                const bild = dateien.find(d => d.type && d.type.startsWith("image/"));
                if (!ziel || !bild) return;
                e.preventDefault();
                const schritt = ziel.dataset.schritt;
                if (bild.size > MAX) {
                    empfaenger.invokeMethodAsync("BildAbgelehnt", schritt, "Das Bild ist größer als 5 MB.");
                    return;
                }
                const leser = new FileReader();
                leser.onload = () => {
                    const text = String(leser.result || "");
                    const komma = text.indexOf(",");
                    if (komma < 0) return;
                    empfaenger.invokeMethodAsync("BildEingefuegt", schritt, bild.name || "bildschirmfoto.png", text.slice(komma + 1));
                };
                leser.readAsDataURL(bild);
            };
            document.addEventListener("paste", handler);
        },
        abmelden: () => {
            if (handler) document.removeEventListener("paste", handler);
            handler = null;
        }
    };
})();
