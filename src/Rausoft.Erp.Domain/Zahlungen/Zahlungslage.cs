using Rausoft.Erp.Domain.Customers;
using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Domain.Zahlungen;

/// <summary>
/// Zahlungslage eines Kunden für die Warnung in der Akte (MP 03.12.2026): Technik und Vertrieb
/// sollen sehen, dass der Kunde im Verzug ist — ohne Betrag. Odoo führt die Rechnungen; die
/// Kundenzentrale merkt sich je Kunde nur, seit wann die älteste offene Rechnung fällig ist,
/// damit die Akte nicht bei jedem Öffnen auf Odoo warten muss. Die Tabelle wird beim Abgleich
/// vollständig ersetzt; ob gewarnt wird, entscheidet <see cref="ZahlungsWarnRegel"/> beim Lesen.
/// </summary>
public class Zahlungslage
{
    public int Id { get; set; }

    public int KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    /// <summary>Zahl der Rechnungen über der Fälligkeit.</summary>
    public int Rechnungen { get; set; }

    /// <summary>Nummer der am längsten fälligen Rechnung.</summary>
    public required string AeltesteRechnung { get; set; }

    public DateOnly? AeltesteFaellig { get; set; }

    /// <summary>Datum der letzten Mahnung aus Odoo; leer, solange Odoo keinen Mahnstatus liefert.</summary>
    public DateOnly? GemahntAm { get; set; }
}

/// <summary>
/// Die Buchhaltung hat die Zahlungswarnung für einen Kunden ausgesetzt (z. B. Ratenzahlung
/// vereinbart, Rechnung strittig). Die Rechnung bleibt offen — es wird nur nicht gewarnt.
/// </summary>
public class ZahlungswarnungAussetzung
{
    public int Id { get; set; }

    public int KundeId { get; set; }
    public Kunde? Kunde { get; set; }

    public required string Grund { get; set; }

    /// <summary>Letzter Tag der Aussetzung; leer = bis auf Weiteres.</summary>
    public DateOnly? Bis { get; set; }

    public DateTime ErstelltAm { get; set; }
    public int? ErstelltVonId { get; set; }
    public Mitarbeiter? ErstelltVon { get; set; }
}

/// <summary>
/// Wann die Akte vor offenen Zahlungen warnt (Entscheidung MP 03.12.2026): frühestens nach
/// 30 Tagen Verzug oder sobald die Buchhaltung gemahnt hat. Reine Regel, ohne Datenbank prüfbar.
/// </summary>
public static class ZahlungsWarnRegel
{
    public const int VerzugTage = 30;
    public const int MaxGrund = 200;

    public static int TageUeberFaelligkeit(DateOnly? faellig, DateOnly heute) =>
        faellig is { } f && f < heute ? heute.DayNumber - f.DayNumber : 0;

    public static bool Warnen(DateOnly? aeltesteFaellig, DateOnly? gemahntAm, DateOnly heute) =>
        gemahntAm is not null || TageUeberFaelligkeit(aeltesteFaellig, heute) >= VerzugTage;

    /// <summary>Eine Aussetzung gilt bis einschließlich ihres letzten Tages; ohne Datum bis auf Weiteres.</summary>
    public static bool AussetzungGilt(DateOnly? bis, DateOnly heute) => bis is null || bis >= heute;

    public sealed record Lage(int FirmaId, int Rechnungen, string AeltesteRechnung, DateOnly? AeltesteFaellig, DateOnly? GemahntAm);

    /// <summary>
    /// Fasst die offenen Rechnungen je Firma zusammen: nur was über der Fälligkeit liegt oder
    /// gemahnt ist. <paramref name="gemahnt"/>: Rechnungsnummer → Tag der letzten Mahnung.
    /// </summary>
    public static List<Lage> JeFirma(IEnumerable<OffeneRechnung> offene, DateOnly heute,
        IReadOnlyDictionary<string, DateOnly>? gemahnt = null) =>
        offene
            .Where(r => r.FirmaId is not null && r.Offen > 0)
            .Select(r => (Rechnung: r, Mahnung: gemahnt is not null && gemahnt.TryGetValue(r.Nummer, out var tag) ? tag : (DateOnly?)null))
            .Where(x => x.Mahnung is not null || TageUeberFaelligkeit(x.Rechnung.Faellig, heute) > 0)
            .GroupBy(x => x.Rechnung.FirmaId!.Value)
            .Select(g =>
            {
                var aelteste = g.OrderBy(x => x.Rechnung.Faellig ?? DateOnly.MaxValue).ThenBy(x => x.Rechnung.Nummer, StringComparer.Ordinal).First();
                return new Lage(g.Key, g.Count(), aelteste.Rechnung.Nummer, aelteste.Rechnung.Faellig,
                    g.Max(x => x.Mahnung));
            })
            .ToList();
}
