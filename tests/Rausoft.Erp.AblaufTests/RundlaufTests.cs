using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Rausoft.Erp.Dtos;

namespace Rausoft.Erp.AblaufTests;

/// <summary>
/// Der Rundlauf vom ersten Kontakt bis zur Rechnung, über die Schnittstelle der API:
/// Website-Anfrage einfügen → Kunde erkennen und zuordnen → Verkaufschance → Aufgabe → gesendete
/// E-Mail mit Vorlage schiebt die Stufe weiter → Angebot → Bestellung und Abo → Vorgang (damit ist
/// die Verkaufschance gewonnen, die Schritte werden Aufgaben der Bereiche) → Rechnung. Unterwegs
/// wird geprüft, was in der Kundenakte davon zu sehen ist: Lage, Verlauf, Aufgaben.
/// <para>
/// Ohne Odoo, ohne Postfach: Der Kunde steht schon im Bestand (einen Kunden legt die Kundenzentrale
/// selbst nicht an — er kommt aus Odoo), und „gesendet“ meldet der Test so, wie es der Browser nach
/// dem Senden über Outlook tut. Erfundene Angaben.
/// </para>
/// </summary>
[Collection(AblaufSammlung.Name)]
public class RundlaufTests(Testumgebung t)
{
    private const string AnfrageMail = "erika.beispiel@rundlauf-consult.example";

    /// <summary>So kommt die Mail des Website-Formulars an — der Text wird in „Anfragen“ eingefügt.</summary>
    private const string AnfrageText = """
        Von: ID.prove Website DE <vertrieb@idprove.example>
        Gesendet: Donnerstag, 12. November 2026 15:44
        Betreff: Bitte INFOMAPPE versenden!

        Es wurde eine INFOMAPPE auf idprove.de angefordert. Bitte nach Prüfung (Freemailer/Wettbewerb) versenden!
        Name: Erika Beispiel
        Firmen E-Mail: erika.beispiel@rundlauf-consult.example
        Firma: Rundlauf Consult GmbH
        Telefon: 0151 0000000
        Datenschutzerklärung: on
        utm_source: google

        ---

        Datum: 12. November 2026
        Zeit: 15:43
        """;

    private static readonly DateOnly Heute = DateOnly.FromDateTime(DateTime.Now);

    private Task<JsonElement> JsonAsync(string adresse) => t.HoleAsync<JsonElement>(adresse);

    private async Task<List<string>> VerlaufAsync(int kunde) =>
        (await JsonAsync($"api/kunden/{kunde}/verlauf?kategorien=Notizen,EMails,Verkauf,Meilensteine")).EnumerateArray()
        .Select(e => e.GetProperty("betreff").GetString() ?? "").ToList();

    private async Task<List<(string Bereich, string Was)>> LageAsync(int kunde) =>
        (await JsonAsync($"api/kunden/{kunde}/lage")).EnumerateArray()
        .Select(z => (z.GetProperty("bereich").GetString() ?? "", z.GetProperty("was").GetString() ?? "")).ToList();

