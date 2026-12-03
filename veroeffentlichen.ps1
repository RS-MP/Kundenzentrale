<#
.SYNOPSIS
  Baut die Kundenzentrale und spielt sie ins Test- oder Produktivsystem ein.

.DESCRIPTION
  Ersetzt das Update-Ritual von Hand (DEPLOYMENT.md, T2):

    .\veroeffentlichen.ps1 -Ziel Test        baut frisch (Schwachstellen-Scan, Tests, publish)
                                             und spielt ins Testsystem ein
    .\veroeffentlichen.ps1 -Ziel Produktiv   spielt GENAU den Stand ein, der im Testsystem
                                             liegt - es wird nicht neu gebaut
    .\veroeffentlichen.ps1 -Ziel NurBauen    baut nur den Ordner publish

  Das Einspielen braucht nur Schreibrecht auf den Zielordner: Die Datei app_offline.htm
  hält die Anwendung an und gibt die Dateien frei, der IIS selbst wird nicht angefasst.
  appsettings.Production.json im Ziel bleibt liegen.

  Zielordner: Das Testsystem liegt unter \\RS-W2019-01\Kundenzentrale-Test (Freigabe seit
  03.12.2026). Für das Produktivsystem -Pfad angeben oder die Umgebungsvariable
  KUNDENZENTRALE_PFAD_PRODUKTIV setzen (Freigabepfad, kein Geheimnis).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Test', 'Produktiv', 'NurBauen')]
    [string]$Ziel,

    # Zielordner; ohne Angabe gilt die Umgebungsvariable zum Ziel
    [string]$Pfad,

    # Ordner des Testsystems für den Abgleich vor dem Einspielen ins Produktivsystem
    [string]$TestPfad = $(if ($env:KUNDENZENTRALE_PFAD_TEST) { $env:KUNDENZENTRALE_PFAD_TEST } else { '\\RS-W2019-01\Kundenzentrale-Test' }),

    # Adresse für den Aufruf nach dem Einspielen; ohne Angabe die Adresse zum Ziel
    [string]$Adresse,

    # Vorhandenen Ordner publish einspielen, nicht neu bauen (nur Ziel Test)
    [switch]$OhneBau,

    [switch]$OhneTests,

    # Nach dem Einspielen nicht per HTTP prüfen, ob die Anwendung antwortet
    [switch]$OhneAufruf,

    # Produktiv einspielen, obwohl der Stand nicht mit dem Testsystem verglichen werden kann
    [switch]$OhneTestabgleich
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$publish = Join-Path $PSScriptRoot 'publish'
$standDatei = 'stand.txt'

function Write-Schritt([string]$text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Stop-Lauf([string]$text) { Write-Host ''; Write-Host "ABBRUCH: $text" -ForegroundColor Red; exit 1 }

# ---------------------------------------------------------------- Bauen

function Invoke-Bau {
    Write-Schritt 'Schwachstellen-Scan der Pakete'
    $json = (dotnet list Rausoft.Erp.slnx package --vulnerable --include-transitive --format json | Out-String)
    if ($LASTEXITCODE -ne 0) { Stop-Lauf 'Der Schwachstellen-Scan ist fehlgeschlagen.' }
    $bericht = $json | ConvertFrom-Json
    # Ein Projekt ohne anfällige Pakete hat im Bericht nur seinen Pfad
    $anfaellig = @($bericht.projects | Where-Object { $_.frameworks })
    if ($anfaellig.Count -gt 0) {
        $anfaellig | ForEach-Object { Write-Host "  anfällige Pakete in $($_.path)" -ForegroundColor Yellow }
        Stop-Lauf 'Es gibt anfällige Pakete - erst die Pakete heben (dotnet list Rausoft.Erp.slnx package --vulnerable --include-transitive).'
    }
    Write-Host '  keine anfälligen Pakete'

    if (-not $OhneTests) {
        Write-Schritt 'Tests'
        dotnet test Rausoft.Erp.slnx --nologo -v q
        if ($LASTEXITCODE -ne 0) { Stop-Lauf 'Die Tests sind nicht grün - es wird nichts veröffentlicht.' }
    }

    Write-Schritt 'publish frisch bauen'
    # publish -o räumt nie auf: ohne das Löschen sammeln sich alte Assembly-Stände
    if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
    dotnet publish src/Rausoft.Erp.Api -c Release -o $publish --nologo -v q
    if ($LASTEXITCODE -ne 0) { Stop-Lauf 'dotnet publish ist fehlgeschlagen.' }

    # Stand festhalten: daran erkennt man später, was im Test- und im Produktivsystem liegt
    $commit = (git rev-parse --short HEAD | Out-String).Trim()
    $offen = @(git status --porcelain -- src)
    $zusatz = ''
    if ($offen.Count -gt 0) { $zusatz = ' + nicht committete Änderungen' }
    $stand = "Stand $commit$zusatz, gebaut $(Get-Date -Format 'dd.MM.yyyy HH:mm:ss') auf $env:COMPUTERNAME"
    Set-Content -Path (Join-Path $publish $standDatei) -Value $stand -Encoding UTF8
    Write-Host "  $stand"
}

# ---------------------------------------------------------------- Einspielen

function Get-Stand([string]$ordner) {
    $datei = Join-Path $ordner $standDatei
    if (Test-Path $datei) { return (Get-Content $datei -Raw -Encoding UTF8).Trim() }
    return $null
}

function Test-IstTestsystem([string]$ordner) {
    $datei = Join-Path $ordner 'appsettings.Production.json'
    if (-not (Test-Path $datei)) {
        Stop-Lauf "Im Zielordner $ordner liegt keine appsettings.Production.json - das ist keine eingerichtete Kundenzentrale."
    }
    return [bool]((Get-Content $datei -Raw) -match '"Testsystem"\s*:\s*true')
}

function Wait-Freigabe([string]$ordner) {
    # Die Anwendung fährt herunter, sobald app_offline.htm da ist; erst dann sind die DLLs überschreibbar
    $dll = Join-Path $ordner 'Rausoft.Erp.Api.dll'
    if (-not (Test-Path $dll)) { return }
    for ($i = 0; $i -lt 60; $i++) {
        try {
            $strom = [System.IO.File]::Open($dll, 'Open', 'ReadWrite', 'None')
            $strom.Close()
            return
        }
        catch { Start-Sleep -Seconds 1 }
    }
    Stop-Lauf "Die Anwendung gibt ihre Dateien nach 60 Sekunden nicht frei. app_offline.htm liegt noch im Ziel - nach dem Klären löschen."
}

function Get-Antwort([string]$url, [int]$sekunden) {
    # Liefert den HTTP-Status als Zahl oder den Fehlertext
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        return (Invoke-WebRequest -Uri $url -UseDefaultCredentials -UseBasicParsing -TimeoutSec $sekunden).StatusCode
    }
    catch { return $_.Exception.Message }
}

