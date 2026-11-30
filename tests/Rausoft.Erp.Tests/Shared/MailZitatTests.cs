using Rausoft.Erp.Domain.Shared;

namespace Rausoft.Erp.Tests.Shared;

/// <summary>
/// Zitierter Verlauf in E-Mails: Eingeklappt wird nur, was nachweislich schon in einem
/// früheren Eintrag der Akte steht. Entscheidend ist, was NICHT verschwinden darf — eine
/// zitierte Mail, die nie abgelegt wurde, und Antworten, die der Kunde in unseren alten
/// Text hineingeschrieben hat. Erfundene Daten.
/// </summary>
public class MailZitatTests
{
    private static readonly DateTime Tag = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    private const string Angebot =
        "Guten Tag Frau Beispiel,\n" +
        "anbei erhalten Sie unser Angebot über 25 Lizenzen.\n" +
        "Die Lieferung ist in der Kalenderwoche 48 möglich.\n" +
        "Passt Ihnen ein Termin am Donnerstag?\n" +
        "Mit freundlichen Grüßen\n" +
        "Max Vertrieb\n" +
        "+49 7000 12 345-11\n" +
        "Muster Software GmbH | Beispielweg 1 | 70000 Musterstadt";

    private const string OutlookKopf =
        "Von: Max Vertrieb <max@firma.example>\n" +
        "Gesendet: Montag, 2. November 2026 10:00\n" +
        "An: Erika Beispiel <erika@muster.example>\n" +
        "Betreff: Angebot Lizenzen\n";

    private const string Antwort =
        "Hallo Herr Vertrieb,\n" +
        "Donnerstag passt, bitte um 10 Uhr.\n" +
        "Viele Grüße\n" +
        "Erika Beispiel\n";

    private static MailZitat.Bestand Bestand(params string[] inhalte) =>
        new(inhalte.Select((text, i) => new MailZitat.Mail(i + 1, Tag.AddHours(i), text)));

    [Fact]
    public void MailOhneZitatBleibtWieSieIst()
    {
        Assert.Equal(-1, MailZitat.Beginn(Angebot));
        Assert.Equal(-1, MailZitat.Beginn(null));
        Assert.Null(Bestand(Angebot).Zerlegen(1));
    }

    [Fact]
    public void OutlookAntwortZeigtNurDenNeuenTeil()
    {
        var mail = Antwort + OutlookKopf + Angebot;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(Antwort, mail[..z.Ab]);
        Assert.Equal(1, z.FruehereMails);
        Assert.Null(z.NurHier); // alles Zitierte steht schon in der Akte
        Assert.Equal(z.Ab, MailZitat.Beginn(mail));
    }

    [Fact]
    public void TrennlinieUeberDemKopfGehoertZumZitat()
    {
        var mail = Antwort + "________________________________\n" + OutlookKopf + Angebot;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(Antwort, mail[..z.Ab]);
    }

    [Fact]
    public void SchriebZeileAuchUmgebrochenUndAndererZeilenumbruchImZitat()
    {
        // Gmail bricht die Absenderzeile um und die Telefonnummer der Signatur anders als das Original
        var zitat = Angebot.Replace("+49 7000 12 345-11", "+49\n 7000 12 345-11");
        var mail = Antwort + "Am Mo., 2. Nov. 2026 um 10:00 Uhr schrieb Max Vertrieb <\nmax@firma.example>:\n" + zitat;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(Antwort, mail[..z.Ab]);
        Assert.Null(z.NurHier);
    }

    [Fact]
    public void LangerWechselZaehltDieFrueherenMails()
    {
        var zweite = Antwort + OutlookKopf + Angebot;
        var dritteEigen = "Hallo Frau Beispiel,\n10 Uhr ist eingetragen, die Einladung folgt.\nMax Vertrieb\n";
        var dritte = dritteEigen
            + "-----Ursprüngliche Nachricht-----\nVon: Erika Beispiel <erika@muster.example>\nGesendet: Montag, 2. November 2026 11:00\nAn: Max Vertrieb\nBetreff: AW: Angebot Lizenzen\n"
            + zweite;
        var z = Bestand(Angebot, zweite, dritte).Zerlegen(3);

        Assert.NotNull(z);
        Assert.Equal(dritteEigen, dritte[..z.Ab]);
        Assert.Equal(2, z.FruehereMails);
        Assert.Null(z.NurHier);
    }

    [Fact]
    public void ZitierteMailDieNieAbgelegtWurdeBleibtSichtbar()
    {
        // Die Akte kennt nur die Antwort — das zitierte Angebot wurde nie abgelegt
        var mail = Antwort + OutlookKopf + Angebot;

        Assert.Null(Bestand(mail).Zerlegen(1));
    }

