using Rausoft.Erp.Domain.Subscriptions;
using Rausoft.Erp.OdooImport;

namespace Rausoft.Erp.Tests.Subscriptions;

/// <summary>
/// Historie der Abos (MP 02.12.2026): Odoo führt jede Erneuerung als eigenen Auftrag. Die Kette
/// entsteht aus Vorgänger (subscription_id) und Ursprung (origin_order_id).
/// </summary>
public class AboHistorieTests
{
    private static int _id;

    private static Abo Abo(int odooId, string nummer, AboStatus status, string? odooStatus = "sale",
        string? aboZustand = "3_progress", int? vorgaenger = null, int? ursprung = null,
        params (string Produkt, decimal Menge)[] positionen) => new()
    {
        Id = ++_id, KundeId = 1, Nummer = nummer, OdooId = odooId, Status = status,
        OdooStatus = odooStatus, OdooAboStatus = aboZustand,
        VorgaengerOdooId = vorgaenger, UrsprungOdooId = ursprung,
        Positionen = positionen.Select(p => new AboPosition { Produkt = p.Produkt, Menge = p.Menge }).ToList(),
    };

    /// <summary>Wie im Bild vom 02.12.2026: laufendes Abo, ein storniertes und ein offenes Erneuerungsangebot.</summary>
    private static List<Abo> Beispiel() =>
    [
        Abo(100, "S01000", AboStatus.Abgeloest, aboZustand: "5_renewed", positionen: [("Sanktionslistenprüfung", 1), ("Benutzer", 5)]),
        Abo(193, "S01193", AboStatus.Laufend, vorgaenger: 100, ursprung: 100, positionen: [("Sanktionslistenprüfung", 1), ("Benutzer", 10)]),
        Abo(270, "S01270", AboStatus.Entwurf, odooStatus: "cancel", aboZustand: "2_renewal", vorgaenger: 193, ursprung: 100,
            positionen: [("Sanktionslistenprüfung", 1), ("Benutzer", 10)]),
        Abo(271, "S01271", AboStatus.Entwurf, odooStatus: "draft", aboZustand: "2_renewal", vorgaenger: 193, ursprung: 100,
            positionen: [("Sanktionslistenprüfung", 1), ("Benutzer", 10), ("Modul Dual-Use", 1)]),
    ];

    [Fact]
    public void Erneuerungen_BildenEineKette_NeuesteZuerst()
    {
        var ketten = AboHistorie.Bilden(Beispiel());

        var kette = Assert.Single(ketten);
        Assert.Equal(["S01271", "S01270", "S01193", "S01000"], kette.Stationen.Select(s => s.Abo.Nummer));
        Assert.Equal("S01193", kette.Laufend?.Abo.Nummer);
    }

    [Fact]
    public void Erneuerungsangebot_IstOffenesAngebot_StorniertesNicht()
    {
        var kette = AboHistorie.Bilden(Beispiel())[0];

        var offen = Assert.Single(kette.OffeneAngebote);
        Assert.Equal("S01271", offen.Abo.Nummer);
        Assert.Equal(AboHistorie.Rolle.Erneuerung, offen.Rolle);
        Assert.Equal(AboHistorie.Zustand.Storniert, kette.Stationen.Single(s => s.Abo.Nummer == "S01270").Zustand);
        Assert.Equal(AboHistorie.Zustand.Abgeloest, kette.Stationen[^1].Zustand);
        Assert.Equal(AboHistorie.Rolle.Erstauftrag, kette.Stationen[^1].Rolle);
    }

    [Fact]
    public void Aenderungen_ZeigenNurDenUnterschiedZumVorgaenger()
    {
        var kette = AboHistorie.Bilden(Beispiel())[0];

        // Erneuerung S01193: 5 → 10 Benutzer, sonst gleich
        var erneuerung = kette.Stationen.Single(s => s.Abo.Nummer == "S01193");
        Assert.Equal([new AboHistorie.Aenderung("Benutzer", 5, 10)], erneuerung.Aenderungen);
        // Angebot S01271: ein Modul dazu
        var angebot = kette.Stationen.Single(s => s.Abo.Nummer == "S01271");
        Assert.Equal([new AboHistorie.Aenderung("Modul Dual-Use", null, 1)], angebot.Aenderungen);
        // Unverändert erneuert und Erstauftrag: nichts
        Assert.Empty(kette.Stationen.Single(s => s.Abo.Nummer == "S01270").Aenderungen);
        Assert.Empty(kette.Stationen[^1].Aenderungen);
    }

    [Fact]
    public void EntfallenePosition_StehtAlsAenderung()
    {
        var kette = Assert.Single(AboHistorie.Bilden(
        [
            Abo(1, "S00001", AboStatus.Abgeloest, aboZustand: "5_renewed", positionen: [("Benutzer", 5), ("Schulung", 1)]),
            Abo(2, "S00002", AboStatus.Laufend, vorgaenger: 1, ursprung: 1, positionen: [("Benutzer", 5)]),
        ]));

        Assert.Equal([new AboHistorie.Aenderung("Schulung", 1, null)], kette.Stationen[0].Aenderungen);
    }

