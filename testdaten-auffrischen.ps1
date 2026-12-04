<#
.SYNOPSIS
  Ersetzt die Datenbank des Testsystems durch eine Kopie der Kundenzentrale-Datenbank.

.DESCRIPTION
  Ersetzt die Handarbeit aus DEPLOYMENT.md, T3. Auf dem Server als Administrator starten
  (das Konto braucht die Rolle sysadmin am SQL Server):

    .\testdaten-auffrischen.ps1

  Ablauf: Testsystem anhalten (app_offline.htm) -> Sicherung der Quelle ziehen (COPY_ONLY,
  verändert an der Quelle nichts) -> über die Testdatenbank zurückspielen -> Datenbank-Benutzer
  des Test-App-Pools zuordnen, den des Produktiv-App-Pools entfernen -> Sicherungsdatei löschen
  -> Testsystem starten.

  Danach hat das Testsystem alle Benutzer, Rollen, Einstellungen, Wiki-Einträge und Kundendaten
  der Kundenzentrale. Geheimnisse (Odoo-API-Key usw.) sind dort nicht lesbar und werden neu
  eingetragen; Dateien (Vorlagen, Ablage) kommen nicht mit.

  Die Kopie enthält echte Kundendaten. Die bisherigen Daten der Testdatenbank gehen verloren.
#>
[CmdletBinding()]
param(
    [string]$SqlServer = 'RS-W2019-01',
    [string]$Quelle = 'Kundenzentrale',
    [string]$Ziel = 'Kundenzentrale_Test',

    # Ordner des Testsystems (zum Anhalten und zur Kontrolle, dass es diese Datenbank benutzt)
    [string]$TestOrdner = 'C:\Kundenzentrale-Test',

    [string]$TestKonto = 'IIS APPPOOL\Kundenzentrale-Test',
    # Bekommt in der Testdatenbank kein Recht (DEPLOYMENT.md, T1)
    [string]$ProduktivKonto = 'IIS APPPOOL\Kundenzentrale',

    # Sicherungsdatei aus Sicht des SQL Servers; ohne Angabe im Sicherungsordner der Instanz
    [string]$Sicherung,
    # Die Sicherungsdatei enthält alle Kundendaten - sie wird am Ende gelöscht, außer mit diesem Schalter
    [switch]$SicherungBehalten,

    [string]$Adresse = 'https://rs-w2019-01:8443/Kundenzentrale-Test/',
    [switch]$OhneAufruf,

    # Name der Zieldatenbank als Bestätigung; ohne Angabe fragt das Skript nach
    [string]$Bestaetigen
)

$ErrorActionPreference = 'Stop'

