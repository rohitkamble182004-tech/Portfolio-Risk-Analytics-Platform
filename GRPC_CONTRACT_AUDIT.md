# gRPC Contract Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in `contracts/` and `python-risk-engine/` and `src/PortfolioRisk.RiskGrpc/` (excluding `node_modules/`, `obj/`, `bin/`, `.git/`).

## 1. Proto Contract Summary

**Package/service:** `risk.v1` / `RiskEngineService` (`csharp_namespace = "PortfolioRisk.RiskGrpc.V1"`). Contract comment: calculation-only internal; no auth tokens; `organization_id` is opaque tracing context only.

### RPCs (6 total, listed in contract order)

| # | RPC | Request | Response |
|---|---|---|---|
| 1 | `CalculateRisk` | `CalculateRiskRequest` | `CalculateRiskResponse` |
| 2 | `RunMonteCarlo` | `RunMonteCarloRequest` | `RunMonteCarloResponse` |
| 3 | `CalculateVolatilityMetrics` | `CalculateVolatilityRequest` | `CalculateVolatilityResponse` |
| 4 | `CalculateCovariance` | `CalculateCovarianceRequest` | `CalculateCovarianceResponse` |
| 5 | `CalculateDrawdown` | `CalculateDrawdownRequest` | `CalculateDrawdownResponse` |
| 6 | `CheckEngineHealth` | `EngineHealthRequest` | `EngineHealthResponse` |

No `RunStressTest` / `OptimizePortfolio` RPCs exist (confirmed by grep and by `test_grpc_contract.py` assertion: "contract name/package/method set includes 6 methods and excludes `RunStressTest`/`OptimizePortfolio`").

### Messages / Enums (field numbers / types, as defined in `risk.proto`)

- **`RiskInputBase`** (base for all requests): 1 `request_id string`, 2 `correlation_id string`, 3 `organization_id string` (tracing only), 4 `portfolio_id string`, 5 `calculation_version string`, 6 `input_snapshot_hash string`, 7 `currency string`, 8 `portfolio_value double`, 9 `lookback_days int32`, 10 `risk_free_rate double`, 11 `minimum_acceptable_return double`, 12 `repeated HoldingInput holdings`, 13 `repeated PriceSeries price_history`, 14 `market_data_as_of string`, 15 `market_data_source string`, 16 `market_data_is_synthetic bool`.

- **`HoldingInput`**: 1 `ticker string`, 2 `weight double`, 3 `quantity double`, 4 `current_price double`.

- **`PriceSeries`**: 1 `ticker string`, 2 `repeated double prices` (oldest->newest), 3 `repeated string dates` (optional).

- **`RiskMethod`** enum: UNSPECIFIED=0, HISTORICAL=1, PARAMETRIC=2, MONTE_CARLO=3.

- **`CalculateRiskRequest`**: 1 `base RiskInputBase`, 2 `confidence_level double`, 3 `time_horizon int32`, 4 `method RiskMethod`.

- **`CalculateRiskResponse`**: 1 `metadata CalculationMetadata`, 2 `repeated MetricValue metrics`, 3 `var_pct double`, 4 `var_dollar double`, 5 `cvar_pct double`, 6 `cvar_dollar double`, 7 `optional annualized_return double`, 8 `optional annualized_volatility double`, 9 `optional sharpe_ratio double`, 10 `optional sortino_ratio double`, 11 `optional max_drawdown double`, 12 `repeated DoubleArray correlation_matrix`, 13 `repeated string tickers`.

- **`SimulationModel`** enum: UNSPECIFIED=0, CORRELATED_ARITHMETIC_NORMAL_V1=1.

- **`RunMonteCarloRequest`**: 1 `base RiskInputBase`, 2 `num_simulations int32`, 3 `time_horizon int32`, 4 `optional random_seed int32` (explicit presence; seed 0 valid), 5 `confidence_level double`, 6 `simulation_model SimulationModel`.

