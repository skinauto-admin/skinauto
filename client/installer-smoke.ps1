<#
Installs a packed release the way a user does, runs the installed copy, then uninstalls it - checking each step left the
machine the way it should. Unit and integration tests run the code from bin; only this exercises what ships: the Velopack
installer, the ReadyToRun assemblies, the embedded SPA and the first-run migrations, as one installed app.

Used by .github/workflows/client-installer.yml after publish.sh. Runnable locally, but it installs into and removes from the
real per-user location, so it refuses to touch an app that is already installed.

Usage: powershell -File client/installer-smoke.ps1 -Version 1.2.3
#>
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $ReleaseDir = (Join-Path $PSScriptRoot 'artifacts\releases'),
    [string] $PackId = 'SkinAuto',
    [string] $Title = 'SkinAuto',
    [string] $LogDir = (Join-Path ([IO.Path]::GetTempPath()) "skinauto-installer-smoke")
)

$ErrorActionPreference = 'Stop'

$setup = Join-Path $ReleaseDir "$PackId-win-Setup.exe"
$installDir = Join-Path $env:LOCALAPPDATA $PackId
$exe = Join-Path $installDir 'current\SkinAuto.Client.Shell.exe'
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$PackId"
$shortcuts = @(
    (Join-Path ([Environment]::GetFolderPath('Programs')) "$Title.lnk"),
    (Join-Path ([Environment]::GetFolderPath('Desktop')) "$Title.lnk"))
$dataDir = Join-Path $LogDir 'data'
$secret = [guid]::NewGuid().ToString('N')
$base = $null

function Assert-That([bool] $condition, [string] $what) {
    if (-not $condition) { throw "FAILED: $what" }
    Write-Host "ok - $what"
}

function Stop-Installed {
    Get-Process -Name 'SkinAuto.Client.Shell' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -like "$installDir\*" } |
        ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit(15000) | Out-Null }
}

function Invoke-Local([string] $path, [switch] $WithSecret) {
    $headers = @{}
    if ($WithSecret) { $headers['X-Local-Secret'] = $secret }
    # Windows PowerShell 5.1 has no -SkipHttpErrorCheck: a non-2xx throws, and the 401 check needs its status code back.
    try { Invoke-WebRequest -Uri "$base$path" -Headers $headers -UseBasicParsing -TimeoutSec 10 }
    catch { if ($null -eq $_.Exception.Response) { throw }; [pscustomobject]@{ StatusCode = [int]$_.Exception.Response.StatusCode; Content = '' } }
}

if (-not (Test-Path $setup)) { throw "No installer at $setup - run publish.sh first." }
if (Test-Path $exe) { throw "$PackId is already installed at $installDir; uninstall it first, this script would remove it." }
Remove-Item $LogDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dataDir | Out-Null

# A failed check must not leave the app behind: a local rerun would refuse to start, and a stray copy keeps running. Only
# for an install this run made - the already-installed refusal above must never remove someone's real app.
$installedHere = $false
trap {
    if ($installedHere -and (Test-Path $exe)) {
        Stop-Installed
        Start-Process (Join-Path $installDir 'Update.exe') -ArgumentList '--uninstall', '--silent' -Wait
    }
    break
}

Write-Host "== Install"
$installedHere = $true
$installer = Start-Process $setup -ArgumentList '--silent', '--log', (Join-Path $LogDir 'setup.log') -PassThru -Wait
Assert-That ($installer.ExitCode -eq 0) "installer exits 0 (got $($installer.ExitCode))"
Assert-That (Test-Path $exe) "app is installed at $exe"
Assert-That (Test-Path (Join-Path $installDir 'Update.exe')) "updater is installed beside it"
Assert-That (Test-Path (Join-Path $installDir 'current\appsettings.json')) "appsettings ship with it"
Assert-That (([xml](Get-Content (Join-Path $installDir 'current\sq.version'))).package.metadata.version -eq $Version) "installed version is $Version"
$entry = Get-ItemProperty $uninstallKey -ErrorAction SilentlyContinue
Assert-That ($null -ne $entry -and $entry.DisplayName -eq $Title) "Add/Remove Programs lists '$Title'"
foreach ($s in $shortcuts) { Assert-That (Test-Path $s) "shortcut $s" }

