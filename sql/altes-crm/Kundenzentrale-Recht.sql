/* ============================================================================================
   Kundenzentrale -> altes CRM: Recht für das Konto der Kundenzentrale
   --------------------------------------------------------------------------------------------
   Das Konto darf in der CRM-Datenbank NUR die Prozeduren im Schema [Kundenzentrale] ausführen.
   Es bekommt kein Lese- und kein Schreibrecht auf die Tabellen und braucht kein Kennwort
   (Windows-Anmeldung des App-Pools).

   Ausführen (SSMS): die richtige Datenbank oben auswählen, @konto anpassen, ausführen.

     Datenbank   Konto (App-Pool)
     ---------   ----------------------------------
     CRM_Test    IIS APPPOOL\Kundenzentrale-Test
     CRM         IIS APPPOOL\Kundenzentrale

   Das Test-Konto bekommt KEIN Recht auf CRM, das Produktiv-Konto keines auf CRM_Test.
   Rückbau: DROP USER [<Konto>] in der jeweiligen Datenbank.
   ============================================================================================ */
SET NOCOUNT ON;

DECLARE @konto sysname = N'IIS APPPOOL\Kundenzentrale-Test';   -- <== anpassen

IF SCHEMA_ID(N'Kundenzentrale') IS NULL
BEGIN
    RAISERROR(N'Das Schema Kundenzentrale fehlt - zuerst Kundenzentrale-Prozeduren.sql ausführen.', 16, 1);
    RETURN;
END
IF SUSER_ID(@konto) IS NULL
BEGIN
    RAISERROR(N'Die SQL-Anmeldung %s gibt es nicht. Der App-Pool muss existieren und die Anmeldung angelegt sein (DEPLOYMENT.md).', 16, 1, @konto);
    RETURN;
END
IF DB_NAME() = N'CRM' AND @konto LIKE N'%Test%'
BEGIN
    RAISERROR(N'Ein Test-Konto bekommt kein Recht auf die echte CRM-Datenbank.', 16, 1);
    RETURN;
END

DECLARE @sql nvarchar(max) = N'';
IF DATABASE_PRINCIPAL_ID(@konto) IS NULL
    SET @sql += N'CREATE USER ' + QUOTENAME(@konto) + N' FOR LOGIN ' + QUOTENAME(@konto) + N'; ';
SET @sql += N'GRANT EXECUTE ON SCHEMA::Kundenzentrale TO ' + QUOTENAME(@konto) + N';';
EXEC (@sql);

PRINT N'Fertig: ' + @konto + N' darf in ' + DB_NAME() + N' die Prozeduren im Schema Kundenzentrale ausführen - sonst nichts.';