    [Fact]
    public async Task Von_der_Website_Anfrage_bis_zur_Rechnung()
    {
        // --- Vorbereitung: Ich bin Vertrieb mit echter Adresse (im Testsystem gehen Mails nur an mich selbst) ---
        var pipeline = await t.HoleAsync<PipelineUebersicht>("api/verkaufschancen");
        var ich = pipeline.IchId!.Value;
        const string meineAdresse = "vertrieb.test@rausoft.example";
        await t.SendeAsync(HttpMethod.Put, $"api/mitarbeiter/{ich}",
            new MitarbeiterAendern("Entwicklung (lokal)", meineAdresse, ["Admin", "Vertrieb"], true, null, "Vertrieb"));
        var neu = pipeline.Stufen.Single(s => s.Name == "Neu");
        var qualifiziert = pipeline.Stufen.Single(s => s.Name == "Qualifiziert");

        // Der Kunde steht schon im Bestand — mit der Adresse, von der gleich die Anfrage kommt
        var kunde = await t.KundeAnlegenAsync("Rundlauf Consult GmbH", rechnungsMail: AnfrageMail);

        // --- 1 · Website-Anfrage: Text einfügen, auslesen — der Kunde wird über die E-Mail-Adresse erkannt ---
        var vorschlag = await t.SendeAsync<AnfrageVorschlag>(HttpMethod.Post, "api/anfragen/auslesen", new AnfrageAuslesen(AnfrageText));
        Assert.Equal(("Infomappe", "Rundlauf Consult GmbH", AnfrageMail), (vorschlag.Formular, vorschlag.Firma, vorschlag.EMail));
        Assert.Contains(vorschlag.Dubletten, d => d.KundeId == kunde && d.Uebereinstimmung == 100);

        // Speichern und zuordnen; dieselbe Anfrage ein zweites Mal wird abgewiesen
        var anfrage = await t.SendeAsync<AnfrageEintrag>(HttpMethod.Post, "api/anfragen", new AnfrageSpeichern(AnfrageText, kunde));
        Assert.Equal(kunde, anfrage.KundeId);
        var doppelt = await t.Api.PostAsJsonAsync("api/anfragen", new AnfrageSpeichern(AnfrageText, kunde));
        Assert.Equal(HttpStatusCode.Conflict, doppelt.StatusCode);
        Assert.Contains("Website-Anfrage: Infomappe", await VerlaufAsync(kunde));

        // --- 2 · Verkaufschance aus der Anfrage: Titel, Kunde und Kontakt kommen mit, sie steht in der ersten Stufe ---
        var chanceId = await t.SendeAsync<int>(HttpMethod.Post, "api/verkaufschancen",
            new VerkaufschanceSpeichern(null, null, null, null, null, null, null, null, null, anfrage.Id));
        var chance = await t.HoleAsync<VerkaufschanceDetail>($"api/verkaufschancen/{chanceId}");
        Assert.Equal(("Infomappe – Rundlauf Consult GmbH", kunde, neu.Id, "offen", AnfrageMail),
            (chance.Titel, chance.KundeId!.Value, chance.StufeId, chance.Status, chance.Email));
        var nochmal = await t.Api.PostAsJsonAsync("api/verkaufschancen",
            new VerkaufschanceSpeichern(null, null, null, null, null, null, null, null, null, anfrage.Id));
        Assert.Equal(HttpStatusCode.Conflict, nochmal.StatusCode);

        // In der Kundenakte: Lage „Vertrieb“ nennt die Chance, der Verlauf den Meilenstein
        Assert.Contains(await LageAsync(kunde), z => z.Bereich == "Vertrieb" && z.Was.Contains("Verkaufschance (Neu)"));
        Assert.Contains(await VerlaufAsync(kunde), b => b.StartsWith("Verkaufschance angelegt"));

        // --- 3 · Aufgabe als nächster Schritt: steht an der Chance, in „Meine Aufgaben“ und in der Akte ---
        var aufgabeId = await t.SendeAsync<int>(HttpMethod.Post, $"api/verkaufschancen/{chanceId}/aufgaben",
            new AufgabeAnlegen("Infomappe nachfassen", "Anruf", Heute.AddDays(3), ich, null, null, null, null));
        chance = await t.HoleAsync<VerkaufschanceDetail>($"api/verkaufschancen/{chanceId}");
        Assert.Equal("Infomappe nachfassen", Assert.Single(chance.Aufgaben).Titel);
        var meine = await JsonAsync("api/aufgaben?sicht=meine");
        Assert.Contains(meine.GetProperty("aufgaben").EnumerateArray(),
            a => a.GetProperty("id").GetInt32() == aufgabeId && a.GetProperty("verkaufschanceId").GetInt32() == chanceId);
        Assert.Contains(await LageAsync(kunde), z => z.Was.Contains("Infomappe nachfassen"));

        // --- 4 · E-Mail mit Vorlage: Die Vorlage ist Auslöser der Stufe „Qualifiziert“ — nach dem Senden rückt die Chance vor ---
        var baustein = (await t.SendeAsync<JsonElement>(HttpMethod.Post, "api/textbausteine",
            new TextbausteinSpeichern("Infomappe versenden", "Ihre Infomappe", "<p>Guten Tag, anbei die Infomappe.</p>", null, true)));
        var bausteinId = baustein.ValueKind == JsonValueKind.Number ? baustein.GetInt32() : baustein.GetProperty("id").GetInt32();
        await t.SendeAsync(HttpMethod.Put, $"api/verkaufschancen/stufen/{qualifiziert.Id}/ausloeser", new VerkaufsStufeAusloeser([bausteinId], false));

        // Zusammenstellen zeigt: Im Testsystem geht die Mail an mich statt an den Kunden
        var mail = await t.SendeAsync<MailFertig>(HttpMethod.Post, "api/mail/zusammenstellen",
            new MailZusammenstellen(kunde, null, bausteinId, AnfrageMail, null, null, null, false, chanceId));
        Assert.Equal(meineAdresse, Assert.Single(mail.An));
        // „Gesendet“ meldet sonst der Browser, nachdem Outlook die Mail verschickt hat
        await t.SendeAsync(HttpMethod.Post, "api/mail/ausgang",
            new MailAngelegt(kunde, null, bausteinId, mail.An, null, mail.Betreff, mail.Html, null, "rundlauf-test-1", null, true, null, chanceId));
        chance = await t.HoleAsync<VerkaufschanceDetail>($"api/verkaufschancen/{chanceId}");
        Assert.Equal(qualifiziert.Id, chance.StufeId);
        Assert.Contains(chance.Verlauf, e => e.Text.Contains("Infomappe versenden") && e.Text.Contains("(automatisch)"));
        Assert.Contains(await LageAsync(kunde), z => z.Was.Contains("Verkaufschance (Qualifiziert)"));
        Assert.Contains("Ihre Infomappe", await VerlaufAsync(kunde));

        // Aufgabe erledigen — auch das steht im Verlauf der Akte
        await t.SendeAsync(HttpMethod.Put, $"api/kunden/aufgaben/{aufgabeId}/erledigt", new ErledigtSetzen(true));
        Assert.Contains("Aufgabe erledigt: Infomappe nachfassen", await VerlaufAsync(kunde));

        // --- 5 · Angebot zur Verkaufschance, Bestellung: Es entsteht das Abo ---
        var angebotId = await t.SendeAsync<int>(HttpMethod.Post, "api/eigene-angebote", new AngebotAnlegen(kunde, chanceId, null));
        var angebot = await t.HoleAsync<AngebotDetail>($"api/eigene-angebote/{angebotId}");
        Assert.Equal(chanceId, angebot.VerkaufschanceId);
        await t.SendeAsync(HttpMethod.Put, $"api/eigene-angebote/{angebotId}", new AngebotSpeichern(
            "de", angebot.Angebotsdatum, angebot.GueltigBis, angebot.VerkaeuferId, null, 15, "inland", "monat", false, null,
            [new(null, "Lizenz", null, 1, 100m, false, null), new(null, "Schulung", null, 1, 500m, true, null)]));
        var abo = await t.SendeAsync<int>(HttpMethod.Post, $"api/eigene-angebote/{angebotId}/bestellt", new AngebotBestellt("PO-RUND", false, "automatisch", Heute));
        Assert.True(abo > 0);

        // --- 6 · Vorgang „Neue Bestellung“ aus der Verkaufschance: Sie ist damit gewonnen, die Schritte sind Aufgaben der Bereiche ---
        await t.Api.PostAsync("api/vorgangstypen/standard", null);      // legt die Standardtypen an, falls es noch keine gibt
        var typen = await JsonAsync("api/vorgangstypen");
        var typListe = typen.ValueKind == JsonValueKind.Array ? typen : typen.GetProperty("typen");
        var typ = typListe.EnumerateArray().First(x => x.GetProperty("name").GetString() == "Neue Bestellung");
        var vorgang = await t.SendeAsync<JsonElement>(HttpMethod.Post, "api/vorgaenge",
            new VorgangAnlegen(kunde, typ.GetProperty("id").GetInt32(), null, null, Heute, null, null, null, chanceId));
        chance = await t.HoleAsync<VerkaufschanceDetail>($"api/verkaufschancen/{chanceId}");
        Assert.Equal("gewonnen", chance.Status);
        Assert.NotNull(chance.VorgangId);
        Assert.Contains(await VerlaufAsync(kunde), b => b.StartsWith("Verkaufschance gewonnen"));
        var aufgaben = (await JsonAsync($"api/kunden/{kunde}/aufgaben")).EnumerateArray().ToList();
        Assert.Contains(aufgaben, a => !a.GetProperty("erledigt").GetBoolean());
        // Die Lage zeigt jetzt, welcher Bereich am Zug ist — die Chance ist nicht mehr „offen“
        var lage = await LageAsync(kunde);
        Assert.DoesNotContain(lage, z => z.Was.Contains("Verkaufschance ("));
        Assert.Contains(lage, z => z.Was.Contains("Aufgabe"));
        Assert.True(vorgang.ValueKind != JsonValueKind.Undefined);

        // --- 7 · Rechnungslauf: die erste Rechnung zum Abo, mit Bestellnummer ---
        var lauf = await t.SendeAsync<int>(HttpMethod.Post, "api/rechnungslauf", new RechnungslaufStarten(Heute));
        await t.SendeAsync(HttpMethod.Post, $"api/rechnungslauf/{lauf}/festschreiben");
        var rechnung = Assert.Single(await t.HoleAsync<List<RechnungKurz>>($"api/rechnungen?kundeId={kunde}"));
        Assert.Equal((1700m, "PO-RUND", true), (rechnung.Netto, rechnung.Bestellnummer, rechnung.Festgeschrieben));
        Assert.StartsWith("PROBE-", rechnung.Kennung);
    }
}
