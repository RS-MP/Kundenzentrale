/* ============================================================================================
   Kundenzentrale -> altes CRM: Kontrolle eines von der Kundenzentrale angelegten Kunden
   --------------------------------------------------------------------------------------------
   Was das Skript tut
     - LIEST NUR. Es ändert keine Tabelle und keine Daten.
     - stellt den Eintrag, den die Kundenzentrale angelegt hat („Neu“), neben einen Interessenten,
       den die Maske „Interessent erfassen“ des alten CRM selbst angelegt hat („Maske“):
         Ergebnis 1  Übersicht: Status, Mitarbeiter, Ansprechpartner, Adress-Eintrag, Historie
         Ergebnis 2  Spalten, die bei „Neu“ anders gefüllt sind als bei „Maske“
         Ergebnis 3-6  beide Einträge vollständig zum Nachsehen (Kunde, Ansprechpartner,
                       Adresse, Historie)

   Ausführen (SSMS)
     1. Oben die CRM-Datenbank auswählen (CRM_Test) - das Skript enthält bewusst kein USE.
     2. Bei Bedarf unten @KundeID (die vergebene Kundennummer) und @VergleichID eintragen.
        Ohne Angabe: der jüngste Eintrag der Kundenzentrale und der jüngste Interessent davor,
        der nicht von der Kundenzentrale stammt.
     3. Ausführen und die Ergebnisse von oben nach unten lesen.

   Lesen der Ergebnisse
     - Ergebnis 1: „gleich“ ist gut. „ANDERS“ heißt nicht sofort Fehler - der Vergleichseintrag
       kann nach dem Anlegen bearbeitet worden sein. Bitte ansehen.
     - Ergebnis 2 ist die wichtigste Liste: Jede Zeile ist eine Spalte, die die Maske füllt und
       die Kundenzentrale leer lässt (oder umgekehrt), oder ein fester Wert, der abweicht.
       Leer = keine Abweichung gefunden.
     - Steht bei „Maske“ in den Historie-Zeilen „0“ bzw. „(fehlt)“, liegt deren Eintrag weiter
       zurück als @HistorieTiefe - dann @HistorieTiefe erhöhen oder einen jüngeren Kunden als
       @VergleichID eintragen.

   Laufzeit: wenige Sekunden. Die große Tabelle dbo.Historie wird nur einmal und nur in ihrem
   jüngsten Stück gelesen; gesucht wird über den Vermerk in dbo.Kunde.Bemerkung.
   ============================================================================================ */
SET NOCOUNT ON;

-- Nur lesen, ohne auf laufende Schreibvorgänge zu warten oder sie aufzuhalten
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

DECLARE @KundeID       int = NULL;     -- <== die geprüfte Kundennummer; NULL = jüngster Eintrag der Kundenzentrale
DECLARE @VergleichID   int = NULL;     -- <== Eintrag der alten Maske; NULL = jüngster Interessent davor
DECLARE @HistorieTiefe int = 200000;   -- so viele der jüngsten Historie-Einträge werden durchsucht (die Tabelle ist groß)

IF OBJECT_ID(N'dbo.Kunde') IS NULL OR OBJECT_ID(N'dbo.Historie') IS NULL
BEGIN
    RAISERROR(N'Hier gibt es dbo.Kunde nicht - bitte oben in SSMS die CRM-Datenbank (z. B. CRM_Test) auswählen.', 16, 1);
    RETURN;
END

-- Einträge der Kundenzentrale tragen am Kunden den Vermerk „Aus der Kundenzentrale angelegt am …“.
-- Gesucht wird nur in dbo.Kunde - die Historie ist groß und wird erst unten und nur am Ende gelesen.
DECLARE @vermerk nvarchar(60) = N'Aus der Kundenzentrale angelegt%';

IF @KundeID IS NULL
    SELECT @KundeID = MAX(k.KundeID) FROM dbo.Kunde k WHERE k.Bemerkung LIKE @vermerk;
IF @KundeID IS NULL OR NOT EXISTS (SELECT 1 FROM dbo.Kunde WHERE KundeID = @KundeID)
BEGIN
    RAISERROR(N'Kein Eintrag gefunden: In dieser Datenbank hat die Kundenzentrale noch keinen Kunden angelegt (oder @KundeID gibt es nicht).', 16, 1);
    RETURN;
END

IF @VergleichID IS NULL
    SELECT @VergleichID = MAX(k.KundeID) FROM dbo.Kunde k
    WHERE k.KundeID < @KundeID AND k.KundeStatusID = 0
      AND (k.Bemerkung IS NULL OR k.Bemerkung NOT LIKE @vermerk);

