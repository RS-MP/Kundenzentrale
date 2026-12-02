namespace Rausoft.Erp.Domain.Customers;

/// <summary>Eingabe aus dem Fenster „Ansprechpartner“ der Kundenakte.</summary>
/// <param name="Vertrag">Rolle „Vertrag“ — die einzige Rolle, die hier gepflegt wird.</param>
public record AnsprechpartnerDaten(
    Anrede Anrede, string? Titel, string? Vorname, string? Nachname, string? Position, string? Email,
    string? TelefonFestnetz, string? TelefonMobil, string? Notiz, bool Vertrag, bool Aktiv);

/// <summary>Eine geänderte Angabe — für den Eintrag im Verlauf der Akte.</summary>
public record AnsprechpartnerAenderung(string Feld, string? Alt, string? Neu);

/// <summary>Was Odoo zu einer Person führt, so wie der Import es liest.</summary>
/// <param name="Namensfeld">Odoo-Feld „Name“ des Kontakts (bei rausoft Titel und Nachname); <c>null</c> = nicht gelesen.</param>
public record AnsprechpartnerOdooWerte(
    string? Vorname, string Nachname, Anrede Anrede, string? Position, string? Email, string? Telefon, bool Aktiv,
    string? Namensfeld = null);

/// <summary>
/// Ansprechpartner in der Kundenakte anlegen und ändern, solange Odoo weiterläuft
/// (Entscheidungen MP 30.11.2026):
/// - Name, Anrede, Position, E-Mail, Telefon und Aktiv führt auch Odoo. Eine Änderung hier wird
///   beim Speichern nach Odoo geschrieben; klappt das nicht, bleibt sie hier stehen, ist als
///   „noch nicht in Odoo“ markiert (<see cref="Ansprechpartner.OdooOffen"/>), und der Import
///   überschreibt genau diese Felder nicht.
/// - Titel, Mobilnummer, Notiz und die Rolle „Vertrag“ kennt Odoo nicht: Sie gelten nur hier.
/// - Neue Ansprechpartner entstehen auch in Odoo, als Kontakt unter der Firma.
/// - Die Rollen Hauptansprechpartner, Technik und Rechnungsempfang kommen weiter aus Odoo und
///   sind hier nur Anzeige.
/// - Bearbeiten darf jeder angemeldete Mitarbeiter; jede Änderung steht im Verlauf der Akte.
/// </summary>
public static class AnsprechpartnerRegeln
{
    public const int MaxTitel = 50, MaxName = 100, MaxPosition = 200, MaxEmail = 200, MaxTelefon = 50, MaxNotiz = 2000;

    /// <summary>Nachname des Sammel-Eintrags, den der Import für die Rechnungs-E-Mail der Firma anlegt.</summary>
    public const string SammelNachname = "Rechnungsempfang";

    /// <summary>Leerzeichen am Rand weg, leere Angaben werden <c>null</c>.</summary>
    public static AnsprechpartnerDaten Bereinigen(AnsprechpartnerDaten d) => d with
    {
        Titel = Leer(d.Titel), Vorname = Leer(d.Vorname), Nachname = Leer(d.Nachname), Position = Leer(d.Position),
        Email = Leer(d.Email), TelefonFestnetz = Leer(d.TelefonFestnetz), TelefonMobil = Leer(d.TelefonMobil),
        Notiz = Leer(d.Notiz),
    };

    /// <summary>Prüft bereinigte Angaben; <c>null</c> = in Ordnung, sonst der Klartext für die Oberfläche.</summary>
    public static string? Fehler(AnsprechpartnerDaten d)
    {
        if (!Enum.IsDefined(d.Anrede))
            return "Die Anrede ist unbekannt — bitte Herr, Frau oder keine wählen.";
        if (d.Nachname is null)
            return "Bitte einen Nachnamen eingeben (bei einem Sammelpostfach dessen Bezeichnung, z. B. „Einkauf“).";
        if (ZuLang("Der Titel", d.Titel, MaxTitel) is { } titel) return titel;
        if (ZuLang("Der Vorname", d.Vorname, MaxName) is { } vorname) return vorname;
        if (ZuLang("Der Nachname", d.Nachname, MaxName) is { } nachname) return nachname;
        if (ZuLang("Die Position", d.Position, MaxPosition) is { } position) return position;
        if (ZuLang("Die E-Mail-Adresse", d.Email, MaxEmail) is { } email) return email;
        if (ZuLang("Die Telefonnummer", d.TelefonFestnetz, MaxTelefon) is { } telefon) return telefon;
        if (ZuLang("Die Mobilnummer", d.TelefonMobil, MaxTelefon) is { } mobil) return mobil;
        if (ZuLang("Die Notiz", d.Notiz, MaxNotiz) is { } notiz) return notiz;
        if (d.Email is not null && !IstEmail(d.Email))
            return $"„{d.Email}“ ist keine gültige E-Mail-Adresse.";
        if (TelefonFehler("Die Telefonnummer", d.TelefonFestnetz) is { } tf) return tf;
        if (TelefonFehler("Die Mobilnummer", d.TelefonMobil) is { } tm) return tm;
        return null;
    }