    [Fact]
    public void BeimErstenMalSichtbarDanachEingeklappt()
    {
        // Das Angebot liegt nicht einzeln in der Akte, steht aber als Zitat in der ersten Antwort:
        // dort bleibt es offen, in der nächsten Mail des Wechsels ist es bekannt
        var zweite = Antwort + OutlookKopf + Angebot;
        var dritte = "Einladung ist raus.\nMax Vertrieb\n"
            + "Von: Erika Beispiel <erika@muster.example>\nGesendet: Montag, 2. November 2026 11:00\nBetreff: AW: Angebot Lizenzen\n"
            + zweite;
        var bestand = Bestand(zweite, dritte);

        Assert.Null(bestand.Zerlegen(1));
        var z = bestand.Zerlegen(2);
        Assert.NotNull(z);
        Assert.Equal(2, z.FruehereMails);
        Assert.Null(z.NurHier);
    }

    [Fact]
    public void AntwortImAltenTextBleibtSichtbar()
    {
        // Der Kunde schreibt „siehe unten“ und antwortet mitten in unserem Text — auch ganz kurz
        var zitat = Angebot
            .Replace("Die Lieferung ist in der Kalenderwoche 48 möglich.\n", "Die Lieferung ist in der Kalenderwoche 48 möglich.\nLieber KW 49, vorher sind wir nicht im Haus.\n")
            .Replace("Passt Ihnen ein Termin am Donnerstag?\n", "Passt Ihnen ein Termin am Donnerstag?\nJa\n");
        var mail = "Antworten siehe unten.\nErika Beispiel\n" + OutlookKopf + zitat;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(
            "Von: Max Vertrieb <max@firma.example>\n" +
            "Gesendet: Montag, 2. November 2026 10:00\n" +
            "An: Erika Beispiel <erika@muster.example>\n" +
            "Betreff: Angebot Lizenzen\n" +
            "[…]\n" +
            "Lieber KW 49, vorher sind wir nicht im Haus.\n" +
            "[…]\n" +
            "Ja\n" +
            "[…]",
            z.NurHier);
    }

    [Fact]
    public void NurDieUnbekannteDerZitiertenMailsBleibtSichtbar()
    {
        // Zwischen Angebot und dieser Mail lag eine Antwort, die nie in die Akte kam
        var nieAbgelegt = "Können Sie auch 30 Lizenzen anbieten?\nErika Beispiel\n";
        var mail = "Hier das geänderte Angebot.\nMax Vertrieb\n"
            + "Von: Erika Beispiel <erika@muster.example>\nGesendet: Montag, 2. November 2026 11:00\nBetreff: AW: Angebot Lizenzen\n"
            + nieAbgelegt + OutlookKopf + Angebot;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(2, z.FruehereMails);
        Assert.Equal(
            "Von: Erika Beispiel <erika@muster.example>\nGesendet: Montag, 2. November 2026 11:00\nBetreff: AW: Angebot Lizenzen\n"
            + "Können Sie auch 30 Lizenzen anbieten?\nErika Beispiel",
            z.NurHier);
    }

    [Fact]
    public void SpaetereMailZaehltNichtAlsSchonInDerAkte()
    {
        // Das Angebot wurde erst nach der Antwort abgelegt (späterer Zeitpunkt) — „früher“ heißt früher
        var mail = Antwort + OutlookKopf + Angebot;
        var bestand = new MailZitat.Bestand(
        [
            new MailZitat.Mail(1, Tag, mail),
            new MailZitat.Mail(2, Tag.AddHours(1), Angebot),
        ]);

        Assert.Null(bestand.Zerlegen(1));
    }

    // --- Unterhaltungen ------------------------------------------------------------------

    private static MailZitat.Mail Mail(int id, double tage, string betreff, string inhalt, bool istMail = true) =>
        new(id, Tag.AddDays(tage), inhalt, betreff, istMail);

    [Fact]
    public void ThemaOhneAntwortKuerzel()
    {
        Assert.Equal("Angebot Lizenzen", MailZitat.Thema("AW: WG: RE:  Angebot   Lizenzen "));
        Assert.Equal("Angebot Lizenzen", MailZitat.Thema("Re[2]: Angebot Lizenzen"));
        Assert.Equal("Rechnung", MailZitat.Thema("Rechnung"));
        Assert.Equal("", MailZitat.Thema(null));
    }

