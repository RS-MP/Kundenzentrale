namespace Rausoft.Erp.Domain.Wiki;

/// <summary>
/// Länder und Regionen, nach denen der Sanktionslisten-Katalog gruppiert.
/// <see cref="Bevorzugt"/> steht in dieser Reihenfolge oben (DE und EU zuerst,
/// dann nach Bedeutung für unsere Kunden); alle übrigen Länder nach ISO 3166-1
/// folgen alphabetisch nach deutschem Namen. Damit ist jedes Land wählbar,
/// ohne dass erst etwas angelegt werden muss (MP 04.12.2026: Ukraine fehlte
/// und ließ sich nicht ergänzen).
/// </summary>
public static class SanktionslistenRegionen
{
    /// <summary>Häufig gebrauchte Länder und überstaatliche Regionen — Reihenfolge = Anzeige.</summary>
    public static readonly (string Code, string Name)[] Bevorzugt =
    [
        ("DE", "Deutschland"),
        ("EU", "Europäische Union"),
        ("UN", "Vereinte Nationen"),
        ("US", "USA"),
        ("GB", "Vereinigtes Königreich"),
        ("CH", "Schweiz"),
        ("AT", "Österreich"),
        ("FR", "Frankreich"),
        ("BE", "Belgien"),
        ("NL", "Niederlande"),
        ("PL", "Polen"),
        ("CZ", "Tschechien"),
        ("UA", "Ukraine"),
        ("CA", "Kanada"),
        ("AU", "Australien"),
        ("JP", "Japan"),
        ("CN", "China"),
        ("SG", "Singapur"),
        ("INT", "Internationale Organisationen"),
    ];

