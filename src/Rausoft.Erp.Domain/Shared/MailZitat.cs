using System.Text;
using System.Text.RegularExpressions;

namespace Rausoft.Erp.Domain.Shared;

/// <summary>
/// Zitierter Verlauf in E-Mails (MP 30.11.2026): Antwortet der Kunde und wir wieder und er
/// wieder, hängt an jeder Mail der komplette Wechsel. Gespeichert bleibt jede Mail vollständig —
/// hier wird nur für die Anzeige bestimmt, wo der zitierte Teil beginnt und was davon schon
/// in einer früheren Mail der Akte steht.
///
/// Leitlinie: Eingeklappt wird nur, was nachweislich schon in der Akte liegt. Jede zitierte
/// Zeile, die in keinem früheren Eintrag des Kunden vorkommt (eine nie abgelegte Mail, eine
/// Antwort, die der Kunde in unseren alten Text hineingeschrieben hat), bleibt sichtbar.
/// </summary>
public static class MailZitat
{
    /// <summary>
    /// Länge des Vergleichsfensters in Buchstaben/Ziffern. Ein zitiertes Zeichen gilt als
    /// bekannt, wenn es in einem Fenster dieser Länge liegt, das wortgleich in einem früheren
    /// Eintrag steht. Kurze Einwürfe („Ja“, „ok“) zwischen bekanntem Text fallen dadurch auf.
    /// </summary>
    public const int Fenster = 12;

    /// <summary>Weniger bekannte Zeilen lohnen das Einklappen nicht — die Mail bleibt dann ganz offen.</summary>
    public const int MindestZeilen = 3;

    /// <summary>Marke für ausgelassene, schon bekannte Zeilen im Auszug.</summary>
    public const string Auslassung = "[…]";

    /// <summary>
    /// Fenster, die in mehr eigenen Mailtexten vorkommen, sind Allgemeingut (Signatur, Fußzeile)
    /// und sagen nichts darüber, welche Mail zitiert wird.
    /// </summary>
    private const int MaxVorkommen = 6;

    /// <summary>So viele kennzeichnende Fenster muss ein Zitat mit einer früheren Mail teilen, damit es als deren Zitat gilt.</summary>
    private const int MindestStimmen = 8;

    /// <summary>Gleicher Betreff verbindet nur Mails, die höchstens so viele Tage auseinanderliegen; ein Zitat verbindet immer.</summary>
    public const int BetreffTage = 14;

    /// <summary>Eintrag der Akte mit Text. Notizen (<paramref name="IstMail"/> = false) zählen nur als Vergleichsbasis.</summary>
    public sealed record Mail(int Id, DateTime Zeitpunkt, string? Inhalt, string? Betreff = null, bool IstMail = true);

    /// <param name="Id">Id der ältesten Mail der Unterhaltung — bleibt gleich, wenn neue Mails dazukommen.</param>
    /// <param name="Thema">Betreff ohne „AW:“/„WG:“.</param>
    /// <param name="Mails">Anzahl der Mails der Unterhaltung in der Akte.</param>
    public sealed record Unterhaltung(int Id, string Thema, int Mails);

    /// <param name="Ab">Position im Inhalt, an der der zitierte Teil beginnt.</param>
    /// <param name="FruehereMails">Anzahl der zitierten früheren Mails.</param>
    /// <param name="NurHier">
    /// Zeilen aus dem zitierten Teil, die in keinem früheren Eintrag stehen (mit dem Kopf der
    /// zitierten Mail, Bekanntes als „[…]“) — null, wenn alles Zitierte schon in der Akte liegt.
    /// </param>
    public sealed record Zerlegung(int Ab, int FruehereMails, string? NurHier);

    private const RegexOptions Ohne = RegexOptions.Compiled | RegexOptions.CultureInvariant;
    private const RegexOptions Egal = Ohne | RegexOptions.IgnoreCase;

