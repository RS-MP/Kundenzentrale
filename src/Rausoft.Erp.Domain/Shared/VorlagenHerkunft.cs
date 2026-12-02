namespace Rausoft.Erp.Domain.Shared;

/// <summary>Woher eine Odoo-Mailvorlage stammt — entscheidet, ob sie Textbaustein wird.</summary>
public enum VorlagenHerkunft
{
    /// <summary>Odoo gibt die Herkunft nicht heraus — die Vorlage wird wie bisher übernommen.</summary>
    Unbekannt = 0,

    /// <summary>Bei rausoft angelegt: Odoo führt sie unter keinem seiner Module.</summary>
    Eigen = 1,

    /// <summary>Mit einem Odoo-Modul ausgeliefert, aber zuletzt von einem Menschen geändert.</summary>
    Angepasst = 2,

    /// <summary>Mit einem Odoo-Modul ausgeliefert und nie von einem Menschen angefasst.</summary>
    System = 3,
}

/// <summary>
/// Was Odoo über die Herkunft einer Mailvorlage weiß.
/// </summary>
/// <param name="Lesbar">Falsch, wenn der Odoo-Benutzer der Anbindung die Herkunft nicht lesen darf (Modell ir.model.data).</param>
/// <param name="Modul">Modul aus der externen Kennung der Vorlage (ir.model.data); leer = ohne Kennung.</param>
/// <param name="GeaendertVonId">Odoo-Benutzer der letzten Änderung (write_uid).</param>
/// <param name="GeaendertVon">Sein Name, für die Begründung.</param>
/// <param name="SystemBenutzerId">Der Odoo-Systembenutzer (OdooBot), über seine externe Kennung gesucht — keine feste Nummer.</param>
public sealed record OdooVorlagenHerkunft(bool Lesbar, string? Modul, int? GeaendertVonId, string? GeaendertVon, int? SystemBenutzerId);

/// <summary>
/// Regel „eigene Vorlage“ (Entscheidung MP 02.12.2026): Textbaustein wird nur, was rausoft
/// selbst angelegt oder verändert hat. Odoo liefert mit seinen Modulen Dutzende Vorlagen aus
/// (Kalender, Gamification, Zwei-Faktor-Anmeldung …), die niemand als Kundenmail braucht.
/// <list type="bullet">
/// <item>Ohne Modul-Kennung: bei rausoft angelegt.</item>
/// <item>Mit Modul-Kennung, zuletzt von einem Menschen geändert: angepasste Odoo-Vorlage
/// (z. B. „Rechnung: Versand“) — bleibt.</item>
/// <item>Mit Modul-Kennung, zuletzt vom Odoo-Systembenutzer geschrieben: Systemvorlage — fällt weg.</item>
/// </list>
/// Reine Regel, ohne Odoo prüfbar.
/// </summary>
public static class VorlagenHerkunftRegel
{
    /// <summary>
    /// Kennungen, die Odoo vergibt, wenn ein Datensatz von Hand entstanden ist und erst später
    /// eine externe Kennung bekam (Export, Import, Studio) — kein ausgeliefertes Modul.
    /// </summary>
    private static readonly HashSet<string> KeinModul = new(StringComparer.OrdinalIgnoreCase)
    {
        "__export__", "__import__", "__custom__", "studio_customization",
    };

    /// <summary>Das ausgelieferte Modul unter mehreren Kennungen einer Vorlage; leer, wenn es keines gibt.</summary>
    public static string? MassgeblichesModul(IEnumerable<string?> module) =>
        module.Select(m => m?.Trim()).FirstOrDefault(m => !string.IsNullOrEmpty(m) && !KeinModul.Contains(m));

    public sealed record Urteil(VorlagenHerkunft Herkunft, string Grund)
    {
        /// <summary>Nur eine erkannte Systemvorlage fällt weg; im Zweifel bleibt die Vorlage.</summary>
        public bool Bleibt => Herkunft != VorlagenHerkunft.System;
    }

    public static Urteil Bestimmen(OdooVorlagenHerkunft h)
    {
        if (!h.Lesbar)
            return new(VorlagenHerkunft.Unbekannt, "Odoo gibt die Herkunft nicht heraus");
        var modul = h.Modul?.Trim();
        if (string.IsNullOrEmpty(modul) || KeinModul.Contains(modul))
            return new(VorlagenHerkunft.Eigen, "bei euch angelegt");
        if (h.SystemBenutzerId is null || h.GeaendertVonId is null)
            return new(VorlagenHerkunft.Unbekannt, $"Odoo-Vorlage (Modul {modul}); wer sie zuletzt geändert hat, ist nicht lesbar");
        return h.GeaendertVonId == h.SystemBenutzerId
            ? new(VorlagenHerkunft.System, $"Odoo-Vorlage (Modul {modul}), unverändert")
            : new(VorlagenHerkunft.Angepasst, string.IsNullOrWhiteSpace(h.GeaendertVon)
                ? $"Odoo-Vorlage (Modul {modul}), von euch geändert"
                : $"Odoo-Vorlage (Modul {modul}), zuletzt geändert von {h.GeaendertVon.Trim()}");
    }

    public static string Text(VorlagenHerkunft herkunft) => herkunft switch
    {
        VorlagenHerkunft.Eigen => "eigen",
        VorlagenHerkunft.Angepasst => "angepasst",
        VorlagenHerkunft.System => "system",
        _ => "unbekannt",
    };
}
