namespace Rausoft.Erp.Domain.Subscriptions;

/// <summary>
/// Historie der Abos eines Kunden. Odoo legt für jede Erneuerung und jedes Upsell einen eigenen
/// Auftrag an, der auf seinen Vorgänger zeigt; das laufende Abo ist nur das letzte Glied. Hier
/// werden die Aufträge eines Kunden zu Ketten zusammengesetzt: Erstauftrag → Erneuerung →
/// Erneuerungsangebot …, je Station mit dem, was sich an den Lizenzen geändert hat.
/// Reine Auswertung beim Lesen — gespeichert wird nur, was der Abo-Import aus Odoo holt. Ohne Preise.
/// </summary>
public static class AboHistorie
{
    public enum Rolle
    {
        Erstauftrag,
        Erneuerung,
        Upsell,
    }

    public enum Zustand
    {
        /// <summary>Angebot in Odoo, noch nicht bestätigt (Entwurf oder gesendet).</summary>
        AngebotOffen,
        Storniert,
        Laufend,
        /// <summary>Durch eine Erneuerung abgelöst.</summary>
        Abgeloest,
        Beendet,
        /// <summary>Bestätigtes Upsell: seine Positionen sind ins laufende Abo übernommen.</summary>
        Uebernommen,
    }

    /// <summary>Unterschied einer Position zum Vorgänger; null = gab es dort nicht bzw. gibt es hier nicht mehr.</summary>
    public sealed record Aenderung(string Produkt, decimal? Vorher, decimal? Jetzt);

    public sealed record Station(Abo Abo, Rolle Rolle, Zustand Zustand, IReadOnlyList<Aenderung> Aenderungen);

    /// <param name="Stationen">Neueste zuerst.</param>
    public sealed record Kette(IReadOnlyList<Station> Stationen)
    {
        /// <summary>Das laufende Abo der Kette, falls eines läuft.</summary>
        public Station? Laufend => Stationen.FirstOrDefault(s => s.Zustand == Zustand.Laufend);

        public IEnumerable<Station> OffeneAngebote => Stationen.Where(s => s.Zustand == Zustand.AngebotOffen);
    }

    /// <summary>Setzt die Abos eines Kunden zu Ketten zusammen; Ketten mit laufendem Abo zuerst, dann die jüngsten.</summary>
    public static IReadOnlyList<Kette> Bilden(IEnumerable<Abo> abos)
    {
        var alle = abos.ToList();
        var nachOdooId = alle.Where(a => a.OdooId is not null)
            .GroupBy(a => a.OdooId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        return alle
            .GroupBy(a => Wurzel(a, nachOdooId))
            .Select(g => new Kette(g
                .OrderByDescending(Reihenfolge)
                .Select(a => new Station(a, RolleVon(a), ZustandVon(a), Aenderungen(a, nachOdooId)))
                .ToList()))
            .OrderByDescending(k => k.Laufend is not null)
            .ThenByDescending(k => Reihenfolge(k.Stationen[0].Abo))
            .ToList();
    }

    public static Rolle RolleVon(Abo abo) =>
        abo.OdooAboStatus == "7_upsell" ? Rolle.Upsell
        : abo.VorgaengerOdooId is null ? Rolle.Erstauftrag
        : Rolle.Erneuerung;

    public static Zustand ZustandVon(Abo abo) => abo.OdooStatus switch
    {
        "cancel" => Zustand.Storniert,
        "draft" or "sent" => Zustand.AngebotOffen,
        _ => abo.Status switch
        {
            AboStatus.Laufend => Zustand.Laufend,
            AboStatus.Abgeloest => Zustand.Abgeloest,
            AboStatus.Beendet => Zustand.Beendet,
            // Bestätigtes Upsell bleibt in Odoo als eigener Auftrag stehen, zählt aber nicht als Abo
            _ => abo.OdooAboStatus == "7_upsell" && abo.OdooStatus is not null ? Zustand.Uebernommen : Zustand.AngebotOffen,
        },
    };

    /// <summary>Odoo vergibt die Ids in der Reihenfolge des Anlegens — das ist die Reihenfolge der Historie.</summary>
    private static long Reihenfolge(Abo abo) => abo.OdooId ?? int.MaxValue + (long)abo.Id;

    /// <summary>
    /// Schlüssel der Kette: der Ursprungsauftrag laut Odoo, sonst der oberste erreichbare Vorgänger.
    /// Ein Abo ohne beides steht für sich.
    /// </summary>
    private static long Wurzel(Abo abo, Dictionary<int, Abo> nachOdooId)
    {
        var aktuell = abo;
        // Vorgänger hochlaufen; die Begrenzung schützt vor einem Kreis in den Odoo-Daten
        for (var schritt = 0; schritt < 200; schritt++)
        {
            if (aktuell.UrsprungOdooId is { } ursprung)
                return ursprung;
            if (aktuell.VorgaengerOdooId is not { } vorgaenger)
                break;
            if (!nachOdooId.TryGetValue(vorgaenger, out var davor))
                return vorgaenger;
            aktuell = davor;
        }
        return aktuell.OdooId ?? -(long)aktuell.Id;
    }

    /// <summary>
    /// Was sich gegenüber dem Vorgänger geändert hat. Beim Upsell sind die eigenen Positionen der
    /// Zuwachs; beim Erstauftrag gibt es nichts zu vergleichen.
    /// </summary>
    private static IReadOnlyList<Aenderung> Aenderungen(Abo abo, Dictionary<int, Abo> nachOdooId)
    {
        if (abo.VorgaengerOdooId is not { } vorgaengerId)
            return [];
        var hier = Mengen(abo);
        if (RolleVon(abo) == Rolle.Upsell)
            return hier.OrderBy(p => p.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => new Aenderung(p.Key, null, p.Value)).ToList();
        if (!nachOdooId.TryGetValue(vorgaengerId, out var vorgaenger))
            return [];

        var davor = Mengen(vorgaenger);
        return hier.Keys.Union(davor.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(produkt => new Aenderung(produkt,
                davor.TryGetValue(produkt, out var alt) ? alt : null,
                hier.TryGetValue(produkt, out var neu) ? neu : null))
            .Where(a => a.Vorher != a.Jetzt)
            .OrderBy(a => a.Produkt, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static Dictionary<string, decimal> Mengen(Abo abo) =>
        abo.Positionen.GroupBy(p => p.Produkt.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Menge), StringComparer.OrdinalIgnoreCase);
}
