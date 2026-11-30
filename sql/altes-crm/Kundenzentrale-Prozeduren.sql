/* ============================================================================================
   Kundenzentrale -> altes CRM: Kunden suchen und anlegen (Kundennummer = KundeID des alten CRM)
   --------------------------------------------------------------------------------------------
   Was das Skript tut
     - legt in der CRM-Datenbank das Schema [Kundenzentrale] mit drei Prozeduren an:
         Kundenzentrale.Stand         höchste Nummer, Ersatz-Mitarbeiter, Feldlängen (nur lesen)
         Kundenzentrale.KundeSuchen   Suche nach USt-IdNr., Firmenname + PLZ oder Nummer (nur lesen)
         Kundenzentrale.KundeAnlegen  schreibt dasselbe wie die Maske „Interessent erfassen“:
                                      Kunde, Hauptansprechpartner, Adress-Eintrag, Historie
     - ändert KEINE vorhandene Tabelle, KEINE vorhandene Prozedur und KEINE Daten.
     - prüft vorher die Struktur und bricht ab, wenn sie nicht zu den Annahmen passt
       (die Annahmen stammen aus den Programmdateien des alten CRM, nicht aus der Datenbank).

   Ausführen (SSMS, als Administrator der Datenbank)
     1. ZUERST gegen eine Kopie (z. B. CRM_Test), erst danach gegen CRM.
     2. Die Datenbank oben in SSMS auswählen - das Skript enthält bewusst kein USE.
     3. Die Ausgabe unter „Meldungen“ lesen: Dort stehen Status 0, Adresstyp 2 und der
        Ersatz-Mitarbeiter im Klartext.
     4. Danach das Recht vergeben - siehe Kundenzentrale-Recht.sql.

   Mehrfaches Ausführen ist unschädlich (die Prozeduren werden neu angelegt).
   Rückbau: DROP PROCEDURE für die drei Prozeduren, dann DROP SCHEMA Kundenzentrale.
   ============================================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ---------- 1. Prüfung: richtige Datenbank, passende Struktur ---------- */
DECLARE @fehler nvarchar(max) = N'';

IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
    SET @fehler += N'  - Es ist eine Systemdatenbank ausgewählt (' + DB_NAME() + N'). Bitte die CRM-Datenbank auswählen.' + NCHAR(13) + NCHAR(10);
IF CAST(SERVERPROPERTY('ProductMajorVersion') AS int) < 13
    SET @fehler += N'  - Der SQL Server ist älter als 2016 - die Prozeduren brauchen FOR JSON.' + NCHAR(13) + NCHAR(10);

-- Spalten, die die Prozeduren lesen oder schreiben
DECLARE @soll TABLE (Tabelle sysname, Spalte sysname);
INSERT @soll VALUES
 (N'Kunde', N'KundeID'), (N'Kunde', N'KundeStatusID'), (N'Kunde', N'VertriebspartnerID'), (N'Kunde', N'MitarbeiterID'),
 (N'Kunde', N'KundeNr'), (N'Kunde', N'Firma'), (N'Kunde', N'Strasse'), (N'Kunde', N'Plz'), (N'Kunde', N'Ort'),
 (N'Kunde', N'LandIsoID'), (N'Kunde', N'TelefonZentrale'), (N'Kunde', N'FaxZentrale'), (N'Kunde', N'Homepage'),
 (N'Kunde', N'Bemerkung'), (N'Kunde', N'KundeSeit'), (N'Kunde', N'FirmenZusatzIntern'), (N'Kunde', N'Wartung'),
 (N'Kunde', N'Sanktionslisten'), (N'Kunde', N'RSLastView'), (N'Kunde', N'RSLastChange'), (N'Kunde', N'IDproveStatus'),
 (N'Kunde', N'IDproveCheck'), (N'Kunde', N'VATnumber'), (N'Kunde', N'VATnumberStatus'),
 (N'Ansprechpartner', N'AnsprechpartnerID'), (N'Ansprechpartner', N'KundeID'), (N'Ansprechpartner', N'Anrede'),
 (N'Ansprechpartner', N'Titel'), (N'Ansprechpartner', N'Name'), (N'Ansprechpartner', N'Vorname'),
 (N'Ansprechpartner', N'Abteilung'), (N'Ansprechpartner', N'Telefon'), (N'Ansprechpartner', N'Fax'),
 (N'Ansprechpartner', N'eMail'), (N'Ansprechpartner', N'Bemerkung'), (N'Ansprechpartner', N'Hauptansprechpartner'),
 (N'Ansprechpartner', N'Eindruck'), (N'Ansprechpartner', N'UpdateInfo'), (N'Ansprechpartner', N'VertriebInfo'),
 (N'Ansprechpartner', N'RSLastChange'),
 (N'KundeAdresse', N'KundeAdresseID'), (N'KundeAdresse', N'KundeID'), (N'KundeAdresse', N'AdressTypID'),
 (N'KundeAdresse', N'Firma'), (N'KundeAdresse', N'Strasse'), (N'KundeAdresse', N'Plz'), (N'KundeAdresse', N'Ort'),
 (N'KundeAdresse', N'LandIsoID'), (N'KundeAdresse', N'IDproveStatus'), (N'KundeAdresse', N'IDproveCheck'),
 (N'KundeAdresse', N'RSLastChange'),
 (N'Historie', N'HistorieID'), (N'Historie', N'MitarbeiterID'), (N'Historie', N'Tabelle'), (N'Historie', N'SatzID'),
 (N'Historie', N'XMLData'), (N'Historie', N'Aktion'), (N'Historie', N'Zeitpunkt'),
 (N'Mitarbeiter', N'MitarbeiterID'), (N'Mitarbeiter', N'Nachname'), (N'Mitarbeiter', N'Login'),
 (N'KundeStatus', N'KundeStatusID'), (N'KundeStatus', N'Bezeichnung'),
 (N'AdressTyp', N'AdressTypID'), (N'AdressTyp', N'Bezeichnung'),
 (N'LandIso', N'LandIsoID'), (N'LandIso', N'Alpha2'),
 (N'KundenLizenz', N'KundeID');