    /// <summary>Feldzeile im Kopf einer zitierten Mail, wie Outlook ihn schreibt.</summary>
    private static readonly Regex KopfFeld = new(
        @"^\s*(Von|From|Från|Gesendet|Sent|Skickat|Datum|Date|An|To|Till|Cc|Kopia|Bcc|Betreff|Subject|Ämne|Antwort an|Reply-To|Wichtigkeit|Importance|Priorität)\s*:", Egal);
    // Auch Outlook auf Schwedisch (Från/Skickat/Till/Kopia/Ämne) — Kunden in Skandinavien antworten so
    private static readonly Regex KopfAnfang = new(@"^\s*(Von|From|Från)\s*:\s*\S", Egal);
    private static readonly Regex KopfDatum = new(@"^\s*(Gesendet|Sent|Skickat|Datum|Date)\s*:", Egal);

    /// <summary>„Am Mo., 20. Okt. 2025 um 16:34 Uhr schrieb Erika Beispiel &lt;…&gt;:“ (Gmail, Thunderbird, Apple Mail).</summary>
    private static readonly Regex SchriebZeile = new(@"^\s*(Am|On)\s.{5,250}\b(schrieb|wrote)\b.{0,200}:\s*$", Ohne);
    private static readonly Regex SchriebAnfang = new(@"^\s*(Am|On)\s", Ohne);

    private static readonly Regex StrichZeile = new(
        @"^\s*-{2,}\s*(Ursprüngliche Nachricht|Original-?Nachricht|Original Message|Weitergeleitete Nachricht|Forwarded message)\s*-{2,}\s*$", Egal);

    /// <summary>Trennlinie, die Outlook über den Kopf der zitierten Mail setzt.</summary>
    private static readonly Regex Linie = new(@"^\s*[_\-]{10,}\s*$", Ohne);

    private static readonly Regex AntwortKuerzel = new(
        @"^\s*((AW|RE|WG|FW|FWD|TR|SV|Antwort|Weitergeleitet)\s*(\[\d+\])?\s*:\s*)+", Egal);
    private static readonly Regex Leerraum = new(@"\s+", Ohne);

    private enum Art { Eigen, Kopf, Zitat }

    /// <summary>Betreff ohne Antwort- und Weiterleitungskürzel: „AW: WG: Angebot“ → „Angebot“.</summary>
    public static string Thema(string? betreff) =>
        Leerraum.Replace(AntwortKuerzel.Replace(betreff ?? "", ""), " ").Trim();

    /// <summary>Position, an der der zitierte Teil beginnt, oder -1, wenn die Mail nichts zitiert.</summary>
    public static int Beginn(string? inhalt)
    {
        if (string.IsNullOrEmpty(inhalt))
            return -1;
        var zeilen = inhalt.Split('\n');
        var arten = Einordnen(zeilen, out _);
        return arten is null ? -1 : Position(zeilen, Array.FindIndex(arten, a => a != Art.Eigen));
    }

    /// <summary>
    /// Alle Einträge eines Kunden mit Text, zeitlich geordnet — die Vergleichsbasis für
    /// „steht schon in der Akte“. Verglichen wird ohne Leerraum, Satzzeichen und Groß-/
    /// Kleinschreibung, damit ein anderer Zeilenumbruch im Zitat nichts ausmacht.
    /// </summary>
    public sealed class Bestand
    {
        /// <summary>Fenster → Rang des ersten Eintrags, der es enthält (eigener Text oder Zitat).</summary>
        private readonly Dictionary<ulong, int> _erstesVorkommen = [];
        /// <summary>Fenster → Ränge der Mails, in deren eigenem Text (ohne Zitat) es steht; mehr als <see cref="MaxVorkommen"/> = Allgemeingut.</summary>
        private readonly Dictionary<ulong, List<int>> _eigene = [];
        private readonly Dictionary<int, Eintrag> _mails = [];
        private readonly List<Eintrag> _nachRang = [];
        /// <summary>Wurzel-Rang → Unterhaltung, nur für Unterhaltungen ab zwei Mails.</summary>
        private readonly Dictionary<int, Unterhaltung> _unterhaltungen = [];