- **`RunMonteCarloResponse`**: 1 `metadata CalculationMetadata`, 2 `final_values PercentileSet`, 3 `var_dollar`, 4 `cvar_dollar`, 5 `probability_of_loss`, 6 `expected_final_value`, 7 `repeated DoubleArray sampled_paths`, 8 `actual_random_seed int32`, 9 `initial_value double`, 10 `num_simulations int32`, 11 `time_horizon int32`.

- **`CalculateVolatilityRequest`**: 1 `base RiskInputBase`. **`CalculateVolatilityResponse`**: 1 `metadata CalculationMetadata`, 2 `repeated MetricValue metrics`, 3 `historical_volatility`, 4 `ewma_volatility`, 5 `portfolio_volatility`, 6 `rolling_volatility_last`.

- **`CalculateCovarianceRequest`**: 1 `base RiskInputBase`, 2 `estimator CovarianceEstimator`. `CovarianceEstimator` enum: UNSPECIFIED=0, SAMPLE=1, EWMA=2. **`CalculateCovarianceResponse`**: 1 `metadata CalculationMetadata`, 2 `repeated double covariance_flat`, 3 `dimension int32`, 4 `repeated string tickers`, 5 `estimator string`.

- **`CalculateDrawdownRequest`**: 1 `base RiskInputBase`. **`CalculateDrawdownResponse`**: 1 `metadata CalculationMetadata`, 2 `max_drawdown double`, 3 `repeated double drawdown_series`.

- **`CalculationMetadata`**: 1 `request_id`, 2 `engine_version`, 3 `calculation_version`, 4 `simulation_model`, 5 `duration_ms int64`, 6 `repeated string warnings`, 7 `repeated string validation_errors`, 8 `correlation_id`.

- **`MetricValue`**: 1 `name`, 2 `value double`, 3 `unit string`.

- **`PercentileSet`**: 1 `p5`, 2 `p10`, 3 `p25`, 4 `p50`, 5 `p75`, 6 `p90`, 7 `p95`.

- **`DoubleArray`**: 1 `repeated double values`.

- **`EngineHealthRequest`**: 1 `request_id`, 2 `correlation_id`, 3 `organization_id` (tracing only). **`EngineHealthResponse`**: 1 `engine_version`, 2 `numpy_ok`, 3 `pandas_ok`, 4 `scipy_ok`, 5 `legacy_analytics_available`, 6 `correlation_id`, 7 `repeated string warnings`.

### Comparison / Versioning / Reserved

- **Proto vs Python servicer:** method names/signatures match exactly (`CalculateRisk`, `RunMonteCarlo`, `CalculateVolatilityMetrics`, `CalculateCovariance`, `CalculateDrawdown`, `CheckEngineHealth`). Python generated stub enforces same gRPC package/service path `risk.v1.RiskEngineService`.

- **Proto vs C# generated usage:** C# uses generated `RiskEngineService.RiskEngineServiceClient` and message types under `PortfolioRisk.RiskGrpc.V1` (matches `csharp_namespace`). `RiskEngineGrpcClient` (adapter) exposes only `CheckEngineHealthAsync`, `CalculateRiskAsync`, `RunMonteCarloAsync` passthroughs; no C# wrapper methods for `CalculateVolatilityMetrics`, `CalculateCovariance`, `CalculateDrawdown` despite proto/client support.

- **Proto vs C# application integration:** `IRiskCalculationEngine` only exposes `CalculateRiskAsync` and `RunMonteCarloAsync` (`RiskOrchestration/IRiskCalculationEngine.cs`); higher-level orchestration has no volatility/covariance/drawdown engine calls.

- **Versioning/reserved fields:** no `reserved` field numbers/names and no explicit proto version field beyond package `v1` and payload metadata fields (`engine_version`, `calculation_version`, `schema` not present; metadata carries versions). Field numbering is contiguous/no gaps observed.

- **Generated stubs location:** Python checked-in at `python-risk-engine/app/generated/risk/v1/*` (also `__pycache__` present). C# stubs are generated at build time via Grpc.Tools from `../../contracts/proto/risk/v1/risk.proto` (`PortfolioRisk.RiskGrpc.csproj`, `GrpcServices="Client"`).

## 2. C# Client / Adapter Surface