function Write-Schritt([string]$text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Stop-Lauf([string]$text) { Write-Host ''; Write-Host "ABBRUCH: $text" -ForegroundColor Red; exit 1 }
function Get-Name([string]$name) { return '[' + $name.Replace(']', ']]') + ']' }

function Invoke-Sql([string]$sql, [hashtable]$werte = @{}, [string]$datenbank = 'master') {
    # LocalDB (nur Entwicklungsrechner, kein Netz) kann keine Verschlüsselung; der Server wird immer verschlüsselt angesprochen
    $verschluesselt = -not $SqlServer.StartsWith('(localdb)', [StringComparison]::OrdinalIgnoreCase)
    $verbindung = New-Object System.Data.SqlClient.SqlConnection(
        "Server=$SqlServer;Database=$datenbank;Integrated Security=True;Encrypt=$verschluesselt;TrustServerCertificate=True")
    $verbindung.Open()
    try {
        $befehl = $verbindung.CreateCommand()
        $befehl.CommandText = $sql
        $befehl.CommandTimeout = 0   # Sichern und Zurückspielen dauern
        foreach ($name in $werte.Keys) { [void]$befehl.Parameters.AddWithValue("@$name", $werte[$name]) }
        $tabelle = New-Object System.Data.DataTable
        $leser = $befehl.ExecuteReader()
        try { $tabelle.Load($leser) } finally { $leser.Close() }
        return , $tabelle
    }
    finally { $verbindung.Close() }
}

function Get-Wert([string]$sql, [hashtable]$werte = @{}, [string]$datenbank = 'master') {
    $tabelle = Invoke-Sql $sql $werte $datenbank
    if ($tabelle.Rows.Count -eq 0 -or $tabelle.Rows[0][0] -is [DBNull]) { return $null }
    return $tabelle.Rows[0][0]
}

# ---------------------------------------------------------------- Sicherungen vor dem ersten Schritt

if ($Ziel -notmatch 'Test') { Stop-Lauf "Die Zieldatenbank '$Ziel' trägt kein 'Test' im Namen - überschrieben wird nur eine Testdatenbank." }
if ($Ziel -eq $Quelle) { Stop-Lauf 'Quelle und Ziel sind dieselbe Datenbank.' }

$einstellungen = Join-Path $TestOrdner 'appsettings.Production.json'
if (-not (Test-Path $einstellungen)) { Stop-Lauf "Im Ordner $TestOrdner liegt keine appsettings.Production.json - das ist kein eingerichtetes Testsystem." }
$inhalt = Get-Content $einstellungen -Raw
if ($inhalt -notmatch '"Testsystem"\s*:\s*true') { Stop-Lauf "$TestOrdner ist kein Testsystem (Instanz:Testsystem = true fehlt)." }
if ($inhalt -notmatch "Database\s*=\s*$([regex]::Escape($Ziel))\s*;") {
    Stop-Lauf "Das Testsystem in $TestOrdner benutzt nicht die Datenbank '$Ziel' (laut appsettings.Production.json)."
}

Write-Schritt "SQL Server $SqlServer"
if ((Get-Wert "SELECT IS_SRVROLEMEMBER('sysadmin')") -ne 1) {
    Stop-Lauf "Das Konto $env:USERDOMAIN\$env:USERNAME ist am SQL Server kein sysadmin - Sichern und Zurückspielen gehen so nicht."
}
if ($null -eq (Get-Wert 'SELECT DB_ID(@n)' @{ n = $Quelle })) { Stop-Lauf "Die Quelldatenbank '$Quelle' gibt es nicht." }
if ($TestKonto -and $null -eq (Get-Wert 'SELECT SUSER_ID(@n)' @{ n = $TestKonto })) {
    Stop-Lauf "Am SQL Server fehlt die Anmeldung '$TestKonto' (DEPLOYMENT.md, T1: CREATE LOGIN ... FROM WINDOWS)."
}
$zielGibtEs = $null -ne (Get-Wert 'SELECT DB_ID(@n)' @{ n = $Ziel })
$kunden = Get-Wert "SELECT COUNT(*) FROM $(Get-Name $Quelle).sys.tables"
Write-Host "  Quelle: $Quelle ($kunden Tabellen)"
Write-Host "  Ziel:   $Ziel $(if ($zielGibtEs) { '(wird überschrieben)' } else { '(wird neu angelegt)' })"

Write-Host ''
Write-Host "Die Datenbank $Ziel wird durch eine Kopie von $Quelle ersetzt." -ForegroundColor Yellow
Write-Host 'Die Kopie enthält echte Kundendaten; die bisherigen Testdaten gehen verloren.'
if (-not $Bestaetigen) { $Bestaetigen = Read-Host "Zum Fortfahren bitte den Namen der Zieldatenbank eintippen ($Ziel)" }
if ($Bestaetigen -cne $Ziel) { Stop-Lauf 'Nicht bestätigt - es wurde nichts verändert.' }

# ---------------------------------------------------------------- Sicherungsdatei und Dateipfade

if (-not $Sicherung) {
    $ordner = Get-Wert "SELECT CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS nvarchar(4000))"
    if (-not $ordner) {
        # ältere SQL-Server-Versionen kennen die Eigenschaft nicht
        $ordner = Get-Wert ("DECLARE @p nvarchar(4000); EXEC master.dbo.xp_instance_regread N'HKEY_LOCAL_MACHINE', " +
            "N'Software\Microsoft\MSSQLServer\MSSQLServer', N'BackupDirectory', @p OUTPUT; SELECT @p")
    }
    if (-not $ordner) { Stop-Lauf 'Der Sicherungsordner der Instanz ist nicht zu ermitteln - bitte -Sicherung <Datei.bak> angeben.' }
    $Sicherung = Join-Path $ordner "$($Quelle)_fuer_Testsystem_$(Get-Date -Format 'yyyyMMdd_HHmmss').bak"
}

$offline = Join-Path $TestOrdner 'app_offline.htm'
$zielName = Get-Name $Ziel
$zurueckgespielt = $false
try {
    Write-Schritt 'Testsystem anhalten'
    Set-Content -Path $offline -Encoding UTF8 -Value @'
<!doctype html><html lang="de"><head><meta charset="utf-8"><title>Kundenzentrale Testsystem</title></head>
<body style="font-family:Segoe UI,sans-serif;margin:15vh auto;max-width:32em;text-align:center">
<h1>Das Testsystem bekommt gerade frische Daten</h1>
<p>Das dauert einige Minuten. Bitte die Seite danach neu laden (Strg+F5).</p>
</body></html>
'@

    Write-Schritt "Sicherung von $Quelle"
    [void](Invoke-Sql "BACKUP DATABASE $(Get-Name $Quelle) TO DISK = @datei WITH COPY_ONLY, INIT, CHECKSUM" @{ datei = $Sicherung })
    Write-Host "  $Sicherung"

    # Logische Dateinamen der Sicherung und wohin sie im Ziel gehören
    $dateien = Invoke-Sql 'RESTORE FILELISTONLY FROM DISK = @datei' @{ datei = $Sicherung }
    $daten = @($dateien.Rows | Where-Object { $_.Type -eq 'D' })
    $protokoll = @($dateien.Rows | Where-Object { $_.Type -eq 'L' })
    if ($daten.Count -ne 1 -or $protokoll.Count -ne 1) {
        Stop-Lauf "Die Sicherung hat $($daten.Count) Daten- und $($protokoll.Count) Protokolldateien - dieses Skript kann nur je eine."
    }
    if ($zielGibtEs) {
        # Die Dateien der Testdatenbank bleiben, wo sie sind
        $datenPfad = Get-Wert "SELECT physical_name FROM sys.master_files WHERE database_id = DB_ID(@n) AND type_desc = 'ROWS'" @{ n = $Ziel }
        $protokollPfad = Get-Wert "SELECT physical_name FROM sys.master_files WHERE database_id = DB_ID(@n) AND type_desc = 'LOG'" @{ n = $Ziel }
    }
    else {
        $datenPfad = Join-Path (Get-Wert "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000))") "$Ziel.mdf"
        $protokollPfad = Join-Path (Get-Wert "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000))") "$($Ziel)_log.ldf"
    }

    Write-Schritt "Zurückspielen über $Ziel"
    if ($zielGibtEs) {
        # Offline statt Einzelbenutzer: so kann sich während des Zurückspielens niemand dazwischendrängen
        [void](Invoke-Sql "ALTER DATABASE $zielName SET OFFLINE WITH ROLLBACK IMMEDIATE")
    }
    try {
        [void](Invoke-Sql ("RESTORE DATABASE $zielName FROM DISK = @datei WITH REPLACE, CHECKSUM, " +
                'MOVE @daten TO @datenPfad, MOVE @protokoll TO @protokollPfad') @{
                datei = $Sicherung; daten = $daten[0].LogicalName; datenPfad = $datenPfad
                protokoll = $protokoll[0].LogicalName; protokollPfad = $protokollPfad
            })
        $zurueckgespielt = $true
    }
    catch {
        if ($zielGibtEs) {
            # Die alte Testdatenbank wieder ans Netz nehmen, damit das Testsystem nicht ohne Datenbank dasteht
            try { [void](Invoke-Sql "ALTER DATABASE $zielName SET ONLINE") } catch { }
        }
        throw
    }
    [void](Invoke-Sql "ALTER DATABASE $zielName SET MULTI_USER")
    Write-Host "  $datenPfad"

    Write-Schritt 'Datenbank-Benutzer'
    if ($TestKonto) {
        $konto = Get-Name $TestKonto
        [void](Invoke-Sql @"
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @n) ALTER USER $konto WITH LOGIN = $konto;
ELSE CREATE USER $konto FOR LOGIN $konto;
ALTER ROLE db_datareader ADD MEMBER $konto;
ALTER ROLE db_datawriter ADD MEMBER $konto;
ALTER ROLE db_ddladmin ADD MEMBER $konto;
"@ @{ n = $TestKonto } $Ziel)
        Write-Host "  ${TestKonto}: lesen, schreiben, Tabellen ändern"
    }
    if ($ProduktivKonto -and $null -ne (Get-Wert 'SELECT DATABASE_PRINCIPAL_ID(@n)' @{ n = $ProduktivKonto } $Ziel)) {
        try {
            [void](Invoke-Sql "DROP USER $(Get-Name $ProduktivKonto)" @{} $Ziel)
            Write-Host "  ${ProduktivKonto}: aus der Testdatenbank entfernt"
        }
        catch {
            Write-Host "  WARNUNG: $ProduktivKonto ließ sich nicht aus der Testdatenbank entfernen ($($_.Exception.Message))" -ForegroundColor Yellow
        }
    }
    $uebrige = @((Invoke-Sql ("SELECT name FROM sys.database_principals WHERE type IN ('S','U','G') " +
                "AND name NOT IN ('dbo','guest','INFORMATION_SCHEMA','sys') ORDER BY name") @{} $Ziel).Rows | ForEach-Object { $_.name })
    Write-Host "  Benutzer in $Ziel jetzt: $($uebrige -join ', ')"
}
finally {
    # Die Sicherung enthält alle Kundendaten - nicht liegen lassen
    if (-not $SicherungBehalten -and $Sicherung) {
        if (Test-Path $Sicherung) {
            Remove-Item $Sicherung -Force
            Write-Host ''
            Write-Host "Sicherungsdatei gelöscht: $Sicherung"
        }
        elseif ($zurueckgespielt) {
            Write-Host ''
            Write-Host "WARNUNG: Die Sicherungsdatei ist von hier nicht erreichbar und liegt noch auf dem SQL Server: $Sicherung - bitte dort löschen (enthält alle Kundendaten)." -ForegroundColor Yellow
        }
    }
    if (Test-Path $offline) { Remove-Item $offline -Force }
}

if (-not $OhneAufruf -and $Adresse) {
    Write-Schritt "Aufruf $Adresse"
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        # Der erste Start wendet Migrationen an und stellt die Verzeichnisse auf die Test-Ablage um
        $antwort = (Invoke-WebRequest -Uri $Adresse -UseDefaultCredentials -UseBasicParsing -TimeoutSec 300).StatusCode
    }
    catch { $antwort = $_.Exception.Message }
    if ($antwort -ne 200) {
        Write-Host ''
        Write-Host "DATEN ZURÜCKGESPIELT, ABER DAS TESTSYSTEM ANTWORTET NICHT: $antwort" -ForegroundColor Red
        Write-Host '  Läuft im Testsystem ein älterer Programmstand als in der Kundenzentrale? Dann erst den aktuellen Stand einspielen (veroeffentlichen.ps1 -Ziel Test).'
        exit 2
    }
    Write-Host '  Antwort 200 - das Testsystem läuft'
}

Write-Host ''
Write-Host "Fertig: $Ziel ist eine Kopie von $Quelle (Stand $(Get-Date -Format 'dd.MM.yyyy HH:mm'))." -ForegroundColor Green
Write-Host 'Im Testsystem neu einzutragen: Odoo-API-Key und Odoo-Testdatenbank, Zugangsdaten der Outlook-Anbindung, Einkaufsstaffel des Margenrechners.'