function Test-LeserechtIis([string]$ordner) {
    # Der App-Pool muss den Ordner lesen können. Der Freigabe-Assistent von Windows ersetzt die
    # Rechte am Ordner durch die gewählten Benutzer - dann fehlt der App-Pool und der IIS meldet 500.
    $wer = @((Get-Acl $ordner).Access | ForEach-Object { $_.IdentityReference.Value })
    return [bool]($wer -match 'IIS APPPOOL|IIS_IUSRS|S-1-5-82-|\\Benutzer$|\\Users$|Authentifizierte Benutzer|Authenticated Users|^Jeder$|^Everyone$')
}

function Invoke-Einspielen([string]$ordner, [string]$url) {
    $neu = Get-Stand $publish
    if (-not $neu) { Stop-Lauf "Im Ordner publish fehlt $standDatei - bitte mit diesem Skript bauen." }

    Write-Schritt "Einspielen nach $ordner"
    $bisher = Get-Stand $ordner
    if (-not $bisher) { $bisher = '(unbekannt - noch nie mit diesem Skript eingespielt)' }
    Write-Host "  bisher: $bisher"
    Write-Host "  neu:    $neu"

    if (-not (Test-LeserechtIis $ordner)) {
        Stop-Lauf ("Am Ordner $ordner hat weder der App-Pool noch eine Gruppe wie Benutzer ein Leserecht - " +
            "die Anwendung könnte nach dem Neustart nicht mehr starten (IIS meldet dann 500). " +
            "Auf dem Server z. B.: icacls ""C:\<Ordner>"" /grant ""IIS APPPOOL\<Pool>:(OI)(CI)RX""")
    }
    $vorher = $null
    if (-not $OhneAufruf -and $url) {
        # Merken, ob die Anwendung vor dem Einspielen lief - sonst ist ein Fehler danach nicht zuzuordnen
        $vorher = Get-Antwort $url 60
        Write-Host "  vor dem Einspielen: Antwort $vorher"
    }

    $offline = Join-Path $ordner 'app_offline.htm'
    Set-Content -Path $offline -Encoding UTF8 -Value @'
<!doctype html><html lang="de"><head><meta charset="utf-8"><title>Kundenzentrale</title></head>
<body style="font-family:Segoe UI,sans-serif;margin:15vh auto;max-width:32em;text-align:center">
<h1>Die Kundenzentrale wird gerade aktualisiert</h1>
<p>Das dauert etwa eine Minute. Bitte die Seite danach neu laden (Strg+F5).</p>
</body></html>
'@
    Wait-Freigabe $ordner

    # Der Ordner ist versteckt; ohne das Leeren sammeln sich alte Assembly-Stände
    $framework = Join-Path $ordner 'wwwroot\_framework'
    if (Test-Path $framework) { Remove-Item $framework -Recurse -Force }

    robocopy $publish $ordner /E /XF appsettings.Production.json app_offline.htm /R:3 /W:2 /NFL /NDL /NP /NJH | Out-Host
    if ($LASTEXITCODE -ge 8) {
        Stop-Lauf "Das Kopieren ist fehlgeschlagen (robocopy $LASTEXITCODE). app_offline.htm bleibt liegen, damit niemand einen halben Stand sieht - nach dem Klären erneut einspielen."
    }
    $global:LASTEXITCODE = 0

    Remove-Item $offline -Force

    $wasm = @(Get-ChildItem $framework -Force -Filter 'Rausoft.Erp.Web*.wasm').Count
    if ($wasm -ne 1) { Write-Host "  WARNUNG: $wasm Dateien Rausoft.Erp.Web*.wasm im Ziel (erwartet: 1)" -ForegroundColor Yellow }

    if (-not $OhneAufruf -and $url) {
        Write-Schritt "Aufruf $url"
        # Der erste Start wendet Migrationen an - das kann dauern
        $nachher = Get-Antwort $url 180
        if ($nachher -ne 200) {
            Write-Host ''
            Write-Host "EINGESPIELT, ABER DIE ANWENDUNG ANTWORTET NICHT: $nachher" -ForegroundColor Red
            Write-Host "  vor dem Einspielen: $vorher"
            Write-Host "  Im Ziel liegt jetzt: $neu"
            exit 2
        }
        Write-Host '  Antwort 200 - die Anwendung läuft'
    }

    Write-Host ''
    Write-Host "Fertig: $Ziel hat jetzt $neu" -ForegroundColor Green
    Write-Host 'Im Browser einmal Strg+F5.'
}

