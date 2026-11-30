using System.Data;
using Microsoft.Data.SqlClient;
using Rausoft.Erp.Domain.Customers;

namespace Rausoft.Erp.Api.Dienste;

/// <summary>
/// appsettings-Sektion "AltCrm". Leere <see cref="Verbindung"/> = das alte CRM zählt nicht mit,
/// die Kundenzentrale vergibt aus dem eigenen Nummernkreis.
/// </summary>
public class AltCrmOptionen
{
    /// <summary>Verbindung zur CRM-Datenbank — nur Windows-Anmeldung, kein Benutzername, kein Kennwort.</summary>
    public string Verbindung { get; set; } = "";

    /// <summary>Nachname des Mitarbeiters im alten CRM, unter dem Einträge laufen, wenn der Anleger dort fehlt.</summary>
    public string ErsatzMitarbeiter { get; set; } = "---";
}

/// <summary>Das alte CRM ist nicht erreichbar oder hat abgelehnt. <see cref="Exception.Message"/> ist Klartext für die Oberfläche.</summary>
public class AltCrmStoerung(string meldung, int sqlNummer) : Exception(meldung)
{
    public int SqlNummer { get; } = sqlNummer;
}

/// <summary>
/// Zugriff auf das alte CRM (<see cref="AltCrm"/>). Die Kundenzentrale ruft dort ausschließlich
/// die drei Prozeduren im Schema <c>Kundenzentrale</c> auf (sql/altes-crm) — ihr Konto hat kein
/// Recht auf die Tabellen. Angemeldet wird mit dem Windows-Konto des App-Pools; ein Kennwort gibt
/// es nicht, und eine Verbindungsangabe mit Kennwort wird abgelehnt.
/// </summary>
public class AltCrmZugang(IConfiguration konfiguration, InstanzOptionen instanz, IHostEnvironment umgebung)
{
    private const int FassungErwartet = 1;
    private readonly AltCrmOptionen _optionen = konfiguration.GetSection("AltCrm").Get<AltCrmOptionen>() ?? new AltCrmOptionen();

    public record Stand(string Datenbank, int? HoechsteNummer, bool MitarbeiterBekannt, bool ErsatzVorhanden,
        int FirmaZeichen, int StrasseZeichen, int OrtZeichen);

    public record Eintrag(int Nummer, string Firma, string? Zusatz, string? Strasse, string? Plz, string? Ort,
        string? Status, DateTime? KundeSeit, string? UStIdNr, int Lizenzen, int Art);

    /// <summary>Das alte CRM ist als Zähler eingetragen.</summary>
    public bool Aktiv => !string.IsNullOrWhiteSpace(_optionen.Verbindung);

    public string ErsatzMitarbeiter => _optionen.ErsatzMitarbeiter.Trim();

    public string? Datenbank => AltCrm.Datenbank(_optionen.Verbindung);

    /// <summary>Warum die eingetragene Verbindung nicht benutzt wird; <c>null</c> = in Ordnung.</summary>
    public string? Sperre => Aktiv
        ? AltCrm.VerbindungsSperre(_optionen.Verbindung, instanz.Testsystem, umgebung.IsDevelopment())
        : null;