# Setup starts the app once it finishes; that copy would hold the single-instance lock, so it makes way for the probed one.
Stop-Installed

Write-Host "== Run the installed app"
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.WorkingDirectory = Split-Path $exe
$start.UseShellExecute = $false
# Headless: a CI runner has no desktop for the window, and the local API is the whole app behind it anyway.
$start.Environment['SKINAUTO_HEADLESS'] = '1'
$start.Environment['SKINAUTO_LOCAL_SECRET'] = $secret
$start.Environment['DataDirectory'] = $dataDir
# The shipped appsettings may leave Server:BaseUrl empty (it is filled in at go-live), and startup validates it. Any absolute
# URL passes; nothing here needs the server to answer.
$start.Environment['Server__BaseUrl'] = 'http://127.0.0.1:59999'
$app = [Diagnostics.Process]::Start($start)
try {
    # Production binds 127.0.0.1:0 in code, over any ASPNETCORE_URLS, and never logs the port; the socket it listens on says.
    $deadline = (Get-Date).AddSeconds(90)
    $page = $null
    while (-not $app.HasExited -and (Get-Date) -lt $deadline) {
        $listener = Get-NetTCPConnection -OwningProcess $app.Id -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($listener) {
            $script:base = "http://127.0.0.1:$($listener.LocalPort)"
            try { $page = Invoke-Local '/'; if ($page.StatusCode -eq 200) { break } } catch { }
        }
        Start-Sleep -Seconds 1
    }
    Assert-That (-not $app.HasExited) "app is still running (exit code $(if ($app.HasExited) { $app.ExitCode }))"
    Assert-That ($null -ne $page -and $page.StatusCode -eq 200) "app answers on its local port ($base) within 90s"
    Assert-That ($page.Content -match '<div id="root"') "embedded frontend is served"
    Assert-That ((Invoke-Local '/api/bot/status').StatusCode -eq 401) "local API refuses a call without the secret"
    # The SPA fallback answers any unknown path with index.html and a 200, so only a JSON body proves an endpoint ran.
    foreach ($path in '/api/bot/status', '/api/settings') {
        $reply = Invoke-Local $path -WithSecret
        Assert-That ($reply.StatusCode -eq 200 -and $reply.Headers['Content-Type'] -like 'application/json*') "local API answers $path with JSON (got $($reply.StatusCode) $($reply.Headers['Content-Type']))"
    }
    Assert-That (Test-Path (Join-Path $dataDir 'logs\skinauto-*.log')) "app writes its log"
    # The mutex waits 10 s, then the loser exits by itself rather than opening a second window on the same database.
    $second = [Diagnostics.Process]::Start($start)
    Assert-That ($second.WaitForExit(20000)) "a second launch gives way to the running one"
    $crit = Select-String -Path (Join-Path $dataDir 'logs\*.log') -Pattern "`tCRIT`t"
    Assert-That ($null -eq $crit) "log has no critical entries"
}
finally {
    if (-not $app.HasExited) { $app.Kill(); $app.WaitForExit(15000) | Out-Null }
}

Write-Host "== Uninstall"
Stop-Installed
$uninstaller = Start-Process (Join-Path $installDir 'Update.exe') -ArgumentList '--uninstall', '--silent', '--log', (Join-Path $LogDir 'uninstall.log') -PassThru -Wait
Assert-That ($uninstaller.ExitCode -eq 0) "uninstaller exits 0 (got $($uninstaller.ExitCode))"
Assert-That (-not (Test-Path $exe)) "app files are removed"
Assert-That (-not (Test-Path $uninstallKey)) "Add/Remove Programs entry is removed"
foreach ($s in $shortcuts) { Assert-That (-not (Test-Path $s)) "shortcut $s is removed" }

Write-Host "Installer smoke passed: $PackId $Version installs, runs and uninstalls."