`RiskEngineGrpcClient.cs` (`src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs`):
- **Exposed methods:** `CheckEngineHealthAsync`, `CalculateRiskAsync`, `RunMonteCarloAsync`.
- **Pattern:** each builds proto request record, sets metadata/deadline via configured `RiskEngineGrpcClient` options, awaits gRPC unary call, maps response/metadata back via `MapRpcException`.
- **Deadlines:** health uses `HealthTimeoutSeconds`; calc/MC use `DefaultDeadlineSeconds`; validates positive.
- **Metadata:** passes correlation/request IDs in both proto fields and metadata (`x-correlation-id`, `x-request-id`), attaches `traceparent`/`tracestate` from `Activity.Current` when present; no JWT/caller credentials forwarded.
- **Error mapping (`MapRpcException`):** 
  - `InvalidArgument -> RiskValidationException`
  - `FailedPrecondition -> RiskInsufficientDataException`
  - `DeadlineExceeded -> RiskCalculationFailedException("...timed out","deadline_exceeded")`
  - `Unavailable -> ...("... unavailable","engine_unavailable")`
  - `Cancelled -> OperationCanceledException`
  - `ResourceExhausted -> ...("resource limit exceeded","resource_exhausted")`
  - default -> `RiskCalculationFailedException("Python risk calculation failed.","python_risk_engine_failed")`
  - Detail text is bounded/sanitized (`SafeDetail`, 512 chars).

`IRiskCalculationEngine.cs` (`src/PortfolioRisk.Application/RiskOrchestration/IRiskCalculationEngine.cs`):
- **Exposed methods:** `CalculateRiskAsync`, `RunMonteCarloAsync` only.
- **Purpose:** scoped service injected via DI (`PortfolioRiskPersistenceServiceCollectionExtensions`); used by `RiskApplicationService` and `MonteCarloSimulationConsumer`.

### Missing C# abstraction

Three proto RPCs have no C# abstraction path:
- `CalculateVolatilityMetrics`
- `CalculateCovariance`
- `CalculateDrawdown`

These require either (a) adding typed methods to `IRiskCalculationEngine` / `RiskEngineGrpcClient` with same metadata/deadline/error-mapping pattern, or (b) explicit "not supported" contract with `NotImplementedException` mapped to `RiskValidationException`/`RiskCalculationFailedException`.

## 3. Integration Path (how risk API calls gRPC)

### How risk API calls gRPC (sync/async)
- Registration: `Program.cs` calls `AddRiskEngineGrpcClient(...)`; `GrpcClientExtensions.AddRiskEngineGrpcClient` binds `RiskEngine` options (`RiskEngineOptions.Validate()` on startup singleton), registers typed gRPC client `RiskEngineService.RiskEngineServiceClient` with configured address, registers `RiskEngineGrpcClient` and `IRiskEngineClient`.
- Infrastructure DI (`PortfolioRiskPersistenceServiceCollectionExtensions`): registers `IRiskCalculationEngine -> RiskEngineGrpcCalculationClient` (scoped), plus market data/history/limit services; `RiskApplicationService` is scoped.
- Call flow: `RiskApplicationService.RunRiskMetricsAsync` / `RunSimulationAsync` build engine request records, then `await _riskEngine.CalculateRiskAsync(...)` / `RunMonteCarloAsync(...)` (async). The engine implementation `RiskEngineGrpcCalculationClient` maps domain request -> proto request, sets metadata/deadline via `RiskEngineGrpcClient`, awaits gRPC unary call, maps response/metadata back. No sync/blocking gRPC calls observed.
- Worker path: `MonteCarloSimulationConsumer` resolves scoped `IRiskCalculationEngine` and uses `RiskApplicationService` (which calls engine) for async simulation processing; revalidates auth/tenant/ownership before execution.
- gRPC client adapter (`RiskEngineGrpcClient`): passes correlation/request IDs in both proto fields and metadata (`x-correlation-id`, `x-request-id`), attaches `traceparent`/`tracestate` from `Activity.Current` when present; no JWT/caller credentials forwarded. Deadlines: health uses `HealthTimeoutSeconds`; calc/MC use `DefaultDeadlineSeconds`.

