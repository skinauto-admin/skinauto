<#
.SYNOPSIS
CLI helper for managing the client's Entity Framework (SQLite) migrations.

.DESCRIPTION
- Works non-interactively for automation (pass -Command and optional -MigrationName, case-insensitive).
- If no parameters are supplied, it launches a text-based interactive cli menu.

.EXAMPLE
pwsh ./db-migration.ps1 -Command AddMigration -MigrationName test

.EXAMPLE
pwsh ./db-migration.ps1 -command add -migrationName test

.EXAMPLE
pwsh ./db-migration.ps1 -Interactive

.EXAMPLE
# automation-friendly (no prompts)
pwsh ./db-migration.ps1 -Command UpdateDatabase
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$Command,

    [Parameter(Mandatory = $false)]
    [string]$MigrationName,

    [Parameter(Mandatory = $false)]
    [string]$MigrationsProject = "src/SkinAuto.Client.Infrastructure/SkinAuto.Client.Infrastructure.csproj",

    [Parameter(Mandatory = $false)]
    [string]$StartupProject = "src/SkinAuto.Client.Infrastructure/SkinAuto.Client.Infrastructure.csproj",

    [Parameter(Mandatory = $false)]
    [string]$MigrationContext = "ClientDbContext",

    # Migrations belong with the rest of the persistence layer. EF only infers this from migrations that already
    # exist, so a squash that deletes them all would otherwise land in a fresh top-level Migrations/ folder.
    [Parameter(Mandatory = $false)]
    [string]$MigrationsOutputDir = "Persistence/Migrations",

    [Parameter(Mandatory = $false)]
    [switch]$Interactive,

    [Parameter(Mandatory = $false)]
    [switch]$NoToolRestore
)

$ErrorActionPreference = 'Stop'

function Normalize-Command([string]$Value) {
    if ([string]::IsNullOrWhiteSpace($Value)) {
        return $null
    }

    $trimmed = $Value.Trim()

    # Normalize for matching:
    # - case-insensitive
    # - tolerant to spaces, hyphens, underscores and trailing '-' (e.g. 'add-migration', 'add-', 'Add Migration')
    $token = $trimmed.ToLowerInvariant()
    $token = $token -replace '[^a-z0-9]+', ''

    if ($token -eq 'am' -or $token -eq 'add' -or $token -like 'addmig*' -or $token -like 'addmigration*') {
        return 'AddMigration'
    }

    if ($token -eq 'rm' -or $token -eq 'remove' -or $token -like 'removelast*' -or $token -like 'removelastmigration*' -or $token -like 'removemigration*') {
        return 'RemoveLastMigration'
    }

    if ($token -eq 'rtm' -or $token -eq 'revert' -or $token -like 'revertto*' -or $token -like 'reverttomigration*' -or $token -like 'rollback*') {
        return 'RevertToMigration'
    }

    if ($token -eq 'ud' -or $token -eq 'update' -or $token -like 'updatedb*' -or $token -like 'updatedatabase*') {
        return 'UpdateDatabase'
    }

    if ($token -eq 'rd' -or $token -eq 'reset' -or $token -like 'resetdb*' -or $token -like 'resetdatabase*') {
        return 'ResetDatabase'
    }

    return $trimmed
}

function Command-RequiresMigrationName([string]$NormalizedCommand) {
    return $NormalizedCommand -in @('AddMigration', 'RevertToMigration')
}

function Read-Required([string]$PromptText) {
    while ($true) {
        $value = Read-Host $PromptText
        if (-not [string]::IsNullOrWhiteSpace($value)) {
            return $value
        }
        Write-Host "Value is required." -ForegroundColor Yellow
    }
}

function Select-FromMenu([string]$Title, [string[]]$Options) {
    Write-Host ""
    Write-Host $Title -ForegroundColor Cyan
    for ($i = 0; $i -lt $Options.Length; $i++) {
        $num = $i + 1
        Write-Host ("[{0}] {1}" -f $num, $Options[$i])
    }
    Write-Host "[0] Exit"

    while ($true) {
        $raw = Read-Host "Select an option"
        if ($raw -match '^\s*0\s*$') { return $null }
        if ($raw -match '^\s*\d+\s*$') {
            $idx = [int]$raw
            if ($idx -ge 1 -and $idx -le $Options.Length) {
                return $Options[$idx - 1]
            }
        }
        Write-Host "Invalid selection." -ForegroundColor Yellow
    }
}

function Resolve-RepoPath([string]$RelativePath) {
    $repoRoot = $PSScriptRoot
    if ([string]::IsNullOrWhiteSpace($repoRoot)) {
        $repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
    }
    return Join-Path $repoRoot $RelativePath
}