    [Fact]
    public void ZitatVerbindetAuchBeiAnderemBetreffUndLangerPause()
    {
        var antwort = Antwort + OutlookKopf + Angebot;
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Angebot Lizenzen", Angebot),
            Mail(2, 40, "Ihre Nachricht", antwort), // Betreff geändert, sechs Wochen später
        ]);

        Assert.Equal(new MailZitat.Unterhaltung(1, "Angebot Lizenzen", 2), bestand.UnterhaltungVon(1));
        Assert.Equal(bestand.UnterhaltungVon(1), bestand.UnterhaltungVon(2));
    }

    [Fact]
    public void GleicherBetreffVerbindetAntwortenOhneZitat()
    {
        // Aus Odoo heraus geantwortet: kein Zitat, aber derselbe Betreff kurz danach
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Angebot Lizenzen", Angebot),
            Mail(2, 1, "AW: Angebot Lizenzen", "Hallo Herr Vertrieb,\nkönnen Sie auch 30 Lizenzen anbieten?\nErika Beispiel"),
            Mail(3, 2, "Angebot Lizenzen", "Guten Tag Frau Beispiel,\ndas geänderte Angebot liegt bei.\nMax Vertrieb"),
        ]);

        Assert.Equal(new MailZitat.Unterhaltung(1, "Angebot Lizenzen", 3), bestand.UnterhaltungVon(3));
    }

    [Fact]
    public void GleicherBetreffNachLangerPauseIstEineNeueUnterhaltung()
    {
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Muster GmbH", "Die Unterlagen zur Verlängerung sind unterwegs.\nMax Vertrieb"),
            Mail(2, MailZitat.BetreffTage + 1, "Muster GmbH", "Wir haben die Hotline-Zeiten angepasst.\nMax Vertrieb"),
        ]);

        Assert.Null(bestand.UnterhaltungVon(1));
        Assert.Null(bestand.UnterhaltungVon(2));
    }

    [Fact]
    public void ErsteTextzeileAlsBetreffVerbindetNichts()
    {
        // Odoo-Nachrichten ohne Betreff tragen ihre erste Zeile als Betreff — „Hallo Frau Beispiel,“ ist kein Thema
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Hallo Frau Beispiel,", "Hallo Frau Beispiel,\ndie Lizenz ist verlängert.\nMax Vertrieb"),
            Mail(2, 1, "Hallo Frau Beispiel,", "Hallo Frau Beispiel,\nder Termin am Freitag steht.\nMax Vertrieb"),
        ]);

        Assert.Null(bestand.UnterhaltungVon(1));
        Assert.Null(bestand.UnterhaltungVon(2));
    }

    [Fact]
    public void GemeinsameSignaturAlleinVerbindetNicht()
    {
        // Das Zitat stammt aus einer nie abgelegten Mail desselben Absenders — nur die Signatur stimmt überein
        var signatur = "Mit freundlichen Grüßen\nMax Vertrieb\n+49 7000 12 345-11\nMuster Software GmbH | Beispielweg 1 | 70000 Musterstadt";
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Wartungsfenster", "Am Samstag ist das Portal von 8 bis 10 Uhr nicht erreichbar.\n" + signatur),
            Mail(2, 30, "AW: Schulung", "Der 12. passt uns gut.\nErika Beispiel\n" + OutlookKopf
                + "Guten Tag Frau Beispiel,\nfür die Schulung schlage ich den 12. oder den 14. vor.\n" + signatur),
        ]);

        Assert.Null(bestand.UnterhaltungVon(1));
        Assert.Null(bestand.UnterhaltungVon(2));
    }

    [Fact]
    public void NotizenGehoerenZuKeinerUnterhaltung()
    {
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Angebot Lizenzen", Angebot),
            Mail(2, 1, "Angebot Lizenzen", "Telefonisch nachgefasst, Frau Beispiel meldet sich.", istMail: false),
        ]);

        Assert.Null(bestand.UnterhaltungVon(1));
        Assert.Null(bestand.UnterhaltungVon(2));
    }

    [Fact]
    public void KetteAusZitatUndBetreffIstEineUnterhaltung()
    {
        // Kunde antwortet mit Zitat, wir aus Odoo ohne Zitat, Kunde wieder mit Zitat unserer zweiten Mail
        var zweite = Antwort + OutlookKopf + Angebot;
        var dritte = "Guten Tag Frau Beispiel,\nder Termin am Donnerstag um 10 Uhr ist eingetragen, die Einladung kommt gleich.\nMax Vertrieb";
        var vierte = "Einladung ist angekommen, danke.\nErika Beispiel\n"
            + "Am Di., 3. Nov. 2026 um 09:00 Uhr schrieb Max Vertrieb <max@firma.example>:\n" + dritte;
        var bestand = new MailZitat.Bestand(
        [
            Mail(1, 0, "Angebot Lizenzen", Angebot),
            Mail(2, 0.1, "AW: Angebot Lizenzen", zweite),
            Mail(3, 0.2, "Angebot Lizenzen", dritte),
            Mail(4, 20, "Re: Termin", vierte),
            Mail(5, 21, "Ganz anderes Thema", "Bitte senden Sie uns die Rechnung für Oktober noch einmal zu.\nErika Beispiel"),
        ]);

        Assert.Equal(new MailZitat.Unterhaltung(1, "Angebot Lizenzen", 4), bestand.UnterhaltungVon(4));
        Assert.Null(bestand.UnterhaltungVon(5));
    }

    [Fact]
    public void VonAlleinIstKeinKopf()
    {
        var mail = "Die Unterlagen kommen per Post.\nVon: unserer Buchhaltung bekommen Sie noch die Rechnung.\n" + Angebot;

        Assert.Equal(-1, MailZitat.Beginn(mail));
    }

    [Fact]
    public void NurTextZitatMitSpitzenKlammern()
    {
        var zitat = string.Join('\n', Angebot.Split('\n').Select(z => "> " + z));
        var mail = Antwort + zitat;
        var z = Bestand(Angebot, mail).Zerlegen(2);

        Assert.NotNull(z);
        Assert.Equal(Antwort, mail[..z.Ab]);
        Assert.Equal(1, z.FruehereMails);
        Assert.Null(z.NurHier);
    }
}