PRINT N'Datenbank: ' + DB_NAME() + N' auf ' + @@SERVERNAME;
PRINT N'Neu   (Kundenzentrale): Kundennummer ' + CAST(@KundeID AS nvarchar(20));
PRINT N'Maske (altes CRM):      Kundennummer ' + ISNULL(CAST(@VergleichID AS nvarchar(20)), N'- kein Vergleichseintrag gefunden, bitte @VergleichID eintragen');

DECLARE @ids TABLE (Rolle char(1) PRIMARY KEY, KundeID int);
INSERT @ids VALUES ('N', @KundeID), ('M', @VergleichID);

-- Die Historie-Einträge der beiden Kunden: einmal lesen, und nur im jüngsten Stück der Tabelle
DECLARE @h TABLE (HistorieID bigint PRIMARY KEY, KundeID int, Aktion int, Form nvarchar(10));
DECLARE @abHistorieID bigint = (SELECT MAX(HistorieID) FROM dbo.Historie) - @HistorieTiefe;
INSERT @h (HistorieID, KundeID, Aktion, Form)
SELECT h.HistorieID, i.KundeID, h.Aktion,
       CASE LEFT(LTRIM(CAST(h.XMLData AS nvarchar(max))), 1)
           WHEN N'{' THEN N'JSON' WHEN N'[' THEN N'JSON' WHEN N'<' THEN N'XML'
           ELSE CASE WHEN h.XMLData IS NULL THEN N'leer' ELSE N'anderes' END END
FROM dbo.Historie h
JOIN @ids i ON CAST(h.SatzID AS nvarchar(40)) = CAST(i.KundeID AS nvarchar(40))
WHERE h.HistorieID > @abHistorieID AND h.Tabelle = N'Kunde';
DECLARE @gefunden int = (SELECT COUNT(*) FROM @h);
PRINT N'Historie: durchsucht ab HistorieID ' + ISNULL(CAST(@abHistorieID AS nvarchar(20)), N'?') + N', gefunden: '
    + CAST(@gefunden AS nvarchar(10)) + N' Einträge zu den beiden Kunden.';

/* ---------- Ergebnis 1: Übersicht ---------- */
DECLARE @p TABLE (Nr int IDENTITY PRIMARY KEY, Pruefung nvarchar(100), Neu nvarchar(400), Maske nvarchar(400), NurAnsicht bit DEFAULT 0);

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Status',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i OUTER APPLY (
    SELECT ISNULL(s.Bezeichnung, N'?') + N' (' + CAST(k.KundeStatusID AS nvarchar(10)) + N')' AS v
    FROM dbo.Kunde k LEFT JOIN dbo.KundeStatus s ON s.KundeStatusID = k.KundeStatusID WHERE k.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske, NurAnsicht)
SELECT N'Geführt unter (Mitarbeiter)',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END), 1
FROM @ids i OUTER APPLY (
    SELECT ISNULL(m.Nachname, N'?') + N' · Login ' + ISNULL(m.Login, N'-') AS v
    FROM dbo.Kunde k LEFT JOIN dbo.Mitarbeiter m ON m.MitarbeiterID = k.MitarbeiterID WHERE k.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske, NurAnsicht)
SELECT N'Land',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END), 1
FROM @ids i OUTER APPLY (
    SELECT ISNULL(l.Alpha2, N'(leer)') AS v
    FROM dbo.Kunde k LEFT JOIN dbo.LandIso l ON l.LandIsoID = k.LandIsoID WHERE k.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Feste Werte: KundeNr / Wartung / Sanktionslisten / IDproveStatus',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i OUTER APPLY (
    SELECT ISNULL(CAST(k.KundeNr AS nvarchar(20)), N'leer') + N' / ' + ISNULL(CAST(k.Wartung AS nvarchar(20)), N'leer') + N' / '
         + ISNULL(CAST(k.Sanktionslisten AS nvarchar(20)), N'leer') + N' / ' + ISNULL(CAST(k.IDproveStatus AS nvarchar(20)), N'leer') AS v
    FROM dbo.Kunde k WHERE k.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Ansprechpartner: Anzahl / davon Hauptansprechpartner',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i CROSS APPLY (
    SELECT CAST(COUNT(*) AS nvarchar(10)) + N' / '
         + CAST(ISNULL(SUM(CASE WHEN a.Hauptansprechpartner = 1 THEN 1 ELSE 0 END), 0) AS nvarchar(10)) AS v
    FROM dbo.Ansprechpartner a WHERE a.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Adress-Einträge: Anzahl / Adresstyp',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i CROSS APPLY (
    SELECT CAST(COUNT(*) AS nvarchar(10)) + N' / '
         + ISNULL((SELECT TOP (1) ty.Bezeichnung + N' (' + CAST(ty.AdressTypID AS nvarchar(10)) + N')'
                   FROM dbo.KundeAdresse a2 JOIN dbo.AdressTyp ty ON ty.AdressTypID = a2.AdressTypID
                   WHERE a2.KundeID = i.KundeID ORDER BY a2.KundeAdresseID), N'-') AS v
    FROM dbo.KundeAdresse a WHERE a.KundeID = i.KundeID) t;

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Adress-Eintrag gleich der Adresse am Kunden',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i OUTER APPLY (
    SELECT TOP (1) CASE WHEN ISNULL(a.Firma, N'') = ISNULL(k.Firma, N'') AND ISNULL(a.Strasse, N'') = ISNULL(k.Strasse, N'')
                             AND ISNULL(a.Plz, N'') = ISNULL(k.Plz, N'') AND ISNULL(a.Ort, N'') = ISNULL(k.Ort, N'')
                             AND ISNULL(a.LandIsoID, -1) = ISNULL(k.LandIsoID, -1) THEN N'ja' ELSE N'nein' END AS v
    FROM dbo.Kunde k JOIN dbo.KundeAdresse a ON a.KundeID = k.KundeID WHERE k.KundeID = i.KundeID ORDER BY a.KundeAdresseID) t;