    public async Task<Stand> StandAsync(string? login, CancellationToken ct)
    {
        await using var verbindung = await OeffnenAsync(ct);
        await using var befehl = Befehl(verbindung, "Kundenzentrale.Stand");
        Text(befehl, "@Login", login, 100);
        Text(befehl, "@ErsatzNachname", ErsatzMitarbeiter, 100);
        try
        {
            await using var leser = await befehl.ExecuteReaderAsync(ct);
            if (!await leser.ReadAsync(ct))
                throw new AltCrmStoerung("Das alte CRM hat keinen Stand geliefert.", 0);
            if (leser.GetInt32(leser.GetOrdinal("Fassung")) != FassungErwartet)
                throw new AltCrmStoerung(
                    "Die Prozeduren im alten CRM passen nicht zu dieser Fassung der Kundenzentrale — bitte sql/altes-crm/Kundenzentrale-Prozeduren.sql erneut ausführen.", 0);
            return new Stand(
                leser.GetString(leser.GetOrdinal("Datenbank")),
                leser["HoechsteKundeID"] as int?,
                Convert.ToInt32(leser["MitarbeiterTreffer"]) == 1,
                Convert.ToInt32(leser["ErsatzTreffer"]) == 1,
                Convert.ToInt32(leser["FirmaZeichen"]), Convert.ToInt32(leser["StrasseZeichen"]), Convert.ToInt32(leser["OrtZeichen"]));
        }
        catch (SqlException ex)
        {
            throw Stoerung(ex);
        }
    }

    /// <summary>Mit <paramref name="nummer"/> genau dieser Eintrag; sonst die Suche nach USt-IdNr. und Firmenname (+ PLZ).</summary>
    public async Task<List<Eintrag>> SuchenAsync(int? nummer, string? ustIdNr, string? firma, string? plz, CancellationToken ct)
    {
        await using var verbindung = await OeffnenAsync(ct);
        await using var befehl = Befehl(verbindung, "Kundenzentrale.KundeSuchen");
        befehl.Parameters.Add(new SqlParameter("@KundeID", SqlDbType.Int) { Value = (object?)nummer ?? DBNull.Value });
        Text(befehl, "@UStIdNr", ustIdNr, 50);
        Text(befehl, "@Firma", firma, 200);
        Text(befehl, "@Plz", plz, 20);
        var treffer = new List<Eintrag>();
        try
        {
            await using var leser = await befehl.ExecuteReaderAsync(ct);
            while (await leser.ReadAsync(ct))
                treffer.Add(new Eintrag(
                    Convert.ToInt32(leser["KundeID"]), leser["Firma"] as string ?? "", leser["FirmenZusatzIntern"] as string,
                    leser["Strasse"] as string, leser["Plz"] as string, leser["Ort"] as string, leser["Status"] as string,
                    leser["KundeSeit"] as DateTime?, leser["VATnumber"] as string,
                    Convert.ToInt32(leser["Lizenzen"]), Convert.ToInt32(leser["Art"])));
        }
        catch (SqlException ex)
        {
            throw Stoerung(ex);
        }
        return treffer;
    }