function Run-Ef([string[]]$EfArgs, [switch]$NoRestore) {
    $toolsManifestPath = Resolve-RepoPath ".config/dotnet-tools.json"
    $dotnetCmd = "dotnet"

    if (Test-Path $toolsManifestPath) {
        if (-not $NoRestore) {
            Write-Host "Restoring local dotnet tools..." -ForegroundColor DarkGray
            & $dotnetCmd @("tool", "restore") | ForEach-Object { Write-Host $_ }
            if ($LASTEXITCODE -ne 0) {
                throw "dotnet tool restore failed with exit code $LASTEXITCODE"
            }
        }

        $prefix = @("tool", "run", "dotnet-ef", "--")
        & $dotnetCmd @prefix @EfArgs | ForEach-Object { Write-Host $_ }
    }
    else {
        $prefix = @("ef")
        & $dotnetCmd @prefix @EfArgs | ForEach-Object { Write-Host $_ }
    }

    return $LASTEXITCODE
}

$normalizedCommand = Normalize-Command $Command

$shouldPrompt = $Interactive -or [string]::IsNullOrWhiteSpace($normalizedCommand)
if ($shouldPrompt) {
    $menuOptions = @(
        "Add Migration",
        "Remove Last Migration",
        "Revert to migration",
        "Update Database",
        "Reset Database"
    )

    $selected = Select-FromMenu "Manage Migrations" $menuOptions
    if ($null -eq $selected) {
        Write-Host "Cancelled." -ForegroundColor DarkGray
        exit 0
    }

    $normalizedCommand = Normalize-Command $selected
    if (Command-RequiresMigrationName $normalizedCommand) {
        $MigrationName = Read-Required "Migration name"
    }
}

if ([string]::IsNullOrWhiteSpace($normalizedCommand)) {
    Write-Error "Command is required. Use -Command <...> or -Interactive."
    exit 2
}

if ((Command-RequiresMigrationName $normalizedCommand) -and [string]::IsNullOrWhiteSpace($MigrationName)) {
    Write-Error "Migration name is required for '$normalizedCommand'."
    exit 2
}

Write-Host ("Command: {0}{1}" -f $normalizedCommand, $(if ($MigrationName) { ", Name: $MigrationName" } else { "" }))

$originalLocation = Get-Location
try {
    Set-Location (Resolve-RepoPath ".")

    $exitCode = 0
    switch ($normalizedCommand) {
        "AddMigration" {
            Write-Host "Generating migration: $MigrationName"
            $exitCode = Run-Ef @(
                "migrations", "add", $MigrationName,
                "--project", $MigrationsProject,
                "--startup-project", $StartupProject,
                "--context", $MigrationContext,
                "--output-dir", $MigrationsOutputDir
            ) -NoRestore:$NoToolRestore
            break
        }

        "RemoveLastMigration" {
            Write-Host "Removing last migration"
            $exitCode = Run-Ef @(
                "migrations", "remove",
                "--project", $MigrationsProject,
                "--startup-project", $StartupProject,
                "--context", $MigrationContext
            ) -NoRestore:$NoToolRestore
            break
        }

        "RevertToMigration" {
            Write-Host "Reverting to migration: $MigrationName"
            $exitCode = Run-Ef @(
                "database", "update", $MigrationName,
                "--project", $MigrationsProject,
                "--startup-project", $StartupProject,
                "--context", $MigrationContext
            ) -NoRestore:$NoToolRestore
            break
        }

        "ResetDatabase" {
            Write-Host "Resetting database"
            $exitCode = Run-Ef @(
                "database", "update", "0",
                "--project", $MigrationsProject,
                "--startup-project", $StartupProject,
                "--context", $MigrationContext
            ) -NoRestore:$NoToolRestore
            break
        }

        "UpdateDatabase" {
            Write-Host "Updating database to latest migration"
            $exitCode = Run-Ef @(
                "database", "update",
                "--project", $MigrationsProject,
                "--startup-project", $StartupProject,
                "--context", $MigrationContext
            ) -NoRestore:$NoToolRestore
            break
        }

        default {
            Write-Error "Unknown command '$normalizedCommand'. Supported: AddMigration, RemoveLastMigration, RevertToMigration, UpdateDatabase, ResetDatabase"
            exit 2
        }
    }

    if ($exitCode -ne 0) {
        Write-Host "dotnet-ef failed with exit code $exitCode" -ForegroundColor Red
        exit [int]$exitCode
    }

    Write-Host "Done" -ForegroundColor Green
    exit 0
}
catch {
    $message = if ($null -ne $_.Exception -and -not [string]::IsNullOrWhiteSpace($_.Exception.Message)) {
        $_.Exception.Message
    } else {
        ($_ | Out-String)
    }
    Write-Host $message -ForegroundColor Red
    exit 1
}
finally {
    Set-Location $originalLocation
}