INSERT @p (Pruefung, Neu, Maske)
SELECT N'Historie zum Kunden: Einträge „angelegt“ (Aktion 1)',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i CROSS APPLY (
    SELECT CAST(COUNT(*) AS nvarchar(10)) AS v
    FROM @h h WHERE h.KundeID = i.KundeID AND h.Aktion = 1) t;

-- Die Kundenzentrale schreibt die Daten der Historie als JSON. Erwartet das alte CRM dort etwas
-- anderes (z. B. XML), kann es den Verlauf dieses Kunden womöglich nicht anzeigen.
INSERT @p (Pruefung, Neu, Maske)
SELECT N'Historie: Form der Daten',
       MAX(CASE WHEN i.Rolle = 'N' THEN t.v END), MAX(CASE WHEN i.Rolle = 'M' THEN t.v END)
FROM @ids i OUTER APPLY (
    SELECT TOP (1) h.Form AS v FROM @h h WHERE h.KundeID = i.KundeID AND h.Aktion = 1 ORDER BY h.HistorieID) t;

SELECT p.Pruefung AS [Prüfung], ISNULL(p.Neu, N'(fehlt)') AS [Neu (Kundenzentrale)], ISNULL(p.Maske, N'(fehlt)') AS [Maske (altes CRM)],
       CASE WHEN p.NurAnsicht = 1 THEN N'nur zur Ansicht'
            WHEN @VergleichID IS NULL THEN N'kein Vergleich'
            WHEN ISNULL(p.Neu, N'') = ISNULL(p.Maske, N'') THEN N'gleich'
            ELSE N'ANDERS - bitte ansehen' END AS Urteil
FROM @p p ORDER BY p.Nr;

/* ---------- Ergebnis 2: Spalten, die anders gefüllt sind ---------- */
DECLARE @t TABLE (Tabelle sysname, Schluessel sysname, NeuID int, MaskeID int);
INSERT @t VALUES
 (N'Kunde', N'KundeID', @KundeID, @VergleichID),
 (N'Ansprechpartner', N'AnsprechpartnerID',
    (SELECT TOP (1) AnsprechpartnerID FROM dbo.Ansprechpartner WHERE KundeID = @KundeID ORDER BY CASE WHEN Hauptansprechpartner = 1 THEN 0 ELSE 1 END, AnsprechpartnerID),
    (SELECT TOP (1) AnsprechpartnerID FROM dbo.Ansprechpartner WHERE KundeID = @VergleichID ORDER BY CASE WHEN Hauptansprechpartner = 1 THEN 0 ELSE 1 END, AnsprechpartnerID)),
 (N'KundeAdresse', N'KundeAdresseID',
    (SELECT MIN(KundeAdresseID) FROM dbo.KundeAdresse WHERE KundeID = @KundeID),
    (SELECT MIN(KundeAdresseID) FROM dbo.KundeAdresse WHERE KundeID = @VergleichID));

