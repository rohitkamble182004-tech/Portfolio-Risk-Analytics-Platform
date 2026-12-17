<#
.SYNOPSIS
Starts the local RiskLens stack and waits until it is usable.

What it starts (all credentials are read from backend/.env line 13 and never printed):
  1. Python gRPC risk engine on 127.0.0.1:50051
  2. .NET worker (RabbitMQ consumers + outbox publisher)
  3. ASP.NET Core API on http://127.0.0.1:5280
  4. Next.js frontend on http://localhost:3000

Redis (6379) and RabbitMQ (5672) must be reachable; an existing pair of
Docker containers named risklens-redis / risklens-rabbitmq is started if needed.
#>

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot    = Split-Path -Parent $PSScriptRoot
$ApiDir      = Join-Path $RepoRoot 'src\PortfolioRisk.Api'
$WorkerDir   = Join-Path $RepoRoot 'src\PortfolioRisk.Worker'
$EngineDir   = Join-Path $RepoRoot 'python-risk-engine'
$FrontendDir = Join-Path $RepoRoot 'frontend'
$DatabaseName = 'portfolio_risk_dotnet'
$LogDir      = Join-Path $env:TEMP 'portfolio-risk-local'
$PidFile     = Join-Path $LogDir 'pids.txt'

New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

function Get-LocalDatabaseConnectionString {
    param([string]$Database)
    $envFile = Join-Path $RepoRoot 'backend\.env'
    if (-not (Test-Path -LiteralPath $envFile)) { throw "FATAL: missing $envFile" }

    $lines = @(Get-Content -LiteralPath $envFile)
    if ($lines.Count -lt 13) { throw 'FATAL: backend/.env has fewer than 13 lines.' }

    $line = $lines[12].Trim()
    if ($line.StartsWith('#')) { $line = $line.Substring(1).Trim() }
    if ($line -notmatch '^DATABASE_URL\s*=\s*(.+)$') {
        throw 'FATAL: backend/.env line 13 is not a DATABASE_URL entry.'
    }
    $url = $Matches[1].Trim()

    if ($url -notmatch '^postgresql(?:\+asyncpg)?://([^:/@]+):([^@]+)@([^:/]+):(\d+)/([^?/]+)') {
        throw 'FATAL: DATABASE_URL on line 13 could not be parsed.'
    }
    $user     = [Uri]::UnescapeDataString($Matches[1])
    $password = [Uri]::UnescapeDataString($Matches[2])
    $hostName = $Matches[3]
    $port     = $Matches[4]

    if ($password -match '[;""]') { throw 'FATAL: password contains unsupported characters.' }

    # Returned only into an environment variable. Never written to host output.
    return "Host=$hostName;Port=$port;Database=$Database;Username=$user;Password=$password"
}

function Test-PortOpen {
    param([int]$Port)
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $client.Connect('127.0.0.1', $Port)
        return $true
    } catch {
        return $false
    } finally {
        $client.Close()
    }
}

function Wait-Port {
    param([int]$Port, [int]$TimeoutSeconds, [string]$Label)
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-PortOpen $Port) { return }
        Start-Sleep -Milliseconds 500
    }
    throw "FATAL: $Label never opened port $Port within ${TimeoutSeconds}s. Logs: $LogDir"
}

function Ensure-Infrastructure {
    if ((Test-PortOpen 6379) -and (Test-PortOpen 5672)) { return }
    $docker = Get-Command docker.exe -ErrorAction SilentlyContinue
    if (-not $docker) {
        throw 'FATAL: Redis (6379) and RabbitMQ (5672) are required. Start them, then rerun.'
    }
    Write-Host 'Starting existing Redis/RabbitMQ Docker containers...'
    & $docker.Source start risklens-redis risklens-rabbitmq 2>&1 | Out-Null
    Wait-Port 6379 60 'Redis'
    Wait-Port 5672 60 'RabbitMQ'
}

function Start-LocalProcess {
    param([string]$Name, [string]$FilePath, [string[]]$Arguments, [string]$WorkDir)
    $stdout = Join-Path $LogDir "$Name.out.log"
    $stderr = Join-Path $LogDir "$Name.err.log"
    $proc = Start-Process -FilePath $FilePath -ArgumentList $Arguments -WorkingDirectory $WorkDir -PassThru -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    Write-Host "Started $Name (PID $($proc.Id)); log: $stdout"
    return $proc
}

function Get-HealthStatusCode {
    param([string]$Url)
    try {
        $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 10 -Method Get
        return [int]$response.StatusCode
    } catch {
        $response = $_.Exception.Response
        if ($null -ne $response) { return [int]$response.StatusCode }
        return 0
    }
}

Write-Host 'Preparing local RiskLens stack...'
$connectionString = Get-LocalDatabaseConnectionString -Database $DatabaseName

# These are inherited by every child process started below.
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5280'
$env:ConnectionStrings__PortfolioRisk = $connectionString

Ensure-Infrastructure

$python = (Get-Command python.exe -ErrorAction Stop).Source
$dotnet = (Get-Command dotnet.exe -ErrorAction Stop).Source
$npm = (Get-Command npm.cmd -ErrorAction Stop).Source

$engine = Start-LocalProcess -Name 'grpc-engine' -FilePath $python -Arguments @('-m', 'app.grpc_server') -WorkDir $EngineDir
Wait-Port 50051 90 'Python gRPC engine'

$worker = Start-LocalProcess -Name 'worker' -FilePath $dotnet -Arguments @('run', '--no-launch-profile') -WorkDir $WorkerDir

$api = Start-LocalProcess -Name 'api' -FilePath $dotnet -Arguments @('run', '--no-launch-profile', '--urls', 'http://127.0.0.1:5280') -WorkDir $ApiDir
Wait-Port 5280 180 'API'

$frontend = Start-LocalProcess -Name 'frontend' -FilePath $npm -Arguments @('run', 'dev') -WorkDir $FrontendDir
Wait-Port 3000 120 'Frontend'

@($engine.Id, $worker.Id, $api.Id, $frontend.Id) | Set-Content -LiteralPath $PidFile

$pgUrl = 'http://127.0.0.1:5280/health/postgresql'
$readyUrl = 'http://127.0.0.1:5280/health/ready-phase4e'
$deadline = (Get-Date).AddSeconds(300)
$pgStatus = 0
$readyStatus = 0

while ((Get-Date) -lt $deadline) {
    $pgStatus = Get-HealthStatusCode $pgUrl
    $readyStatus = Get-HealthStatusCode $readyUrl
    if ($pgStatus -eq 200 -and $readyStatus -eq 200) {
        Write-Host "health/postgresql = $pgStatus; health/ready-phase4e = $readyStatus"
        Write-Host 'Open http://localhost:3000'
        exit 0
    }
    Start-Sleep -Seconds 3
}

throw "FATAL: health gate not satisfied after 300s (postgresql=$pgStatus, ready-phase4e=$readyStatus). Logs: $LogDir"
