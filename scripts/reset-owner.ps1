<#
.SYNOPSIS
Reopens first-owner registration by deleting ONLY identity rows from portfolio_risk_dotnet.

Deletes: users, user_roles, organization_members, refresh_tokens.
Does NOT touch portfolios, holdings, risk history, risk limits, or simulations.

Requires the explicit -Confirm switch. Credentials come from backend/.env line 13
and are never printed.
#>
param(
    [switch]$Confirm
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not $Confirm) {
    Write-Host 'Refusing to reset: pass -Confirm explicitly.'
    Write-Host 'Usage: powershell -ExecutionPolicy Bypass -File scripts\reset-owner.ps1 -Confirm'
    exit 1
}

$RepoRoot = Split-Path -Parent $PSScriptRoot
$DatabaseName = 'portfolio_risk_dotnet'

function Get-LocalDatabaseParts {
    $envFile = Join-Path $RepoRoot 'backend\.env'
    if (-not (Test-Path -LiteralPath $envFile)) { throw "FATAL: missing $envFile" }
    $lines = @(Get-Content -LiteralPath $envFile)
    if ($lines.Count -lt 13) { throw 'FATAL: backend/.env has fewer than 13 lines.' }

    $line = $lines[12].Trim()
    if ($line.StartsWith('#')) { $line = $line.Substring(1).Trim() }
    if ($line -notmatch '^DATABASE_URL\s*=\s*(.+)$') { throw 'FATAL: line 13 is not a DATABASE_URL entry.' }
    $url = $Matches[1]

    if ($url -notmatch '^postgresql(?:\+asyncpg)?://([^:/@]+):([^@]+)@([^:/]+):(\d+)/([^?/]+)') {
        throw 'FATAL: DATABASE_URL on line 13 could not be parsed.'
    }
    return @{
        User     = [Uri]::UnescapeDataString($Matches[1])
        Password = [Uri]::UnescapeDataString($Matches[2])
        Host     = $Matches[3]
        Port     = $Matches[4]
    }
}

function Find-Psql {
    $command = Get-Command psql.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $found = @(Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending)
    if ($found.Count -gt 0) { return $found[0].FullName }
    throw 'FATAL: psql.exe not found on PATH or under C:\Program Files\PostgreSQL.'
}

$parts = Get-LocalDatabaseParts
$psql = Find-Psql

# psql reads the password from the environment; it is never echoed.
$env:PGPASSWORD = $parts.Password
$common = @('-h', $parts.Host, '-p', $parts.Port, '-U', $parts.User, '-d', $DatabaseName, '-v', 'ON_ERROR_STOP=1')

# Safety: prove we are connected to the intended database before deleting anything.
$current = & $psql @common -tAc 'SELECT current_database()' 2>&1
if ($LASTEXITCODE -ne 0 -or $current.Trim() -ne $DatabaseName) {
    throw "FATAL: database guard failed; refusing to delete. Value returned: '$($current.Trim())'"
}

function Get-Counts {
    param([string]$Label)
    $query = 'SELECT (SELECT count(*) FROM users) || '' ,'' || (SELECT count(*) FROM user_roles) || '' ,'' || (SELECT count(*) FROM organization_members) || '' ,'' || (SELECT count(*) FROM refresh_tokens)'
    $raw = & $psql @common -tAc $query 2>&1
    if ($LASTEXITCODE -ne 0) { throw "FATAL: count query failed: $raw" }
    $values = $raw.Trim().Split(',')
    Write-Host "$Label : users=$($values[0].Trim()), user_roles=$($values[1].Trim()), organization_members=$($values[2].Trim()), refresh_tokens=$($values[3].Trim())"
}

Get-Counts 'Before'

$sql = @'
BEGIN;
DELETE FROM refresh_tokens;
DELETE FROM user_roles;
DELETE FROM organization_members;
DELETE FROM users;
COMMIT;
'@

$output = & $psql @common -c $sql 2>&1
if ($LASTEXITCODE -ne 0) { throw "FATAL: reset failed: $output" }
$output | Write-Host

Get-Counts 'After'
Write-Host "Reset complete for $DatabaseName (identity rows only). First-user owner registration is open again."