    /// <summary>Genau eine Adresse ohne Anzeigenamen, mit Punkt in der Domäne.</summary>
    public static bool IstEmail(string text) =>
        !text.Any(char.IsWhiteSpace) && !text.Contains(',') && !text.Contains(';')
        && System.Net.Mail.MailAddress.TryCreate(text, out var adresse) && adresse.Address == text
        && adresse.Host.Contains('.') && !adresse.Host.EndsWith('.');

    /// <summary>
    /// Der Sammel-Eintrag für die Rechnungs-E-Mail der Firma: Ihn pflegt der Import aus dem
    /// Firmenfeld in Odoo, er ist dort kein eigener Kontakt und wird hier nicht umbenannt.
    /// </summary>
    public static bool IstSammelRechnungsempfang(Ansprechpartner ap) =>
        ap.OdooId is null && ap.OdooOffen == AnsprechpartnerOdooFeld.Keine
        && ap.Rollen.HasFlag(AnsprechpartnerRolle.Rechnungsempfang)
        && ap.Nachname == SammelNachname && string.IsNullOrWhiteSpace(ap.Vorname);

    /// <summary>Was sich durch die Eingabe ändern würde — leer = nichts.</summary>
    public static List<AnsprechpartnerAenderung> Aenderungen(Ansprechpartner ap, AnsprechpartnerDaten d)
    {
        var liste = new List<AnsprechpartnerAenderung>();
        void Wenn(string feld, string? alt, string? neu)
        {
            if (!string.Equals(Leer(alt), Leer(neu), StringComparison.Ordinal))
                liste.Add(new(feld, Leer(alt), Leer(neu)));
        }
        Wenn("Anrede", AnredeText(ap.Anrede), AnredeText(d.Anrede));
        Wenn("Titel", ap.Titel, d.Titel);
        Wenn("Vorname", ap.Vorname, d.Vorname);
        Wenn("Nachname", ap.Nachname, d.Nachname);
        Wenn("Position", ap.Position, d.Position);
        Wenn("E-Mail", ap.Email, d.Email);
        Wenn("Telefon", ap.TelefonFestnetz, d.TelefonFestnetz);
        Wenn("Mobil", ap.TelefonMobil, d.TelefonMobil);
        Wenn("Notiz", ap.Notiz, d.Notiz);
        Wenn("Rolle Vertrag", JaNein(ap.Rollen.HasFlag(AnsprechpartnerRolle.Vertrag)), JaNein(d.Vertrag));
        Wenn("Aktiv", JaNein(ap.Aktiv), JaNein(d.Aktiv));
        return liste;
    }

    /// <summary>
    /// Welche der Änderungen auch Odoo betreffen. Der Titel zählt zum Namen, weil er in Odoo im
    /// Namensfeld steht („Dr. Muster“); Mobilnummer, Notiz und Rolle „Vertrag“ zählen nicht.
    /// </summary>
    public static AnsprechpartnerOdooFeld OdooFelder(IEnumerable<AnsprechpartnerAenderung> aenderungen)
    {
        var felder = AnsprechpartnerOdooFeld.Keine;
        foreach (var a in aenderungen)
            felder |= a.Feld switch
            {
                "Titel" or "Vorname" or "Nachname" => AnsprechpartnerOdooFeld.Name,
                "Anrede" => AnsprechpartnerOdooFeld.Anrede,
                "Position" => AnsprechpartnerOdooFeld.Position,
                "E-Mail" => AnsprechpartnerOdooFeld.Email,
                "Telefon" => AnsprechpartnerOdooFeld.Telefon,
                "Aktiv" => AnsprechpartnerOdooFeld.Aktiv,
                _ => AnsprechpartnerOdooFeld.Keine,
            };
        return felder;
    }

    /// <summary>Trägt geprüfte, bereinigte Angaben ein. Die Rollen aus Odoo bleiben, wie sie sind.</summary>
    public static void Anwenden(Ansprechpartner ap, AnsprechpartnerDaten d)
    {
        ap.Anrede = d.Anrede;
        ap.Titel = d.Titel;
        ap.Vorname = d.Vorname;
        ap.Nachname = d.Nachname!;
        ap.Position = d.Position;
        ap.Email = d.Email;
        ap.TelefonFestnetz = d.TelefonFestnetz;
        ap.TelefonMobil = d.TelefonMobil;
        ap.Notiz = d.Notiz;
        ap.Aktiv = d.Aktiv;
        ap.Rollen = d.Vertrag ? ap.Rollen | AnsprechpartnerRolle.Vertrag : ap.Rollen & ~AnsprechpartnerRolle.Vertrag;
    }