    /// <summary>Alle Länder nach ISO 3166-1 alpha-2 mit deutschem Namen.</summary>
    private static readonly (string Code, string Name)[] Laender =
    [
        ("AF", "Afghanistan"), ("EG", "Ägypten"), ("AX", "Åland"), ("AL", "Albanien"), ("DZ", "Algerien"),
        ("AS", "Amerikanisch-Samoa"), ("VI", "Amerikanische Jungferninseln"), ("AD", "Andorra"), ("AO", "Angola"),
        ("AI", "Anguilla"), ("AQ", "Antarktis"), ("AG", "Antigua und Barbuda"), ("GQ", "Äquatorialguinea"),
        ("AR", "Argentinien"), ("AM", "Armenien"), ("AW", "Aruba"), ("AZ", "Aserbaidschan"), ("ET", "Äthiopien"),
        ("AU", "Australien"), ("BS", "Bahamas"), ("BH", "Bahrain"), ("BD", "Bangladesch"), ("BB", "Barbados"),
        ("BY", "Belarus"), ("BE", "Belgien"), ("BZ", "Belize"), ("BJ", "Benin"), ("BM", "Bermuda"), ("BT", "Bhutan"),
        ("BO", "Bolivien"), ("BQ", "Bonaire, Sint Eustatius und Saba"), ("BA", "Bosnien und Herzegowina"),
        ("BW", "Botsuana"), ("BV", "Bouvetinsel"), ("BR", "Brasilien"), ("VG", "Britische Jungferninseln"),
        ("IO", "Britisches Territorium im Indischen Ozean"), ("BN", "Brunei"), ("BG", "Bulgarien"),
        ("BF", "Burkina Faso"), ("BI", "Burundi"), ("CV", "Cabo Verde"), ("CL", "Chile"), ("CN", "China"),
        ("CK", "Cookinseln"), ("CR", "Costa Rica"), ("CI", "Côte d’Ivoire"), ("CW", "Curaçao"), ("DK", "Dänemark"),
        ("DE", "Deutschland"), ("DM", "Dominica"), ("DO", "Dominikanische Republik"), ("DJ", "Dschibuti"),
        ("EC", "Ecuador"), ("SV", "El Salvador"), ("ER", "Eritrea"), ("EE", "Estland"), ("SZ", "Eswatini"),
        ("FK", "Falklandinseln"), ("FO", "Färöer"), ("FJ", "Fidschi"), ("FI", "Finnland"), ("FR", "Frankreich"),
        ("GF", "Französisch-Guayana"), ("PF", "Französisch-Polynesien"),
        ("TF", "Französische Süd- und Antarktisgebiete"), ("GA", "Gabun"), ("GM", "Gambia"), ("GE", "Georgien"),
        ("GH", "Ghana"), ("GI", "Gibraltar"), ("GD", "Grenada"), ("GR", "Griechenland"), ("GL", "Grönland"),
        ("GP", "Guadeloupe"), ("GU", "Guam"), ("GT", "Guatemala"), ("GG", "Guernsey"), ("GN", "Guinea"),
        ("GW", "Guinea-Bissau"), ("GY", "Guyana"), ("HT", "Haiti"), ("HM", "Heard und McDonaldinseln"),
        ("HN", "Honduras"), ("HK", "Hongkong"), ("IN", "Indien"), ("ID", "Indonesien"), ("IM", "Insel Man"),
        ("IQ", "Irak"), ("IR", "Iran"), ("IE", "Irland"), ("IS", "Island"), ("IL", "Israel"), ("IT", "Italien"),
        ("JM", "Jamaika"), ("JP", "Japan"), ("YE", "Jemen"), ("JE", "Jersey"), ("JO", "Jordanien"),
        ("KY", "Kaimaninseln"), ("KH", "Kambodscha"), ("CM", "Kamerun"), ("CA", "Kanada"), ("KZ", "Kasachstan"),
        ("QA", "Katar"), ("KE", "Kenia"), ("KG", "Kirgisistan"), ("KI", "Kiribati"), ("CC", "Kokosinseln"),
        ("CO", "Kolumbien"), ("KM", "Komoren"), ("CG", "Kongo (Republik)"), ("CD", "Kongo (Demokratische Republik)"),
        ("KP", "Korea (Nord)"), ("KR", "Korea (Süd)"), ("XK", "Kosovo"), ("HR", "Kroatien"), ("CU", "Kuba"),
        ("KW", "Kuwait"), ("LA", "Laos"), ("LS", "Lesotho"), ("LV", "Lettland"), ("LB", "Libanon"),
        ("LR", "Liberia"), ("LY", "Libyen"), ("LI", "Liechtenstein"), ("LT", "Litauen"), ("LU", "Luxemburg"),
        ("MO", "Macau"), ("MG", "Madagaskar"), ("MW", "Malawi"), ("MY", "Malaysia"), ("MV", "Malediven"),
        ("ML", "Mali"), ("MT", "Malta"), ("MA", "Marokko"), ("MH", "Marshallinseln"), ("MQ", "Martinique"),
        ("MR", "Mauretanien"), ("MU", "Mauritius"), ("YT", "Mayotte"), ("MX", "Mexiko"), ("FM", "Mikronesien"),
        ("MD", "Moldau"), ("MC", "Monaco"), ("MN", "Mongolei"), ("ME", "Montenegro"), ("MS", "Montserrat"),
        ("MZ", "Mosambik"), ("MM", "Myanmar"), ("NA", "Namibia"), ("NR", "Nauru"), ("NP", "Nepal"),
        ("NC", "Neukaledonien"), ("NZ", "Neuseeland"), ("NI", "Nicaragua"), ("NL", "Niederlande"), ("NE", "Niger"),
        ("NG", "Nigeria"), ("NU", "Niue"), ("MP", "Nördliche Marianen"), ("MK", "Nordmazedonien"),
        ("NF", "Norfolkinsel"), ("NO", "Norwegen"), ("OM", "Oman"), ("AT", "Österreich"), ("TL", "Osttimor"),
        ("PK", "Pakistan"), ("PS", "Palästina"), ("PW", "Palau"), ("PA", "Panama"), ("PG", "Papua-Neuguinea"),
        ("PY", "Paraguay"), ("PE", "Peru"), ("PH", "Philippinen"), ("PN", "Pitcairninseln"), ("PL", "Polen"),
        ("PT", "Portugal"), ("PR", "Puerto Rico"), ("RE", "Réunion"), ("RW", "Ruanda"), ("RO", "Rumänien"),
        ("RU", "Russland"), ("SB", "Salomonen"), ("BL", "Saint-Barthélemy"), ("MF", "Saint-Martin"),
        ("PM", "Saint-Pierre und Miquelon"), ("ZM", "Sambia"), ("WS", "Samoa"), ("SM", "San Marino"),
        ("ST", "São Tomé und Príncipe"), ("SA", "Saudi-Arabien"), ("SE", "Schweden"), ("CH", "Schweiz"),
        ("SN", "Senegal"), ("RS", "Serbien"), ("SC", "Seychellen"), ("SL", "Sierra Leone"), ("ZW", "Simbabwe"),
        ("SG", "Singapur"), ("SX", "Sint Maarten"), ("SK", "Slowakei"), ("SI", "Slowenien"), ("SO", "Somalia"),
        ("ES", "Spanien"), ("SJ", "Spitzbergen und Jan Mayen"), ("LK", "Sri Lanka"),
        ("SH", "St. Helena, Ascension und Tristan da Cunha"), ("KN", "St. Kitts und Nevis"), ("LC", "St. Lucia"),
        ("VC", "St. Vincent und die Grenadinen"), ("ZA", "Südafrika"), ("SD", "Sudan"),
        ("GS", "Südgeorgien und die Südlichen Sandwichinseln"), ("SS", "Südsudan"), ("SR", "Suriname"),
        ("SY", "Syrien"), ("TJ", "Tadschikistan"), ("TW", "Taiwan"), ("TZ", "Tansania"), ("TH", "Thailand"),
        ("TG", "Togo"), ("TK", "Tokelau"), ("TO", "Tonga"), ("TT", "Trinidad und Tobago"), ("TD", "Tschad"),
        ("CZ", "Tschechien"), ("TN", "Tunesien"), ("TR", "Türkei"), ("TM", "Turkmenistan"),
        ("TC", "Turks- und Caicosinseln"), ("TV", "Tuvalu"), ("UG", "Uganda"), ("UA", "Ukraine"), ("HU", "Ungarn"),
        ("UM", "United States Minor Outlying Islands"), ("UY", "Uruguay"), ("UZ", "Usbekistan"), ("VU", "Vanuatu"),
        ("VA", "Vatikanstadt"), ("VE", "Venezuela"), ("AE", "Vereinigte Arabische Emirate"), ("US", "USA"),
        ("GB", "Vereinigtes Königreich"), ("VN", "Vietnam"), ("WF", "Wallis und Futuna"), ("CX", "Weihnachtsinsel"),
        ("EH", "Westsahara"), ("CF", "Zentralafrikanische Republik"), ("CY", "Zypern"),
    ];