# ---------------------------------------------------------------- Ablauf

if ($Ziel -eq 'NurBauen') {
    Invoke-Bau
    exit 0
}

if (-not $Pfad) {
    if ($Ziel -eq 'Test') { $Pfad = $TestPfad } else { $Pfad = $env:KUNDENZENTRALE_PFAD_PRODUKTIV }
}
if (-not $Pfad) {
    Stop-Lauf "Kein Zielordner: -Pfad angeben oder die Umgebungsvariable KUNDENZENTRALE_PFAD_$($Ziel.ToUpper()) setzen."
}
if (-not (Test-Path $Pfad)) { Stop-Lauf "Der Zielordner $Pfad ist nicht erreichbar." }
if (-not $Adresse) {
    if ($Ziel -eq 'Test') { $Adresse = 'https://rs-w2019-01:8443/Kundenzentrale-Test/' } else { $Adresse = 'https://rs-w2019-01:8443/Kundenzentrale/' }
}

# Verwechslung ausschließen: Das Ziel muss zu dem passen, was dort eingerichtet ist
$istTest = Test-IstTestsystem $Pfad
if ($Ziel -eq 'Test' -and -not $istTest) {
    Stop-Lauf "$Pfad ist kein Testsystem (in appsettings.Production.json fehlt Instanz:Testsystem = true)."
}
if ($Ziel -eq 'Produktiv' -and $istTest) {
    Stop-Lauf "$Pfad ist ein Testsystem - für -Ziel Produktiv das falsche Ziel."
}

if ($Ziel -eq 'Test') {
    if (-not $OhneBau) { Invoke-Bau }
    Invoke-Einspielen $Pfad $Adresse
    exit 0
}

# Produktiv: nie neu bauen, nur was im Testsystem lief
$neu = Get-Stand $publish
if (-not $neu) { Stop-Lauf "Im Ordner publish fehlt $standDatei - erst mit -Ziel Test bauen und im Testsystem prüfen." }
if ($OhneTestabgleich) {
    Write-Host 'WARNUNG: Der Stand wird nicht mit dem Testsystem verglichen.' -ForegroundColor Yellow
}
else {
    if (-not $TestPfad -or -not (Test-Path $TestPfad)) {
        Stop-Lauf 'Der Ordner des Testsystems ist nicht erreichbar (-TestPfad oder KUNDENZENTRALE_PFAD_TEST) - der Stand lässt sich nicht vergleichen.'
    }
    $imTest = Get-Stand $TestPfad
    if ($imTest -ne $neu) {
        Stop-Lauf "Der Ordner publish ist nicht der Stand aus dem Testsystem.`n  publish:    $neu`n  Testsystem: $imTest`nErst mit -Ziel Test einspielen und prüfen."
    }
}
Write-Host ''
Write-Host "Ins PRODUKTIVSYSTEM wird eingespielt: $neu" -ForegroundColor Yellow
Write-Host "Ziel: $Pfad"
$antwort = Read-Host 'Zum Fortfahren bitte Produktiv eintippen'
if ($antwort -cne 'Produktiv') { Stop-Lauf 'Nicht bestätigt - es wurde nichts verändert.' }
Invoke-Einspielen $Pfad $Adresse