    [Fact]
    public void Upsell_ZeigtSeinePositionenAlsZuwachs_UndIstKeinEigenesAbo()
    {
        var kette = Assert.Single(AboHistorie.Bilden(
        [
            Abo(1, "S00001", AboStatus.Laufend, positionen: [("Benutzer", 5)]),
            Abo(2, "S00002", AboStatus.Entwurf, odooStatus: "sale", aboZustand: "7_upsell", vorgaenger: 1, ursprung: 1,
                positionen: [("Benutzer", 3)]),
        ]));

        var upsell = kette.Stationen[0];
        Assert.Equal(AboHistorie.Rolle.Upsell, upsell.Rolle);
        Assert.Equal(AboHistorie.Zustand.Uebernommen, upsell.Zustand);
        Assert.Equal([new AboHistorie.Aenderung("Benutzer", null, 3)], upsell.Aenderungen);
        Assert.Equal("S00001", kette.Laufend?.Abo.Nummer);
    }

    [Fact]
    public void ZweiUnabhaengigeAbos_SindZweiKetten_LaufendesZuerst()
    {
        var ketten = AboHistorie.Bilden(
        [
            Abo(10, "S00010", AboStatus.Beendet, aboZustand: "6_churn"),
            Abo(20, "S00020", AboStatus.Laufend),
            Abo(30, "S00030", AboStatus.Entwurf, odooStatus: "sent", aboZustand: "1_draft"),
        ]);

        Assert.Equal(3, ketten.Count);
        Assert.Equal("S00020", ketten[0].Stationen[0].Abo.Nummer);
        Assert.Equal(AboHistorie.Zustand.AngebotOffen, ketten.Single(k => k.Stationen[0].Abo.Nummer == "S00030").Stationen[0].Zustand);
    }

    [Fact]
    public void OhneUrsprung_HaeltDerVorgaengerDieKetteZusammen()
    {
        // Ältere Odoo-Stände füllen origin_order_id nicht durchgehend
        var ketten = AboHistorie.Bilden(
        [
            Abo(1, "S00001", AboStatus.Abgeloest, aboZustand: "5_renewed"),
            Abo(2, "S00002", AboStatus.Abgeloest, aboZustand: "5_renewed", vorgaenger: 1),
            Abo(3, "S00003", AboStatus.Laufend, vorgaenger: 2),
        ]);

        Assert.Equal(["S00003", "S00002", "S00001"], Assert.Single(ketten).Stationen.Select(s => s.Abo.Nummer));
    }

    [Fact]
    public void NochNichtNachgelesen_JedesAboStehtFuerSich_WieBisher()
    {
        // Vor dem ersten Import mit Historie fehlen Auftragsstatus und Vorgänger
        var ketten = AboHistorie.Bilden(
        [
            Abo(1, "S00001", AboStatus.Abgeloest, odooStatus: null, aboZustand: null),
            Abo(2, "S00002", AboStatus.Laufend, odooStatus: null, aboZustand: null),
        ]);

        Assert.Equal(2, ketten.Count);
        Assert.Equal(AboHistorie.Zustand.Laufend, ketten[0].Stationen[0].Zustand);
        Assert.Equal(AboHistorie.Zustand.Abgeloest, ketten[1].Stationen[0].Zustand);
    }

    [Fact]
    public void KreisInDenDaten_BrichtNichtAb()
    {
        var ketten = AboHistorie.Bilden(
        [
            Abo(1, "S00001", AboStatus.Abgeloest, vorgaenger: 2),
            Abo(2, "S00002", AboStatus.Laufend, vorgaenger: 1),
        ]);

        Assert.Equal(2, ketten.Sum(k => k.Stationen.Count));
    }

    [Theory]
    // Angebot in Odoo ist nie ein laufendes Abo — auch nicht das Erneuerungsangebot
    [InlineData("draft", "2_renewal", AboStatus.Entwurf)]
    [InlineData("sent", "2_renewal", AboStatus.Entwurf)]
    [InlineData("draft", "1_draft", AboStatus.Entwurf)]
    [InlineData("draft", "7_upsell", AboStatus.Entwurf)]
    // storniert
    [InlineData("cancel", "2_renewal", AboStatus.Entwurf)]
    [InlineData("cancel", null, AboStatus.Entwurf)]
    [InlineData("cancel", "3_progress", AboStatus.Beendet)]
    // bestätigt: wie bisher nach dem Abo-Zustand
    [InlineData("sale", "3_progress", AboStatus.Laufend)]
    [InlineData("sale", "5_renewed", AboStatus.Abgeloest)]
    [InlineData("sale", "6_churn", AboStatus.Beendet)]
    [InlineData("sale", "7_upsell", AboStatus.Entwurf)]
    // ohne Auftragsstatus (Felder nicht lesbar): unverändert die alte Zuordnung
    [InlineData(null, "2_renewal", AboStatus.Laufend)]
    [InlineData(null, "3_progress", AboStatus.Laufend)]
    [InlineData(null, null, AboStatus.Entwurf)]
    public void Status_AusAuftragsstatusUndAboZustand(string? auftragsStatus, string? aboZustand, AboStatus erwartet) =>
        Assert.Equal(erwartet, AboImporter.Status(auftragsStatus, aboZustand));
}