        private sealed class Eintrag(int rang, Mail mail)
        {
            public int Id { get; } = mail.Id;
            public int Rang { get; } = rang;
            public DateTime Zeitpunkt { get; } = mail.Zeitpunkt;
            public string Inhalt { get; } = mail.Inhalt ?? "";
            public string? Betreff { get; } = mail.Betreff;
            public bool IstMail { get; } = mail.IstMail;
            /// <summary>Kennzeichnende Fenster im eigenen Text (ohne Allgemeingut).</summary>
            public int EigeneFenster;
            /// <summary>Verweis Richtung Wurzel der Unterhaltung (Rang).</summary>
            public int Wurzel = rang;
        }

        public Bestand(IEnumerable<Mail> mails)
        {
            foreach (var m in mails.Where(m => m.IstMail || !string.IsNullOrWhiteSpace(m.Inhalt)).OrderBy(m => m.Zeitpunkt).ThenBy(m => m.Id))
            {
                var eintrag = new Eintrag(_nachRang.Count, m);
                if (_mails.TryAdd(m.Id, eintrag))
                    _nachRang.Add(eintrag);
            }

            // 1. Vergleichsbasis: jedes Fenster mit seinem ersten Eintrag, eigene Mailtexte zusätzlich je Mail
            foreach (var e in _nachRang)
            {
                var zeilen = e.Inhalt.Split('\n');
                var strom = Strom(zeilen, out var anfang);
                var werte = Fensterwerte(strom);
                var eigenEnde = e.IstMail ? EigenEnde(Einordnen(zeilen, out _), anfang) : 0;
                for (var i = Fenster - 1; i < strom.Length; i++)
                {
                    _erstesVorkommen.TryAdd(werte[i], e.Rang); // aufsteigend nach Zeit: der erste Eintrag gewinnt
                    if (i >= eigenEnde)
                        continue;
                    if (!_eigene.TryGetValue(werte[i], out var raenge))
                        _eigene[werte[i]] = raenge = [];
                    if (raenge.Count <= MaxVorkommen && (raenge.Count == 0 || raenge[^1] != e.Rang))
                        raenge.Add(e.Rang);
                }
            }

            // 2. Unterhaltungen: Eine Mail gehört zu der früheren Mail, die sie zitiert …
            var stimmen = new Dictionary<int, int>();
            foreach (var e in _nachRang.Where(e => e.IstMail))
            {
                var zeilen = e.Inhalt.Split('\n');
                var arten = Einordnen(zeilen, out _);
                var strom = Strom(zeilen, out var anfang);
                var werte = Fensterwerte(strom);
                var eigenEnde = EigenEnde(arten, anfang);
                for (var i = Fenster - 1; i < eigenEnde; i++)
                    if (_eigene[werte[i]].Count <= MaxVorkommen)
                        e.EigeneFenster++;
                if (arten is null)
                    continue;
                for (var z = Array.FindIndex(arten, a => a != Art.Eigen); z < zeilen.Length;)
                {
                    // Abschnitt = eine zitierte Mail: ihr Kopf und alles bis zum nächsten Kopf
                    var kopfEnde = z;
                    while (kopfEnde < zeilen.Length && arten[kopfEnde] == Art.Kopf) kopfEnde++;
                    var ende = kopfEnde;
                    while (ende < zeilen.Length && arten[ende] != Art.Kopf) ende++;

                    stimmen.Clear();
                    var kennzeichnend = 0;
                    for (var i = anfang[kopfEnde] + Fenster - 1; i < anfang[ende]; i++)
                    {
                        if (_eigene.TryGetValue(werte[i], out var raenge))
                        {
                            if (raenge.Count > MaxVorkommen)
                                continue;
                            foreach (var rang in raenge)
                                if (rang < e.Rang)
                                    stimmen[rang] = stimmen.GetValueOrDefault(rang) + 1;
                        }
                        kennzeichnend++;
                    }
                    // Die frühere Mail, deren eigener Text (fast) ganz in diesem Abschnitt steht; bei Gleichstand die jüngste
                    if (stimmen.Count > 0)
                    {
                        var (quelle, anzahl) = stimmen.MaxBy(s => (s.Value, s.Key));
                        if (anzahl >= MindestStimmen && anzahl * 10 >= _nachRang[quelle].EigeneFenster * 8 && anzahl * 2 >= kennzeichnend)
                            Verbinden(e.Rang, quelle);
                    }
                    z = ende;
                }
            }

            // … oder zu der Mail mit demselben Betreff kurz davor (Antworten ohne Zitat, z. B. aus Odoo heraus)
            var letzteJeThema = new Dictionary<string, Eintrag>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in _nachRang.Where(e => e.IstMail))
            {
                if (EchtesThema(e) is not { } thema)
                    continue;
                if (letzteJeThema.TryGetValue(thema, out var davor) && (e.Zeitpunkt - davor.Zeitpunkt).TotalDays <= BetreffTage)
                    Verbinden(e.Rang, davor.Rang);
                letzteJeThema[thema] = e;
            }