DECLARE @d TABLE (Tabelle sysname, Spalte sysname, Nr int, Zahl bit, Neu nvarchar(100), Maske nvarchar(100));
DECLARE @sql nvarchar(max) = N'';
SELECT @sql += N' UNION ALL SELECT N''' + t.Tabelle + N''', N''' + REPLACE(c.name, N'''', N'''''') + N''', ' + CAST(c.column_id AS nvarchar(10)) + N', '
     + CASE WHEN TYPE_NAME(c.system_type_id) IN (N'bit', N'tinyint', N'smallint', N'int', N'bigint', N'decimal', N'numeric') THEN N'1' ELSE N'0' END
     + N', (SELECT CONVERT(nvarchar(100), ' + QUOTENAME(c.name) + N') FROM dbo.' + QUOTENAME(t.Tabelle) + N' WHERE ' + QUOTENAME(t.Schluessel) + N' = ' + ISNULL(CAST(t.NeuID AS nvarchar(20)), N'NULL') + N')'
     + N', (SELECT CONVERT(nvarchar(100), ' + QUOTENAME(c.name) + N') FROM dbo.' + QUOTENAME(t.Tabelle) + N' WHERE ' + QUOTENAME(t.Schluessel) + N' = ' + ISNULL(CAST(t.MaskeID AS nvarchar(20)), N'NULL') + N')'
FROM @t t
JOIN sys.columns c ON c.object_id = OBJECT_ID(N'dbo.' + t.Tabelle)
WHERE t.NeuID IS NOT NULL AND t.MaskeID IS NOT NULL
  AND TYPE_NAME(c.system_type_id) NOT IN (N'timestamp', N'image', N'varbinary', N'binary');

IF @sql <> N''
BEGIN
    SET @sql = STUFF(@sql, 1, 11, N'');
    INSERT @d EXEC sys.sp_executesql @sql;
END

SELECT d.Tabelle, d.Spalte,
       CASE WHEN d.Neu IS NULL THEN N'(leer)' WHEN d.Neu = N'' THEN N'(leerer Text)' ELSE d.Neu END AS [Neu (Kundenzentrale)],
       CASE WHEN d.Maske IS NULL THEN N'(leer)' WHEN d.Maske = N'' THEN N'(leerer Text)' ELSE d.Maske END AS [Maske (altes CRM)],
       CASE WHEN d.Neu IS NULL THEN N'Die Maske füllt die Spalte, die Kundenzentrale lässt sie leer'
            WHEN d.Maske IS NULL THEN N'Die Kundenzentrale füllt die Spalte, die Maske lässt sie leer'
            ELSE N'anderer fester Wert' END AS Unterschied
FROM @d d
WHERE (d.Neu IS NULL AND d.Maske IS NOT NULL) OR (d.Neu IS NOT NULL AND d.Maske IS NULL)
   -- Zahlen und Ja/Nein-Felder mit anderem Wert - ohne die Nummern, die naturgemäß verschieden sind
   OR (d.Zahl = 1 AND d.Neu <> d.Maske
       AND d.Spalte NOT IN (N'KundeID', N'AnsprechpartnerID', N'KundeAdresseID', N'MitarbeiterID', N'LandIsoID'))
ORDER BY CASE d.Tabelle WHEN N'Kunde' THEN 1 WHEN N'Ansprechpartner' THEN 2 ELSE 3 END, d.Nr;

IF NOT EXISTS (SELECT 1 FROM @d)
    PRINT N'Ergebnis 2 ist leer, weil ein Vergleichseintrag (oder dessen Ansprechpartner/Adresse) fehlt.';

/* ---------- Ergebnis 3-6: beide Einträge vollständig ---------- */
SELECT CASE WHEN k.KundeID = @KundeID THEN N'Neu' ELSE N'Maske' END AS Eintrag, k.*
FROM dbo.Kunde k WHERE k.KundeID IN (@KundeID, @VergleichID) ORDER BY CASE WHEN k.KundeID = @KundeID THEN 0 ELSE 1 END;

SELECT CASE WHEN a.KundeID = @KundeID THEN N'Neu' ELSE N'Maske' END AS Eintrag, a.*
FROM dbo.Ansprechpartner a WHERE a.KundeID IN (@KundeID, @VergleichID) ORDER BY CASE WHEN a.KundeID = @KundeID THEN 0 ELSE 1 END, a.AnsprechpartnerID;

SELECT CASE WHEN a.KundeID = @KundeID THEN N'Neu' ELSE N'Maske' END AS Eintrag, a.*
FROM dbo.KundeAdresse a WHERE a.KundeID IN (@KundeID, @VergleichID) ORDER BY CASE WHEN a.KundeID = @KundeID THEN 0 ELSE 1 END, a.KundeAdresseID;

SELECT CASE WHEN x.KundeID = @KundeID THEN N'Neu' ELSE N'Maske' END AS Eintrag, h.*
FROM @h x JOIN dbo.Historie h ON h.HistorieID = x.HistorieID
ORDER BY CASE WHEN x.KundeID = @KundeID THEN 0 ELSE 1 END, h.HistorieID;