SELECT @fehler += N'  - Spalte dbo.' + s.Tabelle + N'.' + s.Spalte + N' fehlt.' + NCHAR(13) + NCHAR(10)
FROM @soll s
WHERE COL_LENGTH(N'dbo.' + s.Tabelle, s.Spalte) IS NULL;

-- Pflichtspalten ohne Vorgabewert, die die Prozedur nicht füllt, würden jedes Anlegen scheitern lassen
SELECT @fehler += N'  - dbo.' + t.name + N'.' + c.name + N' ist ein Pflichtfeld ohne Vorgabewert, das die Maske laut Programmdateien nicht füllt.' + NCHAR(13) + NCHAR(10)
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id
WHERE SCHEMA_NAME(t.schema_id) = N'dbo'
  AND t.name IN (N'Kunde', N'Ansprechpartner', N'KundeAdresse', N'Historie')
  AND c.is_nullable = 0 AND c.is_identity = 0 AND c.is_computed = 0 AND c.default_object_id = 0
  AND TYPE_NAME(c.system_type_id) <> N'timestamp'
  AND NOT EXISTS (SELECT 1 FROM @soll s WHERE s.Tabelle = t.name AND s.Spalte = c.name);

IF @fehler = N'' AND ISNULL(COLUMNPROPERTY(OBJECT_ID(N'dbo.Kunde'), N'KundeID', 'IsIdentity'), 0) <> 1
    SET @fehler += N'  - dbo.Kunde.KundeID zählt nicht von selbst hoch (keine Identitätsspalte).' + NCHAR(13) + NCHAR(10);

IF @fehler <> N''
BEGIN
    PRINT N'ABBRUCH - es wurde nichts angelegt. Die Struktur passt nicht zu den Annahmen:';
    PRINT @fehler;
    PRINT N'Bitte diese Ausgabe an die Entwicklung der Kundenzentrale geben.';
    RAISERROR(N'Strukturprüfung fehlgeschlagen - siehe Meldungen.', 16, 1);
    SET NOEXEC ON;
END
GO

-- Die festen Werte der Maske müssen in den Stammtabellen vorhanden sein
DECLARE @fehler nvarchar(max) = N'';
IF NOT EXISTS (SELECT 1 FROM dbo.KundeStatus WHERE KundeStatusID = 0)
    SET @fehler += N'  - Den Kundenstatus 0 (setzt die Maske „Interessent erfassen“) gibt es in dbo.KundeStatus nicht.' + NCHAR(13) + NCHAR(10);
IF NOT EXISTS (SELECT 1 FROM dbo.AdressTyp WHERE AdressTypID = 2)
    SET @fehler += N'  - Den Adresstyp 2 (setzt die Maske „Interessent erfassen“) gibt es in dbo.AdressTyp nicht.' + NCHAR(13) + NCHAR(10);
