<#
Installs a published release, lets the installed app find, download and apply a newer one from the GitHub Releases feed,
and checks it restarted into that version. installer-smoke.ps1 proves a release installs; only this proves installed copies
can move to the next one: the feed, the full or delta package and Velopack's apply-and-restart.

Used by .github/workflows/release.yml once the new release is published. Like installer-smoke.ps1 it installs into the
real per-user location, so it refuses to run where the app is already installed.

Usage: powershell -File client/update-smoke.ps1 -FromVersion 1.0.0 -ToVersion 1.0.1
#>
param(
    [Parameter(Mandatory)] [string] $FromVersion,
    [Parameter(Mandatory)] [string] $ToVersion,
    [string] $Repo = 'skinauto-admin/skinauto',
    [string] $PackId = 'SkinAuto',
    [string] $LogDir = (Join-Path ([IO.Path]::GetTempPath()) "skinauto-update-smoke")
)

$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA $PackId
$exe = Join-Path $installDir 'current\SkinAuto.Client.Shell.exe'
$versionFile = Join-Path $installDir 'current\sq.version'
$dataDir = Join-Path $LogDir 'data'
$secret = [guid]::NewGuid().ToString('N')
$base = $null

function Assert-That([bool] $condition, [string] $what) {
    if (-not $condition) { throw "FAILED: $what" }
    Write-Host "ok - $what"
}

function Get-InstalledVersion {
    if (Test-Path $versionFile) { ([xml](Get-Content $versionFile)).package.metadata.version }
}

function Get-Installed {
    Get-Process -Name 'SkinAuto.Client.Shell' -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$installDir\*" }
}

function Stop-Installed {
    Get-Installed | ForEach-Object { Stop-Process -Id $_.Id -Force; $_.WaitForExit(15000) | Out-Null }
}

function Invoke-Local([string] $path, [string] $method = 'GET') {
    Invoke-WebRequest -Uri "$base$path" -Method $method -Headers @{ 'X-Local-Secret' = $secret } -UseBasicParsing -TimeoutSec 30
}

if (Test-Path $exe) { throw "$PackId is already installed at $installDir; uninstall it first, this script would remove it." }
Remove-Item $LogDir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $dataDir | Out-Null

$installedHere = $false
trap {
    if ($installedHere -and (Test-Path $exe)) {
        Stop-Installed
        Start-Process (Join-Path $installDir 'Update.exe') -ArgumentList '--uninstall', '--silent' -Wait
    }
    break
}

Write-Host "== Install $FromVersion from the published release"
$setup = Join-Path $LogDir "$PackId-$FromVersion-Setup.exe"
Invoke-WebRequest -Uri "https://github.com/$Repo/releases/download/v$FromVersion/$PackId-win-Setup.exe" -OutFile $setup -UseBasicParsing
$installedHere = $true
$installer = Start-Process $setup -ArgumentList '--silent', '--log', (Join-Path $LogDir 'setup.log') -PassThru -Wait
Assert-That ($installer.ExitCode -eq 0) "installer exits 0 (got $($installer.ExitCode))"
Assert-That ((Get-InstalledVersion) -eq $FromVersion) "installed version is $FromVersion"
# Setup starts the app once it finishes; that copy would hold the single-instance lock, so it makes way for the probed one.
Stop-Installed

Write-Host "== The installed app finds and downloads $ToVersion"
$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.WorkingDirectory = Split-Path $exe
$start.UseShellExecute = $false
$start.Environment['SKINAUTO_HEADLESS'] = '1'
$start.Environment['SKINAUTO_LOCAL_SECRET'] = $secret
$start.Environment['DataDirectory'] = $dataDir
$app = [Diagnostics.Process]::Start($start)

# The check runs at startup; it reports the version only once the package is downloaded and staged.
$deadline = (Get-Date).AddMinutes(5)
$offered = $null
while (-not $app.HasExited -and (Get-Date) -lt $deadline) {
    $listener = Get-NetTCPConnection -OwningProcess $app.Id -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($listener) {
        $script:base = "http://127.0.0.1:$($listener.LocalPort)"
        try { $offered = (Invoke-Local '/api/update').Content | ConvertFrom-Json; if ($offered.version) { break } } catch { }
    }
    Start-Sleep -Seconds 3
}
Assert-That (-not $app.HasExited) "app is still running (exit code $(if ($app.HasExited) { $app.ExitCode }))"
Assert-That ($offered.current -eq $FromVersion) "app reports it runs $FromVersion (got $($offered.current))"
Assert-That ($offered.version -eq $ToVersion) "app offers $ToVersion within 5 minutes (got '$($offered.version)')"

Write-Host "== Apply and restart"
# On success the app exits mid-request, so a dropped connection is the expected answer; a reply means nothing was applied.
try { $applied = (Invoke-Local '/api/update/apply' 'POST').Content } catch { $applied = $null }
Assert-That ($applied -ne 'false') "apply is accepted"
$deadline = (Get-Date).AddMinutes(3)
while ((Get-Date) -lt $deadline -and -not ((Get-InstalledVersion) -eq $ToVersion -and (Get-Installed | Where-Object { $_.Id -ne $app.Id }))) {
    Start-Sleep -Seconds 2
}
Assert-That ($app.HasExited) "the old version exited"
Assert-That ((Get-InstalledVersion) -eq $ToVersion) "installed version is $ToVersion"
Assert-That ($null -ne (Get-Installed)) "the updated app restarted"

Write-Host "== Uninstall"
Stop-Installed
$uninstaller = Start-Process (Join-Path $installDir 'Update.exe') -ArgumentList '--uninstall', '--silent' -PassThru -Wait
Assert-That ($uninstaller.ExitCode -eq 0) "uninstaller exits 0 (got $($uninstaller.ExitCode))"
Assert-That (-not (Test-Path $exe)) "app files are removed"