    /// <summary>
    /// Legt den Kunden mit Hauptansprechpartner im alten CRM an (alles oder nichts) und liefert
    /// dessen neue Nummer. <c>UnterErsatz</c>: Der Anleger ist dort kein Mitarbeiter, der Eintrag
    /// läuft unter dem Ersatz-Mitarbeiter.
    /// </summary>
    public async Task<(int Nummer, bool UnterErsatz)> AnlegenAsync(
        AltCrmAnlage anlage, string bemerkung, string? login, string? angelegtVon, CancellationToken ct)
    {
        await using var verbindung = await OeffnenAsync(ct);
        await using var befehl = Befehl(verbindung, "Kundenzentrale.KundeAnlegen");
        Text(befehl, "@Firma", anlage.Firma, 4000);
        Text(befehl, "@Strasse", anlage.Strasse, 4000);
        Text(befehl, "@Plz", anlage.Plz, 4000);
        Text(befehl, "@Ort", anlage.Ort, 4000);
        Text(befehl, "@LandAlpha2", anlage.LandAlpha2 is { Length: 2 } land ? land : null, 2);
        Text(befehl, "@UStIdNr", anlage.UStIdNr, 4000);
        Text(befehl, "@Bemerkung", bemerkung, 4000);
        Text(befehl, "@ApAnrede", anlage.ApAnrede, 4000);
        Text(befehl, "@ApTitel", anlage.ApTitel, 4000);
        Text(befehl, "@ApVorname", anlage.ApVorname, 4000);
        Text(befehl, "@ApName", anlage.ApName, 4000);
        Text(befehl, "@ApAbteilung", anlage.ApAbteilung, 4000);
        Text(befehl, "@ApTelefon", anlage.ApTelefon, 4000);
        Text(befehl, "@ApEmail", anlage.ApEmail, 4000);
        Text(befehl, "@Login", login, 100);
        Text(befehl, "@ErsatzNachname", ErsatzMitarbeiter, 100);
        Text(befehl, "@AngelegtVon", angelegtVon, 200);
        var nummer = befehl.Parameters.Add(new SqlParameter("@KundeID", SqlDbType.Int) { Direction = ParameterDirection.Output });
        var ersatz = befehl.Parameters.Add(new SqlParameter("@UnterErsatz", SqlDbType.Bit) { Direction = ParameterDirection.Output });
        try
        {
            // Ohne Abbruch-Token: Ist der Aufruf einmal abgeschickt, soll sein Ergebnis auch ankommen
            await befehl.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (SqlException ex)
        {
            throw Stoerung(ex);
        }
        if (nummer.Value is not int neu || neu <= 0)
            throw new AltCrmStoerung("Das alte CRM hat keine Kundennummer zurückgegeben.", 0);
        return (neu, ersatz.Value is true);
    }

    private async Task<SqlConnection> OeffnenAsync(CancellationToken ct)
    {
        if (!Aktiv)
            throw new AltCrmStoerung("Das alte CRM ist nicht eingetragen.", 0);
        if (Sperre is { } sperre)
            throw new AltCrmStoerung(sperre, 0);
        var angabe = new SqlConnectionStringBuilder(_optionen.Verbindung)
        {
            ApplicationName = "Kundenzentrale",
            ConnectTimeout = 8,
            Pooling = true,
        };
        var verbindung = new SqlConnection(angabe.ConnectionString);
        try
        {
            await verbindung.OpenAsync(ct);
        }
        catch (SqlException ex)
        {
            await verbindung.DisposeAsync();
            throw Stoerung(ex);
        }
        return verbindung;
    }

    private static SqlCommand Befehl(SqlConnection verbindung, string prozedur) =>
        new(prozedur, verbindung) { CommandType = CommandType.StoredProcedure, CommandTimeout = 20 };

    private static void Text(SqlCommand befehl, string name, string? wert, int laenge)
    {
        var text = string.IsNullOrWhiteSpace(wert) ? null : wert.Trim();
        if (text is not null && text.Length > laenge)
            text = text[..laenge];
        befehl.Parameters.Add(new SqlParameter(name, SqlDbType.NVarChar, laenge) { Value = (object?)text ?? DBNull.Value });
    }

    /// <summary>
    /// Übersetzt den SQL-Fehler in Klartext. Die eigenen Meldungen der Prozeduren (50001/50002)
    /// gehen wörtlich an die Oberfläche; alles andere nur als Art der Störung — der Fehlertext
    /// des SQL Servers gehört nicht in die Oberfläche.
    /// </summary>
    private static AltCrmStoerung Stoerung(SqlException ex) => new(ex.Number switch
    {
        50001 or 50002 => $"Das alte CRM hat abgelehnt: {ex.Message}",
        229 or 2812 => "Das Konto der Kundenzentrale darf die Prozeduren im alten CRM nicht ausführen oder sie fehlen dort (sql/altes-crm).",
        4060 or 18456 => "Die Anmeldung am alten CRM wurde abgelehnt — das Konto der Kundenzentrale hat dort keinen Zugang.",
        -2 => "Das alte CRM hat nicht rechtzeitig geantwortet.",
        _ when ex.Class >= 20 || ex.Number is 53 or 40 or 258 or -1 or 2 or 26 or 10060 or 10061 or 11001 =>
            "Das alte CRM ist gerade nicht erreichbar.",
        _ => $"Das alte CRM hat einen Fehler gemeldet (SQL {ex.Number}).",
    }, ex.Number);
}