IF @fehler <> N''
BEGIN
    PRINT N'ABBRUCH - es wurde nichts angelegt. Die festen Werte der Maske fehlen:';
    PRINT @fehler;
    PRINT N'Bitte diese Ausgabe an die Entwicklung der Kundenzentrale geben.';
    RAISERROR(N'Prüfung der Stammdaten fehlgeschlagen - siehe Meldungen.', 16, 1);
    SET NOEXEC ON;
END
GO

/* ---------- 2. Was die Prozeduren vorfinden (zur Kontrolle) ---------- */
DECLARE @text nvarchar(400);
PRINT N'Datenbank: ' + DB_NAME() + N' auf ' + @@SERVERNAME;
SELECT @text = N'Kundenstatus 0 = „' + ISNULL(Bezeichnung, N'?') + N'“ (bekommt jeder neue Eintrag)' FROM dbo.KundeStatus WHERE KundeStatusID = 0;
PRINT @text;
SELECT @text = N'Adresstyp 2    = „' + ISNULL(Bezeichnung, N'?') + N'“ (bekommt der Adress-Eintrag)' FROM dbo.AdressTyp WHERE AdressTypID = 2;
PRINT @text;
SELECT @text = N'Höchste Kundennummer (KundeID): ' + ISNULL(CAST(MAX(KundeID) AS nvarchar(20)), N'-') FROM dbo.Kunde;
PRINT @text;
SELECT @text = N'Mitarbeiter mit Nachname „---“ (Ersatz-Mitarbeiter): ' + CAST(COUNT(*) AS nvarchar(10))
             + CASE COUNT(*) WHEN 1 THEN N' - in Ordnung' ELSE N' - ACHTUNG: es muss genau einer sein' END
FROM dbo.Mitarbeiter WHERE Nachname = N'---';
PRINT @text;
GO

/* ---------- 3. Schema ---------- */
IF SCHEMA_ID(N'Kundenzentrale') IS NULL
    EXEC (N'CREATE SCHEMA Kundenzentrale AUTHORIZATION dbo');
GO

/* ---------- 4. Prozeduren ----------
   Die Prozeduren werden als Text gebaut, damit die echten Feldlängen der Tabellen eingesetzt
   werden können: {Tabelle.Spalte} wird durch die Zahl der Zeichen ersetzt, die die Spalte fasst.
   So wird nie mehr geschrieben, als hineinpasst - gleich, wie lang die Spalten wirklich sind. */
DECLARE @laengen TABLE (Marke nvarchar(200) PRIMARY KEY, Zeichen int);
INSERT @laengen
SELECT N'{' + t.name + N'.' + c.name + N'}',
       CASE WHEN TYPE_NAME(c.system_type_id) IN (N'nvarchar', N'nchar') AND c.max_length > 0 THEN c.max_length / 2
            WHEN TYPE_NAME(c.system_type_id) IN (N'varchar', N'char') AND c.max_length > 0 THEN c.max_length
            ELSE 4000 END
FROM sys.tables t
JOIN sys.columns c ON c.object_id = t.object_id
WHERE SCHEMA_NAME(t.schema_id) = N'dbo'
  AND t.name IN (N'Kunde', N'Ansprechpartner', N'KundeAdresse', N'Historie')
  AND TYPE_NAME(c.system_type_id) IN (N'nvarchar', N'nchar', N'varchar', N'char', N'ntext', N'text', N'xml');

DECLARE @stand nvarchar(max) = N'
CREATE PROCEDURE Kundenzentrale.Stand
    @Login          nvarchar(100) = NULL,
    @ErsatzNachname nvarchar(100) = NULL
