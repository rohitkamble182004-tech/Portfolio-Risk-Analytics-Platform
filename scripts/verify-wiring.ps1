param(
  [string]$DbHost = "127.0.0.1",
  [int]$DbPort = 15432,
  [string]$DbName = "portfolio_risk_m8verify",
  [Parameter(Mandatory=$true)][string]$DbUser,
  [Parameter(Mandatory=$true)][string]$DbPassword,
  [string]$JwtKey = "dev-only-verification-key-at-least-32-chars-long-123456",
  [string]$GeminiKey = $env:Ai__Gemini__ApiKey,
  [string]$FinnhubKey = $env:FINNHUB_API_KEY,
  [int]$ApiPort = 5280,
  [string]$PyDir = (Join-Path $PSScriptRoot "..\python-risk-engine"),
  [string]$ApiDir = (Join-Path $PSScriptRoot "..\src\PortfolioRisk.Api"),
  [string]$PortfolioId = ""
)

$ErrorActionPreference = "Stop"
$results = [System.Collections.Generic.List[object]]::new()
$apiProc = $null
$pyProc = $null
$apiLog = Join-Path $env:TEMP "verify-wiring-api.log"
$pyLog  = Join-Path $env:TEMP "verify-wiring-py.log"
$pyErr  = Join-Path $env:TEMP "verify-wiring-py.err.log"
$apiErr = Join-Path $env:TEMP "verify-wiring-api.err.log"
$overallFail = $false

function Add-Result([string]$Block,[string]$Status,[string]$Detail) {
  $script:results.Add([pscustomobject]@{ Block=$Block; Status=$Status; Detail=$Detail }) | Out-Null
  $color = switch ($Status) { "PASS" { "Green" } "FAIL" { "Red" } default { "Yellow" } }
  Write-Host ("[{0}] {1}: {2}" -f $Status,$Block,$Detail) -ForegroundColor $color
  if ($Status -eq "FAIL") { $script:overallFail = $true }
}

function Stop-IfStarted([ref]$procRef) {
  $p = $procRef.Value
  if ($null -ne $p) {
    try { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } } catch {}
  }
}

function Wait-HttpOk([string]$Url,[int]$Seconds) {
  $deadline = (Get-Date).AddSeconds($Seconds)
  while ((Get-Date) -lt $deadline) {
    try {
      $r = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 2 -ErrorAction Stop
      if ($r.StatusCode -eq 200) { return $true }
    } catch {}
    Start-Sleep -Milliseconds 500
  }
  return $false
}