    /// <summary>Odoo-Feld „Name“ des Kontakts — bei rausoft Titel und Nachname („Dr. Muster“).</summary>
    public static string OdooName(Ansprechpartner ap) =>
        string.Join(' ', new[] { ap.Titel, ap.Nachname }.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));

    // ---------- Odoo-Import ----------

    /// <summary>
    /// Übernimmt den Stand aus Odoo in einen Ansprechpartner. Felder, die hier geändert und noch
    /// nicht in Odoo angekommen sind, bleiben stehen; führt Odoo inzwischen denselben Wert, fällt
    /// ihre Markierung weg. Liefert <c>true</c>, wenn dabei die letzte Markierung wegfiel.
    /// </summary>
    public static bool AusOdoo(Ansprechpartner ap, AnsprechpartnerOdooWerte odoo)
    {
        var vorher = ap.OdooOffen;
        void Feld(AnsprechpartnerOdooFeld feld, bool gleich, Action uebernehmen)
        {
            if (!ap.OdooOffen.HasFlag(feld))
                uebernehmen();
            else if (gleich)
                ap.OdooOffen &= ~feld;
        }
        // Zum Namen gehört in Odoo auch das Namensfeld mit dem Titel („Dr. Muster“): Eine Titeländerung
        // gilt erst als angekommen, wenn sie dort steht
        Feld(AnsprechpartnerOdooFeld.Name,
            Gleich(ap.Vorname, odoo.Vorname) && Gleich(ap.Nachname, odoo.Nachname)
            && (odoo.Namensfeld is null || Gleich(odoo.Namensfeld, OdooName(ap))),
            () => (ap.Vorname, ap.Nachname) = (odoo.Vorname, odoo.Nachname));
        Feld(AnsprechpartnerOdooFeld.Anrede, ap.Anrede == odoo.Anrede, () => ap.Anrede = odoo.Anrede);
        Feld(AnsprechpartnerOdooFeld.Position, Gleich(ap.Position, odoo.Position), () => ap.Position = odoo.Position);
        Feld(AnsprechpartnerOdooFeld.Email,
            string.Equals(Leer(ap.Email), Leer(odoo.Email), StringComparison.OrdinalIgnoreCase), () => ap.Email = odoo.Email);
        Feld(AnsprechpartnerOdooFeld.Telefon, Gleich(ap.TelefonFestnetz, odoo.Telefon), () => ap.TelefonFestnetz = odoo.Telefon);
        Feld(AnsprechpartnerOdooFeld.Aktiv, ap.Aktiv == odoo.Aktiv, () => ap.Aktiv = odoo.Aktiv);

        if (ap.OdooOffen == AnsprechpartnerOdooFeld.Keine)
            ap.OdooHinweis = null;
        return vorher != AnsprechpartnerOdooFeld.Keine && ap.OdooOffen == AnsprechpartnerOdooFeld.Keine;
    }

    /// <summary>
    /// Taucht in Odoo eine Person auf, die die Kundenzentrale noch nicht unter ihrer Odoo-Nummer
    /// kennt: Gibt es sie hier schon (hier angelegt oder aus einer Mail ergänzt)? Dann wird sie
    /// verknüpft statt doppelt angelegt. Gleiche E-Mail-Adresse gilt; ohne E-Mail auf einer der
    /// beiden Seiten der gleiche Vor- und Nachname.
    /// </summary>
    public static Ansprechpartner? HierVorhanden(IEnumerable<Ansprechpartner> amKunden, AnsprechpartnerOdooWerte odoo)
    {
        var frei = amKunden.Where(a => a.OdooId is null && !IstSammelRechnungsempfang(a)).ToList();
        if (Leer(odoo.Email) is { } email)
        {
            var gleicheMail = frei.Where(a => string.Equals(Leer(a.Email), email, StringComparison.OrdinalIgnoreCase)).ToList();
            if (gleicheMail.Count > 0)
                return gleicheMail.FirstOrDefault(a => GleicherName(a, odoo)) ?? (gleicheMail.Count == 1 ? gleicheMail[0] : null);
        }
        var gleicherName = frei.Where(a => GleicherName(a, odoo)
            && (Leer(a.Email) is null || Leer(odoo.Email) is null)).ToList();
        return gleicherName.Count == 1 ? gleicherName[0] : null;
    }

    private static bool GleicherName(Ansprechpartner a, AnsprechpartnerOdooWerte odoo) =>
        string.Equals(Leer(a.Vorname), Leer(odoo.Vorname), StringComparison.OrdinalIgnoreCase)
        && string.Equals(Leer(a.Nachname), Leer(odoo.Nachname), StringComparison.OrdinalIgnoreCase);

    private static bool Gleich(string? a, string? b) => string.Equals(Leer(a), Leer(b), StringComparison.Ordinal);

    public static string AnredeText(Anrede anrede) => anrede switch
    {
        Anrede.Herr => "Herr",
        Anrede.Frau => "Frau",
        _ => "",
    };

    private static string JaNein(bool wert) => wert ? "ja" : "nein";

    private static string? Leer(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? ZuLang(string was, string? text, int max) =>
        text is { Length: var laenge } && laenge > max ? $"{was} darf höchstens {max} Zeichen lang sein." : null;

    /// <summary>Telefonnummern bleiben frei schreibbar („+49 (0) 30 / 123-45, Durchwahl 12“) — nur Ziffern müssen drin sein.</summary>
    private static string? TelefonFehler(string was, string? text) =>
        text is not null && text.Count(char.IsDigit) < 3
            ? $"{was} „{text}“ sieht nicht nach einer Telefonnummer aus."
            : null;
}