            // 3. Je Unterhaltung: älteste Mail, Thema, Anzahl
            foreach (var gruppe in _nachRang.Where(e => e.IstMail).GroupBy(e => Wurzel(e.Rang)).Where(g => g.Count() > 1))
            {
                var erste = gruppe.First(); // _nachRang ist zeitlich geordnet
                var thema = gruppe.Select(EchtesThema).FirstOrDefault(t => t is not null)
                            ?? (Thema(erste.Betreff) is { Length: > 0 } t ? t : "E-Mail-Wechsel");
                _unterhaltungen[gruppe.Key] = new Unterhaltung(erste.Id, thema, gruppe.Count());
            }
        }

        /// <summary>Unterhaltung, zu der die Mail gehört — null, wenn sie für sich allein steht.</summary>
        public Unterhaltung? UnterhaltungVon(int id) =>
            _mails.TryGetValue(id, out var e) && e.IstMail ? _unterhaltungen.GetValueOrDefault(Wurzel(e.Rang)) : null;

        /// <summary>
        /// Betreff als Thema — null, wenn die Mail keinen echten Betreff hat. Beim Odoo-Import
        /// steht für Nachrichten ohne Betreff die erste Textzeile dort („Hallo Herr …,“); die
        /// verbindet nichts.
        /// </summary>
        private static string? EchtesThema(Eintrag e)
        {
            var thema = Thema(e.Betreff);
            if (thema.Length < 3)
                return null;
            var anfang = (e.Betreff ?? "").Trim().TrimEnd('…');
            return anfang.Length > 0 && e.Inhalt.TrimStart().StartsWith(anfang, StringComparison.Ordinal) ? null : thema;
        }

        /// <summary>Position im Strom, an der der eigene Text endet (ohne Zitat: der ganze Strom).</summary>
        private static int EigenEnde(Art[]? arten, int[] anfang) =>
            arten is null ? anfang[^1] : anfang[Array.FindIndex(arten, a => a != Art.Eigen)];

        private int Wurzel(int rang)
        {
            while (_nachRang[rang].Wurzel != rang)
                rang = _nachRang[rang].Wurzel = _nachRang[_nachRang[rang].Wurzel].Wurzel;
            return rang;
        }

        private void Verbinden(int a, int b)
        {
            (a, b) = (Wurzel(a), Wurzel(b));
            if (a != b)
                _nachRang[Math.Max(a, b)].Wurzel = Math.Min(a, b); // die ältere Mail bleibt Wurzel
        }

        /// <summary>Je Position i der Wert des Fensters, das dort endet (gültig ab i = Fenster - 1).</summary>
        private static ulong[] Fensterwerte(string strom)
        {
            var werte = new ulong[strom.Length];
            for (var (i, wert) = (0, 0UL); i < strom.Length; i++)
                werte[i] = wert = Weiter(wert, strom, i);
            return werte;
        }