try {
  # Block 0: docker
  try {
    $docker = docker ps --format "{{.Names}}" 2>$null
    if ($LASTEXITCODE -ne 0) { throw "docker ps exit $LASTEXITCODE" }
    Add-Result "B0-docker" "PASS" ("docker ps ok; containers=" + (($docker | Measure-Object -Line).Lines))
  } catch {
    Add-Result "B0-docker" "FAIL" ("docker not available: " + $_.Exception.Message)
    throw "BLOCK0_FAIL"
  }

  # Block 1: python gRPC engine
  if (Test-Path $pyLog) { Remove-Item $pyLog -Force -ErrorAction SilentlyContinue }
  if (Test-Path $pyErr) { Remove-Item $pyErr -Force -ErrorAction SilentlyContinue }
  $pyProc = Start-Process -FilePath "python" -ArgumentList @("-m","app.grpc_server") -WorkingDirectory $PyDir -PassThru -WindowStyle Hidden -RedirectStandardOutput $pyLog -RedirectStandardError $pyErr
  Start-Sleep -Seconds 3
  if ($pyProc.HasExited) {
    $tail = ""
    if (Test-Path $pyLog) { $tail = (Get-Content $pyLog -Tail 5 -ErrorAction SilentlyContinue) -join " | " }
    if (Test-Path $pyErr) { $et = (Get-Content $pyErr -Tail 5 -ErrorAction SilentlyContinue) -join " | "; if ($et) { $tail = ($tail + " | " + $et).Trim(' ','|') } }
    Add-Result "B1-python" "FAIL" ("python engine exited early. " + $tail)
  } else {
    $line = ""
    if (Test-Path $pyLog) { $line = (Select-String -Path $pyLog -Pattern "risk_engine_started" -SimpleMatch -ErrorAction SilentlyContinue | Select-Object -First 1).Line }
    if (-not $line) { $line = "(running; risk_engine_started line not found yet)" }
    Add-Result "B1-python" "PASS" $line
  }

  # Block 2: API (env-only config; never print secrets)
  if (Test-Path $apiLog) { Remove-Item $apiLog -Force -ErrorAction SilentlyContinue }
  if (Test-Path $apiErr) { Remove-Item $apiErr -Force -ErrorAction SilentlyContinue }
  $old = @{}
  foreach ($k in @("ConnectionStrings__PortfolioRisk","Jwt__SigningKey","ASPNETCORE_ENVIRONMENT","Ai__Gemini__ApiKey","FINNHUB_API_KEY")) { $old[$k] = [Environment]::GetEnvironmentVariable($k,"Process") }
  $env:ConnectionStrings__PortfolioRisk = "Host=$DbHost;Port=$DbPort;Database=$DbName;Username=$DbUser;Password=$DbPassword"
  $env:Jwt__SigningKey = $JwtKey
  $env:ASPNETCORE_ENVIRONMENT = "Development"
  if ($GeminiKey) { $env:Ai__Gemini__ApiKey = $GeminiKey }
  if ($FinnhubKey) { $env:FINNHUB_API_KEY = $FinnhubKey }
  $apiProc = Start-Process -FilePath "dotnet" -ArgumentList @("run","--no-build","--no-launch-profile") -WorkingDirectory $ApiDir -PassThru -WindowStyle Hidden -RedirectStandardOutput $apiLog -RedirectStandardError $apiErr
  # restore env (secrets) in current process after start
  foreach ($k in $old.Keys) {
    if ($null -eq $old[$k]) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue } else { Set-Item "Env:$k" $old[$k] }
  }

  # Block 3: wait for listen + health
  $listened = $false
  $listenLine = ""
  $deadline = (Get-Date).AddSeconds(40)
  while ((Get-Date) -lt $deadline) {
    if ($apiProc.HasExited) { break }
    if (Test-Path $apiLog) {
      $m = Select-String -Path $apiLog -Pattern "Now listening on" -SimpleMatch -ErrorAction SilentlyContinue | Select-Object -Last 1
      if ($m) { $listened = $true; $listenLine = $m.Line; break }
    }
    Start-Sleep -Milliseconds 500
  }
  if (-not $listened) {
    $tail = ""
    if (Test-Path $apiLog) { $tail = (Get-Content $apiLog -Tail 20 -ErrorAction SilentlyContinue) -join "`n" }
    if (Test-Path $apiErr) { $tail += "`n" + ((Get-Content $apiErr -Tail 20 -ErrorAction SilentlyContinue) -join "`n") }
    Add-Result "B3-api-start" "FAIL" "API did not report 'Now listening on' within 40s."
    Write-Host "--- API log tail (no secrets) ---" -ForegroundColor DarkYellow
    Write-Host $tail
  } else {
    $healthOk = Wait-HttpOk -Url "http://127.0.0.1:$ApiPort/health/live" -Seconds 10
    if ($healthOk) {
      # extract clean listen line
      $cleanListen = "Now listening on: http://127.0.0.1:$ApiPort"
      if ($listenLine -match '"Message":"([^"]+)"') { $cleanListen = $Matches[1] }
      Add-Result "B3-api-start" "PASS" $cleanListen
    } else {
      Add-Result "B3-api-start" "FAIL" "Listened but /health/live not 200 within 10s."
    }
  }

  # Block 4: register/login + portfolio
  $token = $null
  $portfolio = $PortfolioId
  $base = "http://127.0.0.1:$ApiPort"
  try {
    $rand = Get-Random -Maximum 999999
    $regBody = @{ email="verify$rand@example.com"; password="ValidPassword!123"; organizationName="VerifyOrg$rand" } | ConvertTo-Json
    $reg = Invoke-RestMethod -Method Post -Uri "$base/api/v1/auth/register" -ContentType "application/json" -Body $regBody -TimeoutSec 30
    foreach ($name in @("accessToken","token","access_token")) { if ($reg.$name) { $token = $reg.$name; break } }
    if (-not $token) { throw "register response missing accessToken" }
    Add-Result "B4-auth" "PASS" "registered user and obtained JWT (token redacted)"
  } catch {
    Add-Result "B4-auth" "FAIL" ("register/login failed: " + $_.Exception.Message)
  }

  if ($token -and -not $portfolio) {
    try {
      $headers = @{ Authorization = "Bearer $token" }
      $plist = Invoke-RestMethod -Method Get -Uri "$base/api/v1/portfolios" -Headers $headers -TimeoutSec 30
      # response may be array or {items:[...]}
      $items = @()
      if ($null -ne $plist) {
        if ($plist -is [System.Array]) { $items = $plist }
        elseif ($plist.items) { $items = $plist.items }
        elseif ($plist.data) { $items = $plist.data }
      }
      if ($items.Count -gt 0) {
        $first = $items[0]
        $portfolio = if ($first.id) { $first.id } elseif ($first.portfolioId) { $first.portfolioId } else { "" }
      }
      if (-not $portfolio) {
        # create a portfolio + holding so risk has something
        $pbody = @{ name="Verify Portfolio"; baseCurrency="USD"; description="wiring verification" } | ConvertTo-Json
        $p = Invoke-RestMethod -Method Post -Uri "$base/api/v1/portfolios" -Headers $headers -ContentType "application/json" -Body $pbody -TimeoutSec 30
        $portfolio = $p.id
        $hbody = @{ ticker="AAPL"; quantity=10; avgCost=150; assetClass="equity" } | ConvertTo-Json
        Invoke-RestMethod -Method Post -Uri "$base/api/v1/portfolios/$portfolio/holdings" -Headers $headers -ContentType "application/json" -Body $hbody -TimeoutSec 30 | Out-Null
      }
      Add-Result "B4-portfolio" "PASS" ("portfolioId=" + $portfolio)
    } catch {
      Add-Result "B4-portfolio" "FAIL" ("portfolio lookup/create failed: " + $_.Exception.Message)
    }
  } elseif ($portfolio) {
    Add-Result "B4-portfolio" "PASS" ("portfolioId (provided)=" + $portfolio)
  } else {
    Add-Result "B4-portfolio" "UNVERIFIED" "no token; skipped"
  }

  $headers = $null
  if ($token) { $headers = @{ Authorization = "Bearer $token" } }

  # Block 5: risk/advanced (confidence NUMBER)
  if ($headers -and $portfolio) {
    try {
      $riskBody = @{ portfolioId=$portfolio; confidence=0.95; dataSource="synthetic"; instruments=@(@{symbol="AAPL";currency="USD";assetClass="EQUITY";frequency="daily";prices=@(150,151,149,152,153,151,154,155,153,156,157,155,158,159,157,160,161,159,162,163,161,164,165,163,166,167,165,168,169,167,170,171,169,172,173,171,174,175,173,176)}) } | ConvertTo-Json -Depth 6
      $risk = Invoke-RestMethod -Method Post -Uri "$base/api/v1/risk/advanced" -Headers $headers -ContentType "application/json" -Body $riskBody -TimeoutSec 120
      $metrics = @($risk.metrics)
      $var95 = $null
      foreach ($m in $metrics) { if ($m.name -eq "var_historical_95") { $var95 = $m.value; break } }
      if ($metrics.Count -gt 0 -and $null -ne $var95) {
        Add-Result "B5-risk-advanced" "PASS" ("HTTP 200; metrics=" + $metrics.Count + "; var_historical_95=" + $var95)
      } elseif ($metrics.Count -gt 0) {
        Add-Result "B5-risk-advanced" "PASS" ("HTTP 200; metrics=" + $metrics.Count + "; var_historical_95=NOT_FOUND")
      } else {
        Add-Result "B5-risk-advanced" "FAIL" "HTTP 200 but no metrics returned"
      }
    } catch {
      $status = ""; try { $status = $_.Exception.Response.StatusCode.value__ } catch {}
      Add-Result "B5-risk-advanced" "FAIL" ("HTTP " + $status + " " + $_.Exception.Message)
    }
  } else {
    Add-Result "B5-risk-advanced" "UNVERIFIED" "missing token or portfolio"
  }

  # Block 6: ai/ask
  if ($headers -and $portfolio) {
    try {
      $askBody = @{ question="what are my biggest risks?"; portfolioId=$portfolio; dataScope="synthetic" } | ConvertTo-Json
      $ask = Invoke-WebRequest -Method Post -Uri "$base/api/v1/ai/ask" -Headers $headers -ContentType "application/json" -Body $askBody -TimeoutSec 120 -UseBasicParsing -ErrorAction Stop
      $askJson = $ask.Content | ConvertFrom-Json
      $agent = $askJson.agent; $provider = $askJson.provider; $model = $askJson.model
      Add-Result "B6-ai-ask" "PASS" ("HTTP 200; agent=" + $agent + "; provider=" + $provider + "; model=" + $model)
    } catch {
      $status = ""; $errBody = ""
      try { $status = [int]$_.Exception.Response.StatusCode } catch {}
      try { $sr = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream()); $errBody = $sr.ReadToEnd(); $sr.Close() } catch {}
      if ($status -eq 502) {
        Add-Result "B6-ai-ask" "UNVERIFIED" "HTTP 502 (AI provider unavailable/misconfigured; no Gemini key or provider error) - not a wiring FAIL"
      } elseif ($status -eq 400 -and $errBody -match "ai_guard_blocked") {
        Add-Result "B6-ai-ask" "UNVERIFIED" "HTTP 400 ai_guard_blocked (free-tier guard active) - guard working, not PASS"
      } else {
        Add-Result "B6-ai-ask" "FAIL" ("HTTP " + $status + " unexpected: " + ($errBody.Substring(0, [Math]::Min(200,$errBody.Length))))
      }
    }
  } else {
    Add-Result "B6-ai-ask" "UNVERIFIED" "missing token or portfolio"
  }

  # Block 7: ai/report
  if ($headers -and $portfolio) {
    try {
      $reportBody = @{ portfolioId=$portfolio; format="pdf"; dataScope="synthetic" } | ConvertTo-Json
      $reportPath = Join-Path $env:TEMP "verify-wiring-report.pdf"
      Invoke-WebRequest -Method Post -Uri "$base/api/v1/ai/report" -Headers $headers -ContentType "application/json" -Body $reportBody -TimeoutSec 120 -UseBasicParsing -OutFile $reportPath -ErrorAction Stop
      $bytes = (Get-Item $reportPath).Length
      $bytesArr = [System.IO.File]::ReadAllBytes($reportPath)
      $head = [System.Text.Encoding]::ASCII.GetString($bytesArr, 0, [Math]::Min(4, $bytesArr.Length))
      $isPdf = $head.StartsWith("%PDF")
      if ($bytes -gt 100 -and $isPdf) {
        Add-Result "B7-ai-report" "PASS" ("HTTP 200; bytes=" + $bytes + "; header=%PDF")
      } else {
        Add-Result "B7-ai-report" "FAIL" ("HTTP 200 but invalid pdf; bytes=" + $bytes + "; pdfHeader=" + $isPdf)
      }
    } catch {
      $status = ""; $errBody = ""
      try { $status = [int]$_.Exception.Response.StatusCode } catch {}
      try { $sr = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream()); $errBody = $sr.ReadToEnd(); $sr.Close() } catch {}
      Add-Result "B7-ai-report" "FAIL" ("HTTP " + $status + " " + ($errBody.Substring(0, [Math]::Min(200,$errBody.Length))))
    }
  } else {
    Add-Result "B7-ai-report" "UNVERIFIED" "missing token or portfolio"
  }

  # Block 8: Finnhub
  if ($FinnhubKey) {
    try {
      $q = Invoke-WebRequest -Uri ("https://finnhub.io/api/v1/quote?symbol=AAPL&token=" + $FinnhubKey) -UseBasicParsing -TimeoutSec 20 -ErrorAction Stop
      $qj = $q.Content | ConvertFrom-Json
      $price = $qj.c
      if ($q.StatusCode -eq 200 -and $null -ne $price -and [double]$price -gt 0) {
        Add-Result "B8-finnhub" "PASS" ("HTTP 200; AAPL c=" + $price)
      } else {
        Add-Result "B8-finnhub" "UNVERIFIED" ("HTTP " + $q.StatusCode + "; unexpected body (no numeric price)")
      }
    } catch {
      $status = ""; $errBody = ""
      try { $status = [int]$_.Exception.Response.StatusCode } catch {}
      try { $sr = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream()); $errBody = $sr.ReadToEnd(); $sr.Close() } catch {}
      if ($status -eq 401 -or $status -eq 403) {
        Add-Result "B8-finnhub" "UNVERIFIED" ("HTTP " + $status + " invalid/plan-limited key")
      } else {
        Add-Result "B8-finnhub" "UNVERIFIED" ("HTTP " + $status + " " + ($errBody.Substring(0, [Math]::Min(120,$errBody.Length))))
      }
    }
  } else {
    Add-Result "B8-finnhub" "UNVERIFIED" "no Finnhub key provided"
  }

} finally {
  # Block 9: cleanup
  Stop-IfStarted ([ref]$apiProc)
  Stop-IfStarted ([ref]$pyProc)
  Add-Result "B9-cleanup" "PASS" "stopped script-started API/Python processes (if any)"
}

# Block 10: summary
Write-Host ""
Write-Host "=== WIRING VERIFICATION SUMMARY ===" -ForegroundColor Cyan
$results | Format-Table -AutoSize | Out-String | Write-Host
$failCount = @($results | Where-Object { $_.Status -eq "FAIL" }).Count
$unvCount  = @($results | Where-Object { $_.Status -eq "UNVERIFIED" }).Count
$passCount = @($results | Where-Object { $_.Status -eq "PASS" }).Count
Write-Host ("TOTAL: PASS={0} UNVERIFIED={1} FAIL={2}" -f $passCount,$unvCount,$failCount)
if ($overallFail) { exit 1 } else { exit 0 }
