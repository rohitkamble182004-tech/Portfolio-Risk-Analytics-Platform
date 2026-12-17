# Phase 2 Contract Decisions

**Scope:** only contracts + solution skeleton + Python gRPC adapter + minimal ASP.NET Core shell + health/observability/correlation/ProblemDetails/API versioning/OpenAPI + tests + local Phase-2 compose + docs. **No Phase 3.** No changes to `backend/app/analytics/*`, FastAPI, PostgreSQL/Alembic, Redis, frontend, or existing tests. 

## Runtime
- **.NET 10 LTS**, `net10.0`; C# latest supported; nullable enabled; `TreatWarningsAsErrors=true`; warnings verified `0`. 
- **`src/global.json`:** `sdk.version=10.0.100`, `rollForward=latestMajor`, `allowPrerelease=false`. Local SDK **11.0.100** + runtime **10.0.15** can build; clean Docker **SDK 10.0.404 + runtime 10.0.15** verified. Production `mcr.microsoft.com/dotnet/sdk:10.0`, runtime `mcr.microsoft.com/dotnet/aspnet:10.0`. 
- **Python 3.12**; existing analytics remain; `grpcio`, `grpcio-tools`, `grpcio-health-checking`, `protobuf`, `numpy`, `pandas`, `scipy`, `structlog`. Production `grpcio-tools` only needs regeneration, not runtime. 
- **xUnit**; FluentAssertions; NSubstitute; `Microsoft.AspNetCore.Mvc.Testing`; NetArchTest; **Docker verification because Windows Application Control policy blocks locally generated .NET/Python native test binaries**. 
- Source + test solutions `src/PortfolioRisk.sln`, `tests/PortfolioRisk.Tests.sln`. Source projects + six required test projects. `PortfolioRisk.Worker` shell only. 

## Protobuf versioning
- File `contracts/proto/risk/v1/risk.proto`. `syntax="proto3"`, `package="risk.v1"`, `option csharp_namespace="PortfolioRisk.RiskGrpc.V1"`. Service `RiskEngineService`. 
- **Contract version `1`.** `RiskInputBase.calculation_version` + `CalculationMetadata.calculation_version`, separately `CalculationMetadata.engine_version`. Current `engine_version="1.0.0-phase2"`; default `calculation_version="legacy-python-1"` when empty; don't imply financial formula correction. `input_snapshot_hash`; `market_data_as_of`, `market_data_source`, `market_data_is_synthetic`. 
- `CalculationMetadata` fields: `request_id`, `correlation_id`, `engine_version`, `calculation_version`, `simulation_model`, `duration_ms`, `warnings`, `validation_errors`. `RiskInputBase` separately transports `organization_id` (opaque trace only; **not** authorization), `portfolio_id`, `input_snapshot_hash`, `calculation_version`, etc. `MetricValue{name,value,unit}`. `unit` values `fraction`, `currency`, `ratio`, `percentage`, `probability`. 
- **Required shared** `RiskInputBase`: `request_id`, `correlation_id`, `organization_id`, `portfolio_id`, `calculation_version`, `input_snapshot_hash`, `currency`, `portfolio_value`, `lookback_days`, `risk_free_rate`, `minimum_acceptable_return`, `holdings`, `price_history`, `market_data_as_of`, `market_data_source`, `market_data_is_synthetic`. `HoldingInput{ticker,weight,quantity,current_price}`. `PriceSeries{ticker,prices,dates}` oldest→newest. 
- `RiskMethod`: `RISK_METHOD_UNSPECIFIED=0`, `HISTORICAL=1`, `PARAMETRIC=2`, `MONTE_CARLO=3`. 
- `CalculateRiskRequest{base,confidence_level,time_horizon,method}`; `CalculateRiskResponse` `var_pct`,`var_dollar`,`cvar_pct`,`cvar_dollar`, optional `annualized_return`,`annualized_volatility`,`sharpe_ratio`,`sortino_ratio`,`max_drawdown`, `correlation_matrix`, `tickers`, `metrics`. 
- `RunMonteCarloRequest{base,num_simulations,time_horizon,optional random_seed,confidence_level,simulation_model}`. **Proto3 `optional int32 random_seed`** gives explicit presence; **seed 0 valid; no seed ≠ seed 0.** `SimulationModel{UNSPECIFIED=0,CORRELATED_ARITHMETIC_NORMAL_V1=1}`. **Not GBM.** 
- `RunMonteCarloResponse` `final_values{p5,p10,p25,p50,p75,p90,p95}`, `var_dollar`,`cvar_dollar`,`probability_of_loss`,`expected_final_value`,`sampled_paths`,`actual_random_seed`,`initial_value`,`num_simulations`,`time_horizon`, `metadata`. `DoubleArray`. 
- `CalculateVolatilityRequest`,`CalculateVolatilityResponse` historical, EWMA, portfolio, rolling-last volatility + metrics. `CalculateCovarianceRequest{base,estimator=sample|ewma}`; response `covariance_flat`,`dimension`,`tickers`,`estimator`. `CalculateDrawdownRequest`,`CalculateDrawdownResponse` `max_drawdown`,`drawdown_series`. `EngineHealthRequest`,`EngineHealthResponse` `engine_version`,`numpy_ok`,`pandas_ok`,`scipy_ok`,`legacy_analytics_available`,`correlation_id`,`warnings`. Standard `grpc.health.v1.Health`. 
- **No `RunStressTest`.** Phase-0 review proves no backend stress engine; would require documented scenario consistency, shock units, golden tests, versioned correction. 
- **No `OptimizePortfolio`.** No existing approved optimizer. **No `GenerateRecommendationFeatures`.** No existing/approved recommendation engine; LLM cannot replace deterministic risk. 