        /// <summary>
        /// Zerlegt die Mail in eigenen und zitierten Teil. Null, wenn sie nichts zitiert oder
        /// vom Zitierten (fast) nichts in einem früheren Eintrag steht — dann bleibt sie ganz offen.
        /// </summary>
        public Zerlegung? Zerlegen(int id)
        {
            if (!_mails.TryGetValue(id, out var mail))
                return null;
            var zeilen = mail.Inhalt.Split('\n');
            if (Einordnen(zeilen, out var fruehere) is not { } arten)
                return null;

            // Je Zeichen des Stroms: liegt es in einem Fenster, das ein früherer Eintrag wortgleich enthält?
            var strom = Strom(zeilen, out var anfang);
            var werte = Fensterwerte(strom);
            var bekannt = new bool[strom.Length];
            for (var (i, bis) = (Fenster - 1, 0); i < strom.Length; i++)
            {
                // Fenster, das an Position i endet, beginnt bei i - Fenster + 1
                if (_erstesVorkommen.TryGetValue(werte[i], out var rang) && rang < mail.Rang)
                    for (bis = Math.Max(bis, i - Fenster + 1); bis <= i; bis++)
                        bekannt[bis] = true;
            }

            // Zeile bekannt = jedes ihrer Zeichen ist bekannt; Zeilen ohne Buchstaben/Ziffern zählen nicht
            var stand = new bool?[zeilen.Length];
            var versteckt = 0;
            for (var z = 0; z < zeilen.Length; z++)
            {
                if (arten[z] != Art.Zitat || anfang[z + 1] == anfang[z])
                    continue;
                stand[z] = Array.IndexOf(bekannt, false, anfang[z], anfang[z + 1] - anfang[z]) < 0;
                if (stand[z] == true)
                    versteckt++;
            }
            if (versteckt < MindestZeilen)
                return null;

            var ab = Array.FindIndex(arten, a => a != Art.Eigen);
            return new Zerlegung(Position(zeilen, ab), fruehere, Auszug(zeilen, arten, stand, ab));
        }

        /// <summary>
        /// Die zitierten Zeilen, die sonst nirgends in der Akte stehen — je zitierter Mail mit
        /// ihrem Kopf, Bekanntes dazwischen als „[…]“.
        /// </summary>
        private static string? Auszug(string[] zeilen, Art[] arten, bool?[] stand, int ab)
        {
            var text = new StringBuilder();
            for (var z = ab; z < zeilen.Length;)
            {
                // Abschnitt = Kopf einer zitierten Mail und alles bis zum nächsten Kopf
                var kopfEnde = z;
                while (kopfEnde < zeilen.Length && arten[kopfEnde] == Art.Kopf) kopfEnde++;
                var ende = kopfEnde;
                while (ende < zeilen.Length && arten[ende] != Art.Kopf) ende++;

                if (Array.IndexOf(stand, false, kopfEnde, ende - kopfEnde) >= 0)
                {
                    if (text.Length > 0)
                        text.Append('\n');
                    for (var k = z; k < kopfEnde; k++)
                        if (!Linie.IsMatch(zeilen[k]))
                            text.Append(zeilen[k].Trim()).Append('\n');
                    bool luecke = false, zuletztNeu = false;
                    for (var k = kopfEnde; k < ende; k++)
                    {
                        switch (stand[k])
                        {
                            case true:
                                luecke = true;
                                zuletztNeu = false;
                                break;
                            case false:
                                if (luecke)
                                    text.Append(Auslassung).Append('\n');
                                luecke = false;
                                zuletztNeu = true;
                                text.Append(zeilen[k].TrimEnd()).Append('\n');
                                break;
                            default: // Leerzeile: nur zwischen sichtbaren Zeilen behalten
                                if (zuletztNeu)
                                    text.Append('\n');
                                zuletztNeu = false;
                                break;
                        }
                    }
                    while (text.Length > 0 && text[^1] == '\n') text.Length--;
                    text.Append('\n');
                    if (luecke)
                        text.Append(Auslassung).Append('\n');
                }
                z = ende;
            }
            while (text.Length > 0 && text[^1] == '\n') text.Length--;
            return text.Length == 0 ? null : text.ToString();
        }

        private static ulong Weiter(ulong wert, string strom, int i)
        {
            // Rollender Wert über die letzten „Fenster“ Zeichen (Polynom modulo 2^64)
            if (i >= Fenster)
                wert -= strom[i - Fenster] * HoechstePotenz;
            return wert * Basis + strom[i];
        }

        private const ulong Basis = 0x100000001B3UL;
        private static readonly ulong HoechstePotenz = Potenz(Fenster - 1);

