using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Shared;

/// <summary>
/// Kasten „Status“ der Kundenakte (MP 02.12.2026): je Vorgang der aktuelle Stand,
/// Offenes zuerst, die Schritte neueste zuerst.
/// </summary>
public class AkteStatusTests
{
    private static int _id;

    private static AkteStatus.Schritt Schritt(string vorgang, string name, string tag, string text,
        AktivitaetsTyp typ = AktivitaetsTyp.Angebot) =>
        new(++_id, DateTime.Parse(tag), text, "Daniel Stauch", typ, vorgang, name);

    [Fact]
    public void JeVorgangEineZeile_MitDemJuengstenSchrittAlsStand()
    {
        var status = AkteStatus.Bilden(
        [
            Schritt("verkauf:1", "Verkauf S01194", "2026-10-01", "Angebot gesendet"),
            Schritt("verkauf:1", "Verkauf S01194", "2026-10-08", "Auftrag bestätigt"),
            Schritt("verkauf:1", "Verkauf S01194", "2026-10-20", "Rechnung gestellt", AktivitaetsTyp.Rechnung),
            Schritt("verkauf:1", "Verkauf S01194", "2026-11-03", "Rechnung bezahlt", AktivitaetsTyp.Rechnung),
        ]);

        var vorgang = Assert.Single(status);
        Assert.Equal("Verkauf S01194", vorgang.Name);
        Assert.Equal("Rechnung bezahlt", vorgang.Stand);
        Assert.False(vorgang.Offen);
        Assert.Equal(["Rechnung bezahlt", "Rechnung gestellt", "Auftrag bestätigt", "Angebot gesendet"],
            vorgang.Schritte.Select(s => s.Text));
    }

    [Fact]
    public void OffenesStehtOben_AuchWennEsAelterIst()
    {
        var status = AkteStatus.Bilden(
        [
            Schritt("verkauf:1", "Verkauf S01194", "2026-11-03", "Rechnung bezahlt", AktivitaetsTyp.Rechnung),
            Schritt("verkauf:2", "Verkauf S01250", "2026-09-15", "Angebot gesendet"),
            Schritt("rechnung:7", "Rechnung RE/2026/00012", "2026-08-01", "Rechnung gestellt", AktivitaetsTyp.Rechnung),
        ]);

        Assert.Equal(["Verkauf S01250", "Rechnung RE/2026/00012", "Verkauf S01194"], status.Select(v => v.Name));
        Assert.Equal([true, true, false], status.Select(v => v.Offen));
    }

    [Theory]
    // Angebot wartet auf den Kunden
    [InlineData("Angebot gesendet", AktivitaetsTyp.Angebot, true)]
    [InlineData("Angebot angelegt", AktivitaetsTyp.Angebot, true)]
    [InlineData("Erneuerungsangebot S01271 erstellt", AktivitaetsTyp.Angebot, true)]
    [InlineData("Upsell-Angebot S01300 erstellt", AktivitaetsTyp.Angebot, true)]
    [InlineData("Status: Angebot → Angebot gesendet", AktivitaetsTyp.Angebot, true)]
    // erledigt
    [InlineData("Auftrag bestätigt", AktivitaetsTyp.Angebot, false)]
    [InlineData("Status: Angebot gesendet → Verkaufsauftrag", AktivitaetsTyp.Angebot, false)]
    [InlineData("Status: Angebot → Storniert", AktivitaetsTyp.Angebot, false)]
    [InlineData("Erneuerung S01270 storniert", AktivitaetsTyp.Angebot, false)]
    // Rechnung wartet auf die Zahlung
    [InlineData("Rechnung gestellt", AktivitaetsTyp.Rechnung, true)]
    [InlineData("Rechnung bezahlt", AktivitaetsTyp.Rechnung, false)]
    // Verträge entscheidet der Vertragsstatus, nicht der Text
    [InlineData("Vertrag V00001 angelegt", AktivitaetsTyp.Vertrag, false)]
    public void IstOffen_NachDemLetztenSchritt(string text, AktivitaetsTyp typ, bool erwartet) =>
        Assert.Equal(erwartet, AkteStatus.IstOffen(text, typ));

    [Theory]
    [InlineData("Vertrag V00001: Entwurf → Aktiv", "Vertrag V00001", "Entwurf → Aktiv")]
    [InlineData("Vertrag V00001 angelegt", "Vertrag V00001", "angelegt")]
    [InlineData("Auftrag bestätigt", "Verkauf S01194", "Auftrag bestätigt")]
    [InlineData("Vertrag V00001", "Vertrag V00001", "Vertrag V00001")]
    public void Kurz_WiederholtDenNamenDesVorgangsNicht(string text, string name, string erwartet) =>
        Assert.Equal(erwartet, AkteStatus.Kurz(text, name));

    [Fact]
    public void StornierungNachNeuemAngebot_DerSpaetereSchrittGilt()
    {
        // Wie im Bild vom 02.12.2026: 12:32 erstellt, 12:33 storniert, 15:53 neues Angebot
        var status = AkteStatus.Bilden(
        [
            Schritt("abo:0", "Abo S01193", "2026-12-01T12:32", "Erneuerungsangebot S01270 erstellt"),
            Schritt("abo:0", "Abo S01193", "2026-12-01T12:33", "Erneuerung S01270 storniert"),
            Schritt("abo:0", "Abo S01193", "2026-12-01T15:53", "Erneuerungsangebot S01271 erstellt"),
        ]);

        var abo = Assert.Single(status);
        Assert.Equal("Erneuerungsangebot S01271 erstellt", abo.Stand);
        Assert.True(abo.Offen);
    }
}
