using Rausoft.Erp.Data;
using Rausoft.Erp.Domain.Shared;
using Rausoft.Erp.Domain.Vertrieb;
using Rausoft.Erp.Domain.Vorgaenge;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// Was an einer Verkaufschance festgehalten wird — gemeinsam für die Pipeline und für das Anlegen
/// eines Vorgangs, das eine Chance als gewonnen abschließt (MP 15.12.2026).
/// Aufruf vor dem Speichern; gespeichert wird beim Aufrufer.
/// </summary>
public static class VerkaufschancenProtokoll
{
    /// <summary>Zeile im Verlauf der Chance.</summary>
    public static void Vermerken(Verkaufschance chance, int? ich, string text) =>
        chance.Ereignisse.Add(new VerkaufschanceEreignis { Zeitpunkt = DateTime.UtcNow, MitarbeiterId = ich, Text = text });

    /// <summary>Meilenstein im Verlauf der Kundenakte (Schalter „Angebote &amp; Aufträge“) — nur mit zugeordnetem Kunden.</summary>
    public static void AkteEintrag(ErpDbContext db, Verkaufschance chance, int? ich, string betreff, string? inhalt)
    {
        if (chance.KundeId is not { } kundeId)
            return;
        db.Aktivitaeten.Add(new Aktivitaet
        {
            KundeId = kundeId,
            Typ = AktivitaetsTyp.Angebot,
            Stufe = AktivitaetsStufe.Meilenstein,
            Zeitpunkt = DateTime.UtcNow,
            MitarbeiterId = ich,
            Richtung = AktivitaetsRichtung.Intern,
            Betreff = betreff.Length <= 300 ? betreff : betreff[..300],
            Inhalt = inhalt,
            VerweisTyp = AktivitaetsVerweisTyp.Verkaufschance,
            VerweisId = chance.Id,
            StrangSchluessel = VerkaufschancenRegeln.StrangSchluessel(chance.Id),
            StrangName = VerkaufschancenRegeln.Bezug(chance.Titel),
            Bezug = VerkaufschancenRegeln.Bezug(chance.Titel),
        });
    }

    /// <summary>
    /// Schließt eine offene Chance als gewonnen ab und hält den Vorgang fest, mit dem sie
    /// abgearbeitet wird (<paramref name="vorgang"/> leer = bewusst ohne Vorgang).
    /// </summary>
    public static void Gewinnen(ErpDbContext db, Verkaufschance chance, int? ich, Vorgang? vorgang, bool vorgangNeu)
    {
        chance.Status = VerkaufschanceStatus.Gewonnen;
        chance.AbgeschlossenAm = DateTime.UtcNow;
        chance.VerlustGrund = null;
        (chance.ZurueckgestelltBis, chance.ZurueckgestelltGrund) = (null, null);
        chance.Vorgang = vorgang;
        var zusatz = vorgang is null ? "ohne Vorgang"
            : vorgangNeu ? $"Vorgang angelegt: {vorgang.Titel}" : $"Vorgang: {vorgang.Titel}";
        Vermerken(chance, ich, $"Gewonnen\n{zusatz}");
        AkteEintrag(db, chance, ich, $"Verkaufschance gewonnen: {chance.Titel}", vorgang is null ? null : zusatz);
    }

    /// <summary>Vorgang nachträglich an einer gewonnenen Chance setzen, wechseln oder lösen.</summary>
    public static void VorgangSetzen(Verkaufschance chance, int? ich, Vorgang? vorgang, bool vorgangNeu)
    {
        chance.Vorgang = vorgang;
        if (vorgang is null)
            chance.VorgangId = null;
        Vermerken(chance, ich, vorgang is null ? "Vorgang gelöst"
            : vorgangNeu ? $"Vorgang angelegt: {vorgang.Titel}" : $"Vorgang: {vorgang.Titel}");
    }
}