### Timeouts/retries/fallback
- gRPC deadlines: set per call with `DateTime.UtcNow.AddSeconds(...)` (`RiskEngineGrpcClient` health/calc/MC). `RiskEngineOptions` defaults: health 5s, default deadline 30s; validates positive.
- Retry/fallback: no gRPC retry policy/interceptor configured in `GrpcClientExtensions` (only address configured). `RiskApplicationService` has cache fallback only: for cache-enabled paths it tries cache `GetOrCreateAsync`; if cache infra fails and factory was not the failing source, it falls back to direct engine call (`IsCacheInfrastructureFailure` guard). No fallback to alternate calculation engine when gRPC fails.

### Health checks
- API readiness health: `RiskEngineHealthCheck` (`/health/ready` predicate by `ReadyTag`) calls `IRiskEngineClient.CheckEngineHealthAsync` with timeout (`RiskEngineOptions.HealthTimeoutSeconds`), includes correlation/trace in data, returns Healthy only when `NumpyOk && PandasOk && ScipyOk && LegacyAnalyticsAvailable`; otherwise Degraded; timeout/cancel/unavailable -> Unhealthy. Logs only exception type/redacted message.
- `/health/ready` and `/health/startup` are bound to risk-engine-tagged checks only (`HealthCheckExtensions`). `/health/ready-phase4e` includes postgres/redis/rabbitmq/worker/outbox + python gRPC tag. `/health/risk-engine|python|python-grpc|grpc` map to python risk engine check.
- Python engine also exposes gRPC standard health service (`grpc.health.v1.Health`) with overall and `risk.v1.RiskEngineService` SERVING.

### Env/config and docker-compose wiring
- Config keys: `RiskEngine:GrpcAddress` (default `http://127.0.0.1:50051`), `RiskEngine:HealthTimeoutSeconds` (5), `RiskEngine:DefaultDeadlineSeconds` (30); also read via configuration binding/env var style. Feature flag: `FEATURE__ENABLE_GRPC_ENGINE_HEALTH` (default true).
- `docker-compose.phase2.yml`: `portfolio-risk-api` sets `RiskEngine__GrpcAddress=http://portfolio-risk-engine:50051`, timeout/deadline envs, depends on `portfolio-risk-engine` healthy (also postgres/redis/rabbitmq healthy). `portfolio-risk-engine` has no host port mapping (internal only), sets bind host `0.0.0.0`, port 50051, reflection/log/max msg envs; but **no compose `healthcheck:` block** for engine service. Worker also gets `RiskEngine__GrpcAddress` and depends on engine healthy. Network `portfolio-risk` bridge; engine intended internal-only.