## Python adapter exact behavior
`python-risk-engine/app/adapters/legacy_analytics_adapter.py` calls, never copies/alters formulas:
- `simple_returns`, `log_returns`, `portfolio_returns`, `annualized_return`, `historical_volatility`, `ewma_volatility`, `portfolio_volatility`, `rolling_volatility`, `sample_covariance`, `ewma_covariance`, `correlation_from_covariance`, `cholesky_decompose` remain available through existing modules. 
- `_prepare` constructs `pd.DataFrame`; `_align_weights` boundary mirrors legacy `RiskService._align_weights`, incl. dropping unmatched tickers + re-normalizing; **no silently changed financial semantics.** Weights finite; current legacy normalization; no shorts/leverage work. 
- **CalculateRisk HISTORICAL:** `sample_covariance`, `historical_var`, `historical_cvar`. **Auxiliary:** `_sharpe`, `_sortino`, `_max_drawdown` exact legacy; `sanitize_numeric`. 
- **CalculateRisk PARAMETRIC:** `ewma_covariance`, `parametric_var`, `parametric_cvar`, `asset_log_returns.mean().values`. 
- **CalculateRisk MONTE_CARLO compatibility:** **preserve current `RiskService.compute_risk_metrics()` legacy fallback**, i.e. `sample_covariance` + `historical_var` + `historical_cvar`, method echoed but **no Monte Carlo VaR**; explicit `metadata.warnings`. **FastAPI `method=monte_carlo` remains unchanged.** 
- **RunMonteCarlo:** `log_returns`, `sample_covariance`, `mean_ret` NaN/Inf→0 *only inside existing SimulationService pipeline*; `run_simulation`, `simulation_summary`, `sample_paths`, `step=max(1,time_horizon//50)`, 50 sampled, downsampled, rounded output paths. `portfolio_value`, `confidence_level`, `num_simulations`, `time_horizon`, `lookback_days`, `random_seed`. No cache. 
- **Calculation `risk_free_rate`,`minimum_acceptable_return`** are transported in protobuf but **current legacy formulas don't read them**; legacy Sharpe `RISK_FREE_DAILY=.05/252`, Sortino `RF=.05`; no silent wiring. 
- **`calculation_version`, `engine_version`, `simulation_model`, `request_id`, `correlation_id`, `duration_ms`, `warnings`, `validation_errors`** populated; optional protobuf scalar outputs use explicit presence; no `0` sentinel for absent `None`. 
- No LLM; no VaR/CVaR/Monte Carlo/covariance/volatility/Sharpe/Sortino/drawdown outside existing deterministic modules. 

## Validation
Fail explicitly `INVALID_ARGUMENT`; **never convert invalid input to `0`, `null`, `false`, or drop it.** Checks:
- `request_id`, `correlation_id`, `portfolio_id` non-empty. `organization_id` transported but no auth; no JWT. 
- finite `portfolio_value`,`risk_free_rate`,`minimum_acceptable_return`, holding `weight`,`quantity`,`current_price`, prices; `portfolio_value>0`. 
- `0 < confidence_level < 1`. `time_horizon`,`lookback_days`,`num_simulations` positive integers. 
- holdings non-empty; unique tickers case-insensitive; price series non-empty; per-series positive + finite; per-series matching `prices` lengths; `dates`, when supplied, matching `prices`, non-empty; **all series equal matching lengths** (Phase-2 contract choice); **at least two observations per series**; no currently silently repaired invalid input. 
- `RiskMethod` specified + supported. `SimulationModel` only `CORRELATED_ARITHMETIC_NORMAL_V1`. `random_seed`, when explicitly provided, non-negative `int32`; generated seed uses `np.random.SeedSequence` mod `2**31-1`. 
- `covariance` square/finite/symmetric check in adapter; **existing legacy `cholesky_decompose` symmetry + ridge regularization remains unchanged;** don't claim rejection of every non-positive-definite matrix. 
- **Insufficient data** separately `FAILED_PRECONDITION`, incl. no price history, <2 observations, no observations after return construction. 
- **Protobuf int32 assignment** of fractional integer values fails before adapter; server uses `INVALID_ARGUMENT`. 
- `NOT_FOUND` for `FileNotFoundError`; `RESOURCE_EXHAUSTED` `MemoryError`/capacity; `DEADLINE_EXCEEDED` timeout; `INTERNAL` unexpected; safe status details only. 
- `VALIDATION_ERROR` response `detail` not used. `CalculationMetadata.validation_errors` empty on successful calls; errors are raised, not silently zeroed. 