AS
BEGIN
    -- Nur lesen: Wo steht das alte CRM, und unter wem würde ein neuer Eintrag geführt?
    SET NOCOUNT ON;
    SELECT DB_NAME()                                                             AS Datenbank,
           (SELECT MAX(KundeID) FROM dbo.Kunde)                                  AS HoechsteKundeID,
           (SELECT COUNT(*) FROM dbo.Mitarbeiter
             WHERE NULLIF(@Login, N'''') IS NOT NULL AND Login = @Login)           AS MitarbeiterTreffer,
           (SELECT COUNT(*) FROM dbo.Mitarbeiter
             WHERE NULLIF(@ErsatzNachname, N'''') IS NOT NULL
               AND Nachname = @ErsatzNachname)                                   AS ErsatzTreffer,
           {Kunde.Firma}   AS FirmaZeichen,
           {Kunde.Strasse} AS StrasseZeichen,
           {Kunde.Ort}     AS OrtZeichen,
           1               AS Fassung;
END';

DECLARE @suchen nvarchar(max) = N'
CREATE PROCEDURE Kundenzentrale.KundeSuchen
    @KundeID int           = NULL,
    @UStIdNr nvarchar(50)  = NULL,
    @Firma   nvarchar(200) = NULL,
    @Plz     nvarchar(20)  = NULL
AS
BEGIN
    -- Nur lesen. Mit @KundeID genau dieser Eintrag; sonst Treffer nach USt-IdNr. (Art 1),
    -- Firmenname + PLZ (Art 2) und Firmenname allein (Art 3).
    SET NOCOUNT ON;
    DECLARE @ust nvarchar(50) = NULLIF(UPPER(REPLACE(REPLACE(REPLACE(REPLACE(ISNULL(@UStIdNr, N''''), N'' '', N''''), N''.'', N''''), N''-'', N''''), N''/'', N'''')), N'''');
    DECLARE @name nvarchar(200) = LTRIM(RTRIM(ISNULL(@Firma, N'''')));
    DECLARE @muster nvarchar(450) = CASE WHEN LEN(@name) >= 3
        THEN N''%'' + REPLACE(REPLACE(REPLACE(REPLACE(@name, N''!'', N''!!''), N''%'', N''!%''), N''_'', N''!_''), N''['', N''!['') + N''%'' END;
    DECLARE @plzKurz nvarchar(20) = NULLIF(REPLACE(ISNULL(@Plz, N''''), N'' '', N''''), N'''');

    SELECT TOP (25)
           k.KundeID, k.Firma, k.FirmenZusatzIntern, k.Strasse, k.Plz, k.Ort,
           s.Bezeichnung AS Status, k.KundeSeit, k.VATnumber,
           (SELECT COUNT(*) FROM dbo.KundenLizenz l WHERE l.KundeID = k.KundeID) AS Lizenzen,
           t.Art
    FROM dbo.Kunde k
    CROSS APPLY (SELECT CASE
            WHEN @KundeID IS NOT NULL THEN CASE WHEN k.KundeID = @KundeID THEN 0 END
            WHEN @ust IS NOT NULL
                 AND UPPER(REPLACE(REPLACE(REPLACE(REPLACE(ISNULL(k.VATnumber, N''''), N'' '', N''''), N''.'', N''''), N''-'', N''''), N''/'', N'''')) = @ust THEN 1
            WHEN @muster IS NOT NULL AND k.Firma LIKE @muster ESCAPE N''!''
                 AND @plzKurz IS NOT NULL AND REPLACE(ISNULL(k.Plz, N''''), N'' '', N'''') = @plzKurz THEN 2
            WHEN @muster IS NOT NULL AND k.Firma LIKE @muster ESCAPE N''!'' THEN 3
        END AS Art) t
    LEFT JOIN dbo.KundeStatus s ON s.KundeStatusID = k.KundeStatusID
    WHERE t.Art IS NOT NULL
    ORDER BY t.Art, k.KundeID DESC;
END';

DECLARE @anlegen nvarchar(max) = N'
CREATE PROCEDURE Kundenzentrale.KundeAnlegen
    @Firma          nvarchar(4000),
    @Strasse        nvarchar(4000),
    @Plz            nvarchar(4000),
    @Ort            nvarchar(4000),
    @LandAlpha2     nvarchar(2)    = NULL,
    @UStIdNr        nvarchar(4000) = NULL,
    @Bemerkung      nvarchar(4000) = NULL,
    @ApAnrede       nvarchar(4000) = NULL,
    @ApTitel        nvarchar(4000) = NULL,
    @ApVorname      nvarchar(4000) = NULL,
    @ApName         nvarchar(4000) = NULL,
    @ApAbteilung    nvarchar(4000) = NULL,
    @ApTelefon      nvarchar(4000) = NULL,
    @ApEmail        nvarchar(4000) = NULL,
    @Login          nvarchar(100)  = NULL,
    @ErsatzNachname nvarchar(100)  = NULL,
    @AngelegtVon    nvarchar(200)  = NULL,
    @KundeID        int OUTPUT,
    @UnterErsatz    bit OUTPUT
AS
BEGIN
    -- Schreibt dasselbe wie die Maske „Interessent erfassen“ des alten CRM:
    -- Kunde (Status 0), Hauptansprechpartner, Adress-Eintrag (Adresstyp 2), Historie (Aktion 1).
    -- Alles in einer Transaktion: entweder alle vier Einträge oder keiner.
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    SET @Firma   = NULLIF(LTRIM(RTRIM(@Firma)), N'''');
    SET @Strasse = NULLIF(LTRIM(RTRIM(@Strasse)), N'''');
    SET @Plz     = NULLIF(LTRIM(RTRIM(@Plz)), N'''');
    SET @Ort     = NULLIF(LTRIM(RTRIM(@Ort)), N'''');
    IF @Firma IS NULL OR @Strasse IS NULL OR @Plz IS NULL OR @Ort IS NULL
        THROW 50001, N''Firma, Straße, PLZ und Ort sind Pflichtfelder.'', 1;

    -- Mitarbeiter wie in der Maske über den Windows-Login; sonst der feste Ersatz-Mitarbeiter
    DECLARE @MitarbeiterID int, @treffer int;
    SELECT @MitarbeiterID = MIN(MitarbeiterID), @treffer = COUNT(*)
    FROM dbo.Mitarbeiter WHERE NULLIF(@Login, N'''') IS NOT NULL AND Login = @Login;
    SET @UnterErsatz = 0;
    IF @treffer <> 1
    BEGIN
        SELECT @MitarbeiterID = MIN(MitarbeiterID), @treffer = COUNT(*)
        FROM dbo.Mitarbeiter WHERE NULLIF(@ErsatzNachname, N'''') IS NOT NULL AND Nachname = @ErsatzNachname;
        IF @treffer <> 1
            THROW 50002, N''Der Ersatz-Mitarbeiter ist im alten CRM nicht eindeutig zu finden.'', 1;
        SET @UnterErsatz = 1;
    END

    DECLARE @LandIsoID int = (SELECT MIN(LandIsoID) FROM dbo.LandIso WHERE NULLIF(@LandAlpha2, N'''') IS NOT NULL AND Alpha2 = @LandAlpha2);
    DECLARE @jetzt datetime = GETDATE();

    -- Ansprechpartner ohne Namen: wie in der Maske „-“ / „Zentrale“
    SET @ApVorname = NULLIF(LTRIM(RTRIM(@ApVorname)), N'''');
    SET @ApName    = NULLIF(LTRIM(RTRIM(@ApName)), N'''');
    IF @ApVorname IS NULL AND @ApName IS NULL SELECT @ApVorname = N''-'', @ApName = N''Zentrale'';
    IF @ApVorname IS NULL SET @ApVorname = N''-'';
    IF @ApName IS NULL SET @ApName = N''-'';

    BEGIN TRANSACTION;

    INSERT dbo.Kunde (KundeStatusID, VertriebspartnerID, MitarbeiterID, KundeNr, Firma, Strasse, Plz, Ort, LandIsoID,
                      TelefonZentrale, FaxZentrale, Homepage, Bemerkung, KundeSeit, FirmenZusatzIntern, Wartung,
                      Sanktionslisten, RSLastView, RSLastChange, IDproveStatus, IDproveCheck, VATnumber, VATnumberStatus)
    VALUES (0, NULL, @MitarbeiterID, 0, LEFT(@Firma, {Kunde.Firma}), LEFT(@Strasse, {Kunde.Strasse}), LEFT(@Plz, {Kunde.Plz}),
            LEFT(@Ort, {Kunde.Ort}), @LandIsoID, NULL, NULL, NULL, LEFT(NULLIF(@Bemerkung, N''''), {Kunde.Bemerkung}), @jetzt, NULL, 0,
            0, NULL, @jetzt, 0, NULL, LEFT(NULLIF(LTRIM(RTRIM(@UStIdNr)), N''''), {Kunde.VATnumber}), NULL);
    SET @KundeID = CAST(SCOPE_IDENTITY() AS int);

    INSERT dbo.Ansprechpartner (KundeID, Anrede, Titel, Name, Vorname, Abteilung, Telefon, Fax, eMail, Bemerkung,
                                Hauptansprechpartner, Eindruck, UpdateInfo, VertriebInfo, RSLastChange)
    VALUES (@KundeID, LEFT(NULLIF(@ApAnrede, N''''), {Ansprechpartner.Anrede}), LEFT(NULLIF(@ApTitel, N''''), {Ansprechpartner.Titel}),
            LEFT(@ApName, {Ansprechpartner.Name}), LEFT(@ApVorname, {Ansprechpartner.Vorname}),
            LEFT(NULLIF(@ApAbteilung, N''''), {Ansprechpartner.Abteilung}), LEFT(NULLIF(@ApTelefon, N''''), {Ansprechpartner.Telefon}), NULL,
            LEFT(NULLIF(@ApEmail, N''''), {Ansprechpartner.eMail}), NULL, 1, 0, 0, 0, @jetzt);

    INSERT dbo.KundeAdresse (KundeID, AdressTypID, Firma, Strasse, Plz, Ort, LandIsoID, IDproveStatus, IDproveCheck, RSLastChange)
    VALUES (@KundeID, 2, LEFT(@Firma, {KundeAdresse.Firma}), LEFT(@Strasse, {KundeAdresse.Strasse}), LEFT(@Plz, {KundeAdresse.Plz}),
            LEFT(@Ort, {KundeAdresse.Ort}), @LandIsoID, 0, NULL, @jetzt);

    DECLARE @daten nvarchar(max) = (
        SELECT @KundeID AS KundeID, LEFT(@Firma, {Kunde.Firma}) AS Firma, LEFT(@Strasse, {Kunde.Strasse}) AS Strasse,
               LEFT(@Plz, {Kunde.Plz}) AS Plz, LEFT(@Ort, {Kunde.Ort}) AS Ort, @LandIsoID AS LandIsoID,
               @ApVorname AS VornameAP, @ApName AS NachnameAP,
               N''Kundenzentrale'' AS Quelle, @AngelegtVon AS AngelegtVon, @Login AS Login
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    INSERT dbo.Historie (MitarbeiterID, Tabelle, SatzID, XMLData, Aktion, Zeitpunkt)
    VALUES (@MitarbeiterID, N''Kunde'', @KundeID, LEFT(@daten, {Historie.XMLData}), 1, @jetzt);

    COMMIT TRANSACTION;
END';

-- Feldlängen einsetzen
DECLARE @marke nvarchar(200), @zeichen int;
DECLARE laengen CURSOR LOCAL FAST_FORWARD FOR SELECT Marke, Zeichen FROM @laengen;
OPEN laengen;
FETCH NEXT FROM laengen INTO @marke, @zeichen;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @stand   = REPLACE(@stand,   @marke, CAST(@zeichen AS nvarchar(10)));
    SET @suchen  = REPLACE(@suchen,  @marke, CAST(@zeichen AS nvarchar(10)));
    SET @anlegen = REPLACE(@anlegen, @marke, CAST(@zeichen AS nvarchar(10)));
    FETCH NEXT FROM laengen INTO @marke, @zeichen;
END
CLOSE laengen;
DEALLOCATE laengen;

IF CHARINDEX(N'{', @stand + @suchen + @anlegen) > 0
BEGIN
    PRINT N'ABBRUCH - es wurde nichts angelegt: Eine Textspalte hat einen unerwarteten Datentyp.';
    PRINT SUBSTRING(@stand + @suchen + @anlegen, CHARINDEX(N'{', @stand + @suchen + @anlegen), 60);
    RAISERROR(N'Feldlängen ließen sich nicht einsetzen - siehe Meldungen.', 16, 1);
    RETURN;
END

BEGIN TRANSACTION;
IF OBJECT_ID(N'Kundenzentrale.Stand', N'P') IS NOT NULL        DROP PROCEDURE Kundenzentrale.Stand;
IF OBJECT_ID(N'Kundenzentrale.KundeSuchen', N'P') IS NOT NULL  DROP PROCEDURE Kundenzentrale.KundeSuchen;
IF OBJECT_ID(N'Kundenzentrale.KundeAnlegen', N'P') IS NOT NULL DROP PROCEDURE Kundenzentrale.KundeAnlegen;
EXEC (@stand);
EXEC (@suchen);
EXEC (@anlegen);
COMMIT TRANSACTION;
PRINT N'Fertig: Kundenzentrale.Stand, Kundenzentrale.KundeSuchen und Kundenzentrale.KundeAnlegen sind angelegt.';
PRINT N'Nächster Schritt: Recht vergeben (Kundenzentrale-Recht.sql).';
GO
SET NOEXEC OFF;
GO