## 4. Defect List (grounded)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **D1 (P0)** - Compose startup dependency can deadlock on missing engine healthcheck | `docker-compose.phase2.yml` makes `portfolio-risk-api` and `portfolio-risk-worker` `depends_on: portfolio-risk-engine: condition: service_healthy` (API lines ~30-38, worker ~145-153). `portfolio-risk-engine` service (lines ~47-63) defines env/build only; no `healthcheck`. Python image has Dockerfile `HEALTHCHECK` (`python-risk-engine/Dockerfile` lines 38-39), but compose does not declare/confirm healthcheck behavior. | Dependency requires healthy state; without a compose-recognized healthy check, startup can block/fail depending on Docker/Compose behavior. | Healthcheck defined in image but not declared/validated at compose service level; compose wiring assumes healthy condition. | API/worker may not start in phase2 stack; risk calculation/simulation unavailable. | Add explicit `healthcheck` for `portfolio-risk-engine` in `docker-compose.phase2.yml` (grpc_health probe matching Dockerfile) or change depends_on strategy; verify with `docker compose up`. | `docker-compose.phase2.yml` (optionally align with `python-risk-engine/Dockerfile`) | Docker/Compose runtime; grpc health probe availability in container. | Low; config-only. | Existing: none for compose. Proposed: compose smoke test/CI startup check asserting engine becomes healthy and API/worker start. | **P0** |
| **D2 (P1)** - C# risk-engine surface covers only 3/6 proto RPCs | Proto defines 6 RPCs including `CalculateVolatilityMetrics`, `CalculateCovariance`, `CalculateDrawdown` (`contracts/proto/risk/v1/risk.proto`). C# adapter `RiskEngineGrpcClient.cs` exposes only `CheckEngineHealthAsync`, `CalculateRiskAsync`, `RunMonteCarloAsync`. App port `IRiskCalculationEngine.cs` exposes only risk+monte carlo. | Volatility/covariance/drawdown cannot be called through .NET application/engine abstraction even though Python implements them and contract supports them. | Integration layer was scoped to risk metrics + monte carlo; no pass-through/abstraction methods added for remaining RPCs. | New features needing these calculations must bypass abstraction or duplicate gRPC wiring; increases drift risk. | Add typed methods to app port/adapter/client (or explicit "not supported" contract) with same metadata/deadline/error-mapping pattern. | `src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs`, `src/PortfolioRisk.Application/RiskOrchestration/IRiskCalculationEngine.cs`, `src/PortfolioRisk.Infrastructure/RiskOrchestration/RiskEngineGrpcCalculationClient.cs`, related DTOs/tests. | proto already supports; no Python change needed. | Medium (API surface expansion) but low behavioral risk if pass-through. | Existing: Python gRPC contract tests cover methods at Python boundary. Proposed: C# unit/integration tests for each RPC mapping/error mapping. | **P1** |
| **D3 (P1)** - `RiskEngineHealthCheck` uses empty `organization_id` tracing context | `RiskEngineHealthCheck.cs` sets `var organizationId = string.Empty; // no tenant in Phase 2; tracing placeholder only...` and passes it to health RPC. | Health requests always send empty organization tracing context, reducing trace correlation value; inconsistent with "required/non-empty" style used elsewhere for request identifiers. | Hardcoded placeholder because health endpoint is non-tenant-scoped. | Harder to correlate health probe logs/traces in multi-tenant operations; observability gap (not auth gap, org is tracing-only). | Send a stable opaque value like `"system-health"` or known tenant context when available; keep non-authoritative. | `src/PortfolioRisk.Api/Health/RiskEngineHealthCheck.cs` (and tests if added). | none. | Low. | Existing: none specific. Proposed: health-check unit test asserting non-empty org tracing value passed. | **P1** |
| **D4 (P1)** - Synthetic market data blocked late; provider can mark data synthetic | `DailyPriceRiskMarketDataProvider` returns `IsSynthetic=false` for real/empty snapshots (`lines 15-16, 78-82`). `RiskApplicationService` rejects synthetic snapshots before engine call (`RejectSyntheticMarketData`, lines 97, 224, 461-469) with `synthetic_market_data_blocked`. | Guard exists, but no production provider path currently produces synthetic data; any future provider setting `IsSynthetic=true` will fail at runtime after fetch. Legacy FastAPI-era docs indicate drift risk. | Safety guard added without a single explicit typed contract test in this .NET path and with provider behavior split across legacy/new systems. | Either false confidence (if synthetic source introduced elsewhere) or unexpected hard failures when synthetic fallback enabled for dev. Needs explicit policy alignment. | Keep fail-closed for approved calculations; add explicit tests for provider+service behavior and configuration guardrails; ensure no dev synthetic provider is wired into approved prod path. | `RiskApplicationService.cs`, `DailyPriceRiskMarketDataProvider.cs`, DI/config, tests. | market data source policy. | Medium (behavioral policy). | Existing: none observed in inspected C# tests. Proposed: unit test that synthetic snapshot throws `RiskCalculationFailedException`/`synthetic_market_data_blocked`; provider test ensuring no synthetic flag. | **P1** |
| **D5 (P2)** - Legacy financial/correctness issues are intentionally preserved | Python adapter explicitly preserves legacy behavior: historical/parametric/MC method routing fallback (`legacy_analytics_adapter.py` around CalculateRisk, warning when method==monte_carlo), hardcoded RF `0.05/252`, log-return pipeline, `_max_drawdown`/Sharpe/Sortino legacy formulas, Cholesky ridge regularization behavior. Golden parity tests pin current behavior, not correctness (`test_golden_parity.py` header). | Known correctness concerns remain (e.g., monte_carlo returns historical VaR/CVaR with warning; Sharpe/Sortino/max-drawdown conventions; MC arithmetic normal not GBM as named in warning). Changing silently breaks auditability/reproducibility. | Migration strategy chose parity-first wrapper over legacy analytics. | Metrics can be misleading/inconsistent with user expectations; fixing later without versioning breaks auditability. | Only via documented, versioned calculation changes (`calculation_version` bump), golden-before/golden-after, rollout controls. Keep current outputs under `legacy-python-1`. | `python-risk-engine/app/adapters/legacy_analytics_adapter.py`, legacy `backend/app/analytics/*` (external to this engine package), contracts/docs/tests. | product/quant signoff; snapshot/versioning scheme. | High if changed silently; low if preserved. | Existing: golden parity + seeded MC + validation/contract tests. Proposed: versioned "corrected" fixtures alongside legacy fixtures before any formula change. | **P2** |
| **D6 (P2)** - Python gRPC server binds insecure port with default host 0.0.0.0 | `grpc_server.py` binds insecure port on `RISK_ENGINE_BIND_HOST` default `0.0.0.0` (`serve()` lines ~62-104). Compose sets same host env and comments "no host `ports`; restrict Compose network in production" (`docker-compose.phase2.yml`). | If container is accidentally exposed beyond internal network, service has no transport auth/TLS (by contract design) and accepts gRPC calls. | Intended internal-only trust model. | Unauthorized internal-network caller could invoke calculation/health endpoints if network isolation fails. | Keep no-public-port default; enforce network policy/mTLS or mesh at deployment; optionally default bind to container-local interface; add deployment checks. | `python-risk-engine/app/grpc_server.py`, `docker-compose.phase2.yml`, deployment manifests. | infra/network policy. | Medium operational; code change low. | Existing: none. Proposed: deployment/security smoke asserting no host port published and only API/worker network can reach engine. | **P2** |
| **D7 (P2)** - Generated Python stubs/__pycache__ artifacts are committed in source tree | `python-risk-engine/app/generated/risk/v1` contains generated `.py` and `__pycache__/*.cpython-*.pyc` files. | Bytecode artifacts can drift by Python version/platform and create noisy diffs; generated source can drift from `contracts/proto/risk/v1/risk.proto`. | Generated outputs committed; no cleanup rule evidenced in inspected files. | Build/review confusion, possible stale-contract risk if regeneration not disciplined. | Remove `__pycache__` from VCS; add ignore/regeneration script/CI check comparing generated stubs to proto/compiler version. | `python-risk-engine/app/generated/**`, `.gitignore`/CI scripts (if added). | protoc/grpc toolchain pinning. | Low. | Existing: contract tests import generated modules. Proposed: CI "generate and diff clean" check. | **P2** |
| **D8 (P2)** - C# `IRiskCalculationEngine` lacks methods for 3/5 calculation RPCs | `IRiskCalculationEngine.cs` exposes only `CalculateRiskAsync` and `RunMonteCarloAsync`. Proto has 5 calculation-capable RPCs (excluding health): `CalculateRisk`, `RunMonteCarlo`, `CalculateVolatilityMetrics`, `CalculateCovariance`, `CalculateDrawdown`. | Three calculation RPCs have no C# abstraction path; implementors must either bypass the interface or duplicate gRPC calls. | Integration layer was scoped to risk+monte carlo only. | New features needing volatility/covariance/drawdown must bypass abstraction, increasing drift and maintenance burden. | Add method signatures for missing RPCs to `IRiskCalculationEngine`, implement in `RiskEngineGrpcCalculationClient`, or add explicit "not supported" contract. | `src/PortfolioRisk.Application/RiskOrchestration/IRiskCalculationEngine.cs`, `src/PortfolioRisk.Infrastructure/RiskOrchestration/RiskEngineGrpcCalculationClient.cs`, `src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs`. | proto already supports; no Python change needed. | Medium (API surface expansion) but low behavioral risk if pass-through. | Existing: Python gRPC contract tests cover methods at Python boundary. Proposed: C# unit/integration tests for each missing RPC mapping. | **P2** |
| **D9 (P2)** - Market data source config inconsistency between yfinance/alpha_vantage/Finnhub | `backend/app/config.py` declares `market_data_fallback_enabled: bool = True` with production validator forcing false; `alpha_vantage` configured but unused; Finnhub not wired; `DailyPriceRiskMarketDataProvider.cs` exists but provider source not configured in .NET. | Provider selection logic is incomplete; dead `alpha_vantage` config persists; synthetic fallback defaults on outside production; no Finnhub adapter. | Legacy prototype configuration retained through migration; provider contract never hardened. | Risk metrics may be computed from stale/synthetic data; multi-asset claims are unsupported; fabrication risk if synthetic data surfaces as real. | Implement Finnhub-first adapter with explicit `source`, `as_of`, `synthetic=false` in production, Redis caching and rate-limit budget; remove or implement dead `alpha_vantage` config; fail closed when provider data unavailable. | `backend/app/config.py`, `backend/app/services/market_data_service.py`, `.env.example`, .NET risk market-data provider, `DailyPriceRiskMarketDataProvider.cs`. | Provider keys in secret store; fixture set; M2/M3. | High (data integrity/financial correctness). | Mocked provider tests with no live calls; provenance/staleness assertions; config test that production forbids synthetic fallback. | **P0** |
| **D10 (P2)** - No Finnhub adapter exists in .NET codebase | No Finnhub provider implementation found in `src/` or `contracts/`. Legacy `market_data_service.py` uses yfinance; `alpha_vantage` declared but unused. | Product target requires Finnhub-first adapter; currently no .NET provider to fulfill M3 requirements. | Provider contract never implemented; Finnhub not wired. | Cannot claim Finnhub integration for production multi-asset risk; vendor lock-in risk if later wired ad hoc. | Implement Finnhub adapter per M3 spec: `IMarketDataProvider`, `FinnhubProvider`, capability registry, rate-limit budget, provenance, staleness, synthetic=false fail-closed. | New files: `FinnhubProvider.cs`, `MarketDataProviderFactory.cs`, config/env entries, provider capability registry. | Provider API keys; secret store; M3/M2 sequencing. | High (can't meet M3 target without provider). | Mocked Finnhub provider tests with no live calls; config test enforcing production forbids synthetic fallback. | **P2** |

## 5. Evidence Highlights (key line anchors)

- RPCs + error mapping: `python-risk-engine/app/servicers/risk_engine_servicer.py:59-169`.
- Proto contract (6 RPCs, no reserved/versioning fields): `contracts/proto/risk/v1/risk.proto:1-187`.
- C# thin gRPC adapter (health/calc/MC only, deadlines/metadata): `src/PortfolioRisk.RiskGrpc/RiskEngineGrpcClient.cs:25-99`.
- C# engine integration + RPC exception mapping: `src/PortfolioRisk.Infrastructure/RiskOrchestration/RiskEngineGrpcCalculationClient.cs:10-152`.
- App engine port limited to risk+MC: `src/PortfolioRisk.Application/RiskOrchestration/IRiskCalculationEngine.cs:92-96`.
- DI wiring: `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskPersistenceServiceCollectionExtensions.cs:47-61`.
- API gRPC registration/options: `src/PortfolioRisk.Api/Extensions/GrpcClientExtensions.cs:12-31`; `Program.cs:33`.
- Health check behavior: `src/PortfolioRisk.Api/Health/RiskEngineHealthCheck.cs:29-90`; endpoint mapping: `src/PortfolioRisk.Api/Extensions/HealthCheckExtensions.cs:33-77`.
- Compose wiring (internal engine, depends_on healthy, no engine healthcheck): `docker-compose.phase2.yml:16-63,145-153`.
- Synthetic-data block (fail-closed): `src/PortfolioRisk.Application/RiskOrchestration/RiskApplicationService.cs:97,224,461-469`.
- Test intent: parity/current behavior (`python-risk-engine/tests/test_golden_parity.py:1`), seeded MC (`test_seeded_monte_carlo.py`), gRPC contract/validation mapping (`test_grpc_contract.py`, `test_validation.py`).