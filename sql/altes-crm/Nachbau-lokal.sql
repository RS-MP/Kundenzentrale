/* ============================================================================================
   NUR FÜR DIE ENTWICKLUNG: Nachbau der CRM-Tabellen, die die Kundenzentrale anspricht
   --------------------------------------------------------------------------------------------
   Kein Abbild der echten Datenbank! Die Spalten stammen aus den Programmdateien des alten CRM
   (Klassen Kunde, Ansprechpartner, KundeAdresse, Historie …); Feldlängen, Bezeichnungen und
   alle Daten sind ausgedacht. Dient dazu, Kundenzentrale-Prozeduren.sql und den Ablauf in der
   Kundenzentrale lokal durchzuspielen, ohne das alte CRM zu berühren.

   Ausführen gegen eine leere lokale Datenbank (z. B. CRM_Nachbau auf (localdb)\MSSQLLocalDB).
   Niemals auf dem Server ausführen.
   ============================================================================================ */
SET NOCOUNT ON;
IF @@SERVERNAME NOT LIKE N'%LOCALDB%' OR DB_NAME() NOT LIKE N'%Nachbau%'
BEGIN
    RAISERROR(N'Der Nachbau gehört nur in eine lokale Datenbank, deren Name „Nachbau“ enthält.', 16, 1);
    SET NOEXEC ON;
END
GO

CREATE TABLE dbo.KundeStatus (KundeStatusID int NOT NULL PRIMARY KEY, Bezeichnung nvarchar(50) NULL);
CREATE TABLE dbo.AdressTyp (AdressTypID int NOT NULL PRIMARY KEY, Bezeichnung nvarchar(50) NULL);
CREATE TABLE dbo.LandIso (LandIsoID int IDENTITY(1,1) PRIMARY KEY, Bezeichnung nvarchar(100) NULL, Alpha2 nvarchar(2) NULL);
CREATE TABLE dbo.Mitarbeiter (
    MitarbeiterID int IDENTITY(1,1) PRIMARY KEY, Nachname nvarchar(50) NULL, Vorname nvarchar(50) NULL,
    Login nvarchar(50) NULL, MitarbeiterStatusID int NOT NULL DEFAULT 1);
CREATE TABLE dbo.Kunde (
    KundeID int IDENTITY(1,1) PRIMARY KEY,
    KundeStatusID int NOT NULL REFERENCES dbo.KundeStatus, VertriebspartnerID int NULL,
    MitarbeiterID int NOT NULL REFERENCES dbo.Mitarbeiter, KundeNr int NOT NULL,
    Firma nvarchar(50) NULL, Strasse nvarchar(50) NULL, Plz nvarchar(10) NULL, Ort nvarchar(50) NULL,
    LandIsoID int NULL, TelefonZentrale nvarchar(50) NULL, FaxZentrale nvarchar(50) NULL, Homepage nvarchar(50) NULL,
    Bemerkung nvarchar(max) NULL, KundeSeit datetime NOT NULL, FirmenZusatzIntern nvarchar(50) NULL,
    Wartung bit NOT NULL, Sanktionslisten bit NOT NULL, RSLastView datetime NULL, RSLastChange datetime NULL,
    IDproveStatus int NOT NULL, IDproveCheck datetime NULL, VATnumber nvarchar(20) NULL, VATnumberStatus int NULL);
CREATE TABLE dbo.Ansprechpartner (
    AnsprechpartnerID int IDENTITY(1,1) PRIMARY KEY, KundeID int NOT NULL REFERENCES dbo.Kunde,
    Anrede nvarchar(10) NULL, Titel nvarchar(50) NULL, Name nvarchar(50) NULL, Vorname nvarchar(50) NULL,
    Abteilung nvarchar(50) NULL, Telefon nvarchar(50) NULL, Fax nvarchar(50) NULL, eMail nvarchar(50) NULL,
    Bemerkung nvarchar(max) NULL, Hauptansprechpartner bit NOT NULL, Eindruck int NOT NULL,
    UpdateInfo bit NOT NULL, VertriebInfo bit NOT NULL, RSLastChange datetime NULL);
CREATE TABLE dbo.KundeAdresse (
    KundeAdresseID int IDENTITY(1,1) PRIMARY KEY, KundeID int NOT NULL REFERENCES dbo.Kunde,
    AdressTypID int NOT NULL REFERENCES dbo.AdressTyp, Firma nvarchar(50) NULL, Strasse nvarchar(50) NULL,
    Plz nvarchar(10) NULL, Ort nvarchar(50) NULL, LandIsoID int NULL, IDproveStatus int NOT NULL,
    IDproveCheck datetime NULL, RSLastChange datetime NULL);
CREATE TABLE dbo.Historie (
    HistorieID int IDENTITY(1,1) PRIMARY KEY, MitarbeiterID int NOT NULL, Tabelle nvarchar(50) NULL,
    SatzID int NOT NULL, XMLData nvarchar(max) NULL, Aktion int NOT NULL, Zeitpunkt datetime NULL);
CREATE TABLE dbo.KundenLizenz (KundenLizenzID int IDENTITY(1,1) PRIMARY KEY, KundeID int NOT NULL REFERENCES dbo.Kunde);
GO

INSERT dbo.KundeStatus VALUES (0, N'Interessent'), (1, N'Kunde');
INSERT dbo.AdressTyp VALUES (1, N'Rechnung'), (2, N'Hauptadresse');
INSERT dbo.LandIso (Bezeichnung, Alpha2) VALUES (N'Deutschland', N'DE'), (N'Österreich', N'AT'), (N'Schweiz', N'CH');
INSERT dbo.Mitarbeiter (Nachname, Vorname, Login) VALUES
    (N'Beispiel', N'Bea', N'bb'), (N'Muster', N'Max', N'mm'), (N'---', N'---', NULL);

-- Die Zählung beginnt wie im echten System in den 25.000ern (Werte ausgedacht)
DBCC CHECKIDENT (N'dbo.Kunde', RESEED, 25700) WITH NO_INFOMSGS;
INSERT dbo.Kunde (KundeStatusID, MitarbeiterID, KundeNr, Firma, Strasse, Plz, Ort, LandIsoID, KundeSeit, Wartung, Sanktionslisten, IDproveStatus, VATnumber)
VALUES (1, 1, 0, N'Testfirma Muster GmbH', N'Alte Gasse 1', N'70173', N'Stuttgart', 1, '2019-03-01', 0, 0, 0, NULL),
       (0, 2, 0, N'Testfirma Muster Holding AG', N'Ringstr. 9', N'80331', N'München', 1, '2021-06-15', 0, 0, 0, NULL),
       (1, 1, 0, N'Beispielbank eG', N'Marktplatz 3', N'71229', N'Leonberg', 1, '2015-01-10', 0, 0, 0, N'DE 123 456 789'),
       (0, 2, 0, N'Sägewerk 100% Holz & Söhne', N'Am Wald 5', N'72070', N'Tübingen', 1, '2023-09-01', 0, 0, 0, NULL);
INSERT dbo.KundenLizenz (KundeID) SELECT KundeID FROM dbo.Kunde WHERE Firma = N'Beispielbank eG';
INSERT dbo.KundenLizenz (KundeID) SELECT KundeID FROM dbo.Kunde WHERE Firma = N'Beispielbank eG';
PRINT N'Nachbau angelegt.';
GO
SET NOEXEC OFF;
GO