        private static ulong Potenz(int n)
        {
            var p = 1UL;
            for (var i = 0; i < n; i++) p *= Basis;
            return p;
        }
    }

    /// <summary>
    /// Ordnet jede Zeile ein: eigener Text, Kopf einer zitierten Mail oder Zitat. Null, wenn
    /// die Mail nichts zitiert. <paramref name="fruehere"/> = Anzahl der zitierten Mails.
    /// </summary>
    private static Art[]? Einordnen(string[] zeilen, out int fruehere)
    {
        fruehere = 0;
        var arten = new Art[zeilen.Length];
        var imZitat = false;
        for (var i = 0; i < zeilen.Length; i++)
        {
            var kopf = KopfZeilen(zeilen, i);
            if (kopf > 0)
            {
                fruehere++;
                // Outlook setzt eine Trennlinie über den Kopf — sie gehört dazu
                for (var davor = i - 1; davor >= 0 && davor >= i - 2; davor--)
                {
                    if (Linie.IsMatch(zeilen[davor]))
                    {
                        for (var k = davor; k < i; k++) arten[k] = Art.Kopf;
                        break;
                    }
                    if (zeilen[davor].Trim().Length > 0)
                        break;
                }
                for (var k = 0; k < kopf; k++) arten[i + k] = Art.Kopf;
                i += kopf - 1;
                imZitat = true;
            }
            else if (imZitat || zeilen[i].TrimStart().StartsWith('>'))
            {
                // „>“ am Zeilenanfang: Zitat ohne Kopf (Nur-Text-Mails)
                imZitat = true;
                arten[i] = Art.Zitat;
            }
        }
        if (!imZitat)
            return null;
        fruehere = Math.Max(fruehere, 1);
        return arten;
    }

    /// <summary>Anzahl der Kopfzeilen, wenn in Zeile <paramref name="i"/> eine zitierte Mail beginnt, sonst 0.</summary>
    private static int KopfZeilen(string[] z, int i)
    {
        var zeile = z[i];
        if (StrichZeile.IsMatch(zeile))
            return 1 + FeldZeilen(z, i + 1);
        if (KopfAnfang.IsMatch(zeile))
        {
            // „Von:“ allein kann auch eigener Text sein — erst mit „Gesendet:“ im selben Block ist es ein Kopf
            var felder = FeldZeilen(z, i);
            for (var k = i + 1; k < i + felder; k++)
                if (KopfDatum.IsMatch(z[k]))
                    return felder;
            return 0;
        }
        if (SchriebZeile.IsMatch(zeile))
            return 1;
        // Lange Absenderzeilen bricht der Mailclient um: „Am … schrieb Erika Beispiel <⏎erika@…>:“
        if (i + 1 < z.Length && SchriebAnfang.IsMatch(zeile) && !zeile.TrimEnd().EndsWith(':')
            && SchriebZeile.IsMatch(zeile.TrimEnd() + " " + z[i + 1].Trim()))
            return 2;
        return 0;
    }

    private static int FeldZeilen(string[] z, int ab)
    {
        var n = 0;
        while (ab + n < z.Length && n < 8 && KopfFeld.IsMatch(z[ab + n])) n++;
        return n;
    }

    /// <summary>
    /// Alle Buchstaben und Ziffern der Zeilen hintereinander, klein geschrieben.
    /// <paramref name="anfang"/>[z] = Position der Zeile z im Strom (ein Eintrag mehr als Zeilen).
    /// </summary>
    private static string Strom(string[] zeilen, out int[] anfang)
    {
        var strom = new StringBuilder();
        anfang = new int[zeilen.Length + 1];
        for (var z = 0; z < zeilen.Length; z++)
        {
            anfang[z] = strom.Length;
            foreach (var c in zeilen[z])
                if (char.IsLetterOrDigit(c))
                    strom.Append(char.ToLowerInvariant(c));
        }
        anfang[zeilen.Length] = strom.Length;
        return strom.ToString();
    }

    private static int Position(string[] zeilen, int zeile)
    {
        var position = 0;
        for (var z = 0; z < zeile; z++) position += zeilen[z].Length + 1;
        return position;
    }
}