## Correlation & observability
- ASP.NET `CorrelationIdMiddleware`: reads/creates `X-Correlation-ID`, max 128 safe `[A-Za-z0-9._:-]`, returns response header, `HttpContext.Items`, logging scope, `Activity`. `X-Correlation-ID`. 
- `RiskEngineGrpcClient` + API extensions + servicer propagate `x-correlation-id`,`x-request-id`, W3C `traceparent`,`tracestate`,`baggage`. `organization_id`. `correlation_id`. **No JWT, password, secret, or caller Authorization forwarded to Python.** 
- Python logs structlog JSON `request_id`,`correlation_id`,`operation`,`duration_ms`,`error`, `event`, `timestamp`, `level`; unexpected stack traces internal logs only, safe gRPC. 
- ASP.NET JSON console + scopes; **OpenTelemetry tracing/metrics/logs** `PortfolioRisk.Api`, `http`, `aspnetcore`, runtime; `OTLP` conditional `OpenTelemetry:Endpoint`; no exporter required; no PII. 
- **ProblemDetails** `application/problem+json`, `type`,`title`,`status`,`detail`,`instance`, `extensions.errorCode`,`correlationId`,`traceId`. Stable `internal_error`; safe `detail`; production no internal exception message/stack/connection/file. `DomainException`. 
- **CORS** `Cors:AllowedOrigins`, `WithOrigins`, no `*`, no `AllowAnyOrigin`, no credentials in Phase 2; production empty denies. 
- API versioning `Asp.Versioning` `DefaultApiVersion=1`, `AssumeDefault`, `ReportApiVersions`, `UrlSegment`,`X-Api-Version`,`api-version`; `/api/v1` reserved; health unversioned. 
- OpenAPI Swashbuckle `/swagger/v1/swagger.json`, Swagger `/swagger` in Development, optional production `OpenApi:EnabledInProduction`. No Python doc exposure. `MapOpenApi` not required. 

## Health
- `/health/live` no external dependency; `/health/startup` optional; `/health/ready` `RiskEngineHealthCheck` `CheckEngineHealth`; `/health` FastAPI untouched. 
- Ready `Healthy` only `numpy`,`pandas`,`scipy`,`legacy_analytics_available`; `Degraded` partial; `Unhealthy` timeout/cancelled/unavailable. `engineVersion` `correlationId` `traceId`. `RiskEngine:HealthTimeoutSeconds`; `FEATURE__ENABLE_GRPC_ENGINE_HEALTH`. 
- Python `CheckEngineHealth` probes NumPy/Pandas/SciPy + callable existing analytics. No PostgreSQL/Redis/RabbitMQ in readiness. 
- Liveness independently reports process. 

## Cancellation & errors
- gRPC `CancellationToken`, per-call `deadline` `RiskEngine:DefaultDeadlineSeconds`, health timeout, graceful shutdown. 
- `asyncio.to_thread` avoids blocking event loop; **already-running NumPy cannot always be cancelled; deadline may end caller waiting but can't guarantee computation stopped.** No cancellation claim for Python compute. No retries on `CalculateRisk`/`RunMonteCarlo`, avoiding duplicate non-idempotent expensive work; no retry `POST`; no idempotency in Phase 2. 
- **What moves later:** ASP.NET Core portfolio/holdings/risk/simulation APIs, EF Core, tenant/auth/RBAC, risk history, cache invalidation/redesign, RabbitMQ/outbox/worker, risk limits, stress scenarios, recommendations. 
- **What remains:** FastAPI `/api/v1/*`; Python `backend/app/analytics`; `SimulationService`,`RiskService`; existing schemas/services/repositories/models/migrations; Redis keys/TTL; PostgreSQL; frontend points at FastAPI. `Python grpc` not publicly exposed; only ASP.NET internal caller. 
- **Rollback:** remove/disable Phase-2 registration, keep FastAPI; revert additive `.gitignore`, docs, `src`,`tests`,`contracts`,`python-risk-engine`, `docker-compose.phase2.yml`, `.env.example`; generated `bin`,`obj`,`__pycache__`,`frontend/tsconfig.tsbuildinfo` not deliverables; no DB migration; no data; no FastAPI/frontend change; restore feature flag if later used. 