    /// <summary>Alle wählbaren Regionen: erst die bevorzugten, dann die übrigen Länder alphabetisch.</summary>
    public static readonly IReadOnlyList<(string Code, string Name, bool Bevorzugt)> Alle = Aufbauen();

    private static readonly Dictionary<string, (string Name, int Rang)> NachCode =
        Alle.Select((r, i) => (r.Code, r.Name, Rang: i)).ToDictionary(x => x.Code, x => (x.Name, x.Rang));

    private static List<(string Code, string Name, bool Bevorzugt)> Aufbauen()
    {
        var bevorzugt = Bevorzugt.Select(r => r.Code).ToHashSet();
        var deutsch = System.Globalization.CultureInfo.GetCultureInfo("de-DE").CompareInfo;
        return Bevorzugt.Select(r => (r.Code, r.Name, true))
            .Concat(Laender.Where(l => !bevorzugt.Contains(l.Code))
                .OrderBy(l => l.Name, Comparer<string>.Create((a, b) =>
                    deutsch.Compare(a, b, System.Globalization.CompareOptions.IgnoreCase)))
                .Select(l => (l.Code, l.Name, false)))
            .ToList();
    }

    public static bool IstBekannt(string? code) => code is not null && NachCode.ContainsKey(code);

    /// <summary>Anzeigename zum Code; unbekannte Codes (Altbestand) zeigen den Code selbst.</summary>
    public static string Name(string code) => NachCode.TryGetValue(code, out var r) ? r.Name : code;

    /// <summary>Sortierrang für die Gruppierung des Katalogs — unbekannte Codes ans Ende.</summary>
    public static int Rang(string code) => NachCode.TryGetValue(code, out var r) ? r.Rang : int.MaxValue;
}
