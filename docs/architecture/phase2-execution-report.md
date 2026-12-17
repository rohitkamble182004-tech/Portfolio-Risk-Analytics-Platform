# Phase 2 Execution Report

**Phase 2 implemented and verified. Phase 3 has not started.** All outputs below are from commands actually executed; failed attempts during development are recorded separately, not hidden. No existing FastAPI route, Python calculation formula, PostgreSQL/Alembic schema, Redis key, existing test, fixture, migration, or frontend behavior was removed or changed. No real secrets were committed. 

## 1. Files inspected

Before writing, re-read actual repository source + Phase-0/Phase-1 outputs:
- `docs/architecture/current-state.md`, `frontend-api-dependency-map.md`, `database-inventory.md`, `redis-inventory.md`, `risk-engine-inventory.md`, `architecture-mapping.md`, `migration-plan.md`, `financial-correctness-review.md`, Phase-1 `backend/app/tests/golden/*`.
- `backend/app/main.py`, `config.py`, `api/v1/*`, `services/*`, `analytics/*`, `schemas/*`, `db/*`, `models/*`, `cache/*`, `middleware/*`, `tests/*`, `requirements*.txt`, `pyproject.toml`, `Dockerfile`, `alembic` state (unchanged); `backend/app/analytics` especially `returns`, `volatility`, `covariance`, `var`, `cvar`, `monte_carlo`, `sanitize`; `RiskService`, `SimulationService`.
- Frontend `package.json`, `next.config.js`, services, hooks, pages; confirmed no frontend edits.
- Root `.gitignore`, README; confirmed `src`, `python-risk-engine`, `contracts`, `docker-compose.phase2.yml`, `.env.example` did not exist. 
- `.NET` scratch verification of `net10.0`, runtimes SDKs; local `dotnet --list-sdks`. 

## 2. Files created

### Protobuf + Python `python-risk-engine`
- `contracts/proto/risk/v1/risk.proto`.
- `python-risk-engine/app/__init__.py`, `_legacy_bootstrap.py`, `grpc_server.py`.
- `python-risk-engine/app/adapters/__init__.py`, `legacy_analytics_adapter.py`.
- `python-risk-engine/app/servicers/__init__.py`, `risk_engine_servicer.py`.
- `python-risk-engine/app/validation/__init__.py`, `grpc_input_validator.py`.
- `python-risk-engine/app/generated/risk/v1/risk_pb2.py`, `risk_pb2_grpc.py`, package `__init__.py`s. **Generated protobuf output regenerated + emitted in matching form; checked in.** Local Windows `grpc_tools` blocked, but output generated in clean Linux Docker `grpcio-tools`. 
- `python-risk-engine/tests/__init__.py`, `test_golden_parity.py`, `test_grpc_contract.py`, `test_seeded_monte_carlo.py`, `test_validation.py`.
- `python-risk-engine/requirements.txt`, `requirements-dev.txt`, `Dockerfile`, `.dockerignore`, `.env.example`, `pyproject.toml`, `README.md`.
- **Python `app/analytics` contents were not copied, modified, or reimplemented.** Adapter appends legacy `backend/app` to `app.__path__`. 

### ASP.NET Core `src`
- `PortfolioRisk.sln`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `global.json`.
- `PortfolioRisk.Api`: `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Dockerfile`, `Health/RiskEngineHealthCheck.cs`, `Middleware/CorrelationIdMiddleware.cs`, `Middleware/ExceptionHandlingMiddleware.cs`, `Extensions/ApiDocumentationExtensions.cs`, `ApiVersioningExtensions.cs`, `HealthCheckExtensions.cs`, `OpenTelemetryExtensions.cs`, `GrpcClientExtensions.cs`, csproj.
- `PortfolioRisk.Application`: `Abstractions/Risk/IRiskEngineClient.cs`, `RiskEngineOptions.cs`, `Common/Result.cs`, `Error.cs`, csproj. 
- `PortfolioRisk.Domain`: `Common/Entity.cs`, `DomainException.cs`, csproj. 
- `PortfolioRisk.Infrastructure`: `PortfolioRiskInfrastructureMarker.cs`, csproj (no EF/PostgreSQL/Redis/RabbitMQ). 
- `PortfolioRisk.Contracts`, `PortfolioRisk.RiskGrpc`, `PortfolioRisk.Worker`. `RiskGrpc` `RiskEngineGrpcClient.cs`; generated protobuf + `Grpc.Tools`. `RiskGrpc` methods `CheckEngineHealth`, `CalculateRisk`, `RunMonteCarlo`. 
- `PortfolioRisk.Worker/Program.cs` **shell only**. 
- Required six test projects + `tests/PortfolioRisk.Tests.sln`; `tests/Directory.Build.props`, `tests/Directory.Packages.props`. 

### Tests
- `tests/PortfolioRisk.Domain.Tests/EntityTests.cs`. 
- `tests/PortfolioRisk.Application.Tests/Risk/RiskEngineClientContractTests.cs`. 
- `tests/PortfolioRisk.Infrastructure.Tests/Phase2InfrastructureTests.cs`. 
- `tests/PortfolioRisk.ContractTests/Risk/RiskGrpcContractTests.cs`. 
- `tests/PortfolioRisk.Api.IntegrationTests/Health/HealthEndpointTests.cs`, `Middleware/ExceptionHandlingMiddlewareTests.cs`. 
- `tests/PortfolioRisk.ArchitectureTests/ArchitectureTests.cs`. 

### Deployment + docs
- `docker-compose.phase2.yml`. 
- `.env.example`, `python-risk-engine/.env.example`. 
- `docs/architecture/phase2-contract-decisions.md`. 
- This `phase2-execution-report.md`. 
- **Modified:** `.gitignore` additive `.NET`, generated `__pycache__`, `.pytest_cache`, `bin`,`obj`, `*.dll`,`*.pdb`; `docs/architecture/migration-plan.md` Phase-2 corrections to match implemented artifacts/version. `frontend/next-env.d.ts` was restored after Next verification. No tracked file under `backend`, `frontend`, existing `docs/architecture` Phase-0 content other than `migration-plan`, or Python analytics was modified. 

## 3. Contracts

**Protobuf `risk.v1`.** Service `RiskEngineService`. 
```
CalculateRisk(CalculateRiskRequest) returns CalculateRiskResponse
RunMonteCarlo(RunMonteCarloRequest) returns RunMonteCarloResponse
CalculateVolatilityMetrics(CalculateVolatilityRequest) returns CalculateVolatilityResponse
CalculateCovariance(CalculateCovarianceRequest) returns CalculateCovarianceResponse
CalculateDrawdown(CalculateDrawdownRequest) returns CalculateDrawdownResponse
CheckEngineHealth(EngineHealthRequest) returns EngineHealthResponse
```
No `RunStressTest`, `OptimizePortfolio`, `GenerateRecommendationFeatures`. 

**Metadata** `request_id`,`correlation_id`,`organization_id`,`portfolio_id`,`calculation_version`,`input_snapshot_hash`,`currency`,`portfolio_value`,`lookback_days`,`risk_free_rate`,`minimum_acceptable_return`,`holdings`,`price_history`,`market_data_as_of`,`market_data_source`,`market_data_is_synthetic`. Response `CalculationMetadata` `request_id`,`correlation_id`,`engine_version`,`calculation_version`,`simulation_model`,`duration_ms`,`warnings`,`validation_errors`. `organization_id` trace only. 

**Risk** `HISTORICAL`,`PARAMETRIC`,`MONTE_CARLO`. **CalculateRisk.MONTE_CARLO explicitly preserves current legacy fallback, not actual Monte Carlo.** `RunMonteCarlo` actual current seeded `CORRELATED_ARITHMETIC_NORMAL_V1`; **not conventional lognormal GBM**. Explicit `optional random_seed`; seed `0`; actual seed returned; no seed random seed generated; no cache. 

**Version** `risk.v1`, contract version `1`, `engine_version=1.0.0-phase2`, `calculation_version=legacy-python-1`, `simulation_model`. **Validation** `INVALID_ARGUMENT`,`FAILED_PRECONDITION`,`NOT_FOUND`,`RESOURCE_EXHAUSTED`,`DEADLINE_EXCEEDED`,`INTERNAL`. **No silently `0`/`null`.** Known output sanitization inside legacy functions remains unchanged. **Cancellation** `CancellationToken` + gRPC deadline; no guarantee NumPy thread stops. 

## 4. Commands executed

### Required baseline + regression (actual)
```powershell
cd backend
venv/Scripts/python -m pytest app/tests -q
# EXIT=0; 184 passed, 9 warnings
```
(Phase-1 baseline before Phase-2 was **155 passed, 9 warnings**; added Phase-1 golden 29 = 184.) 

```powershell
cd backend
venv/Scripts/python -m pytest app/tests/golden -q
# EXIT=0; 29 passed
```
Both run again **after Phase-2 changes**; backend unchanged. 

```powershell
cd python-risk-engine
python -m pytest tests -v
```
On Windows local native `grpc` / `grpcio-tools` components can't load under Application Control, so full `grpc` verification was executed in clean Linux Docker. Actual equivalent command executed:
```bash
docker run --rm -v <repo>:/repo -w /repo python:3.12-slim sh -c \
  "pip install -q -r python-risk-engine/requirements-dev.txt -r backend/requirements.txt && \
   cd python-risk-engine && python -m pytest tests -v"
```
**Output `EXIT=0; 70 passed`.** Locally without grpc, `PYTHONPATH=python-risk-engine ... pytest python-risk-engine/tests -q` gave **56 passed, 1 skipped** because only grpc contract test module was skipped; not a full test claim. 

```powershell
cd src
dotnet restore
dotnet build --no-restore
```
**EXIT=0; Build succeeded; 0 warnings; 0 errors.** Warnings-as-errors `-warnaserror` also verified in Docker. 

```powershell
cd tests
dotnet test
```
Local Windows runs reach test discovery only to **Application Control policy blocking generated `.dll`**; full verification was executed in clean Linux Docker `mcr.microsoft.com/dotnet/sdk:10.0`. Equivalent actual command:
```bash
docker run ... sh -c "cd tests && dotnet restore PortfolioRisk.Tests.sln && dotnet test PortfolioRisk.Tests.sln -warnaserror"
```
**25 passed / 25 total; 0 failed; 0 skipped.** Per project:
- `PortfolioRisk.Domain.Tests` 1
- `PortfolioRisk.Application.Tests` 2
- `PortfolioRisk.Infrastructure.Tests` 1
- `PortfolioRisk.ContractTests` 6
- `PortfolioRisk.ArchitectureTests` 6
- `PortfolioRisk.Api.IntegrationTests` 9
Also run `dotnet test ... -warnaserror`. 

```powershell
cd frontend
npm run build
```
**EXIT=0; Next.js 16.2.6 production build; 0 compile errors; routes unchanged.** `frontend/next-env.d.ts` restored. 

### Other actual verification
```powershell
dotnet new ...                         # scratch .NET 10 template checks
dotnet restore src/PortfolioRisk.sln
dotnet build src/PortfolioRisk.sln --no-restore -warnaserror
dotnet format ...                      # attempted; formatting verification blocked by generated-artifact/solution noise, not a required test
```
**Protobuf checks:** `grpcio-tools` in Linux Docker generated Python output; `Grpc.Tools` generated C# output; contract tests; generated `CalculateRisk` serialization; invalid field; seed `0`; metadata; protobuf package + method set. 

**Docker Compose** (`POSTGRES_PASSWORD=<local-only-placeholder>`; no real secret):
```powershell
docker compose -f docker-compose.phase2.yml config --quiet
docker compose -f docker-compose.phase2.yml up --build -d
docker compose -f docker-compose.phase2.yml ps
docker compose -f docker-compose.phase2.yml logs --tail=100
```
**Build `EXIT=0`.** `portfolio-risk-engine` **healthy**; `postgres` healthy; `redis` healthy; API created; API eventually `/health/live` `200`. We saw initial `appsettings.Urls` prevent `ASPNETCORE_URLS`, then made explicit `app.Urls` override; rebuilt. 
**Logs** scanned for `error`,`fail`,`exception`; one **development diagnostic** `CalculateRisk` `INTERNAL` was reproduced after optional `None` output issue and fixed; final probe passes. No unknown final `error` lines in Compose check. 

**Health actual outputs:**
```json
GET /health/live → 200 {"status":"Healthy","checks":[]}
GET /health/ready → 200 {"status":"Healthy", ... "python_risk_engine":{"engineVersion":"1.0.0-phase2","numpyOk":true,"pandasOk":true,"scipyOk":true,"legacyAnalyticsAvailable":true}}
```
`X-Correlation-ID: phase2-verify-123` returned. Python standard health `Check(service="risk.v1.RiskEngineService")` → `SERVING`. 

**CalculateRisk live probe:** Python `CalculateRisk`, `HISTORICAL`, `confidence_level=.95`, `time_horizon=1`, `lookback_days=60`, `portfolio_value=100000`, one `AAA` holding, 60 positive prices; `request_id`,`correlation_id`,`portfolio_id`,`organization_id`,`calculation_version=legacy-python-1`. Output included `var_dollar`,`cvar_dollar`, `metadata.correlation_id`, `metadata.engine_version`, `metadata.calculation_version`. VaR sign was negative in this deliberately always-positive-trend sample; **this preserves legacy output, is not a formula correction.** 

**FastAPI check** `GET http://127.0.0.1:8001/health` → `{"status":"ok","version":"1.0.0"}`; baseline test `155`, after Phase2 `184`, **no FastAPI diff.** **Frontend** `npm run build`. 

```powershell
docker compose -f docker-compose.phase2.yml down -v   # scratch verification cleanup only
```
**Docker `down -v` applies only to Phase-2 scratch compose volumes created for verification, not repo-defined user data.** We did not alter pre-existing `portfolio_db`, `fashion-*`, or other containers/volumes. 

## 5. Failures encountered and fixes (nothing left claimed passing that wasn't)

1. **Phase-1 frontend baseline** `npm test`, type-check test errors, `next lint`; reported; no frontend changes. 
2. **VSTest `GetTestHostPath` NRE / locally blocked assemblies.** Confirmed not formula issue. We accidentally tried xUnit v3 + `Microsoft.TestPlatform`, then reverted cleanly. Final repo uses **xUnit v2 + `Microsoft.NET.Test.Sdk` `17.14.1` + `xunit` `2.9.3` + `xunit.runner.visualstudio` `3.1.4`.** We discovered poisoned `bin/obj`; removed generated artifacts; final clean Docker run passed. **We did not alter repo test expectations.** 
3. **.NET OpenAPI `Microsoft.OpenApi.Models`.** On `Microsoft.OpenApi` v3, changed `OpenApiInfo` namespace; final Swashbuckle doc filter uses `HttpMethod`, `OpenApiPathItem`, `OpenApiOperation`, `OpenApiResponses`, no `Microsoft.OpenApi.Models`. Health endpoints added `HealthCheckOpenApiDocumentFilter`. 
4. **.NET `RiskEngineGrpcClient`.** Removed `Microsoft.AspNetCore.Http`; added W3C metadata; concrete `CalculateRiskAsync`,`RunMonteCarloAsync`. `RiskEngineOptions`. 
5. **.NET build** `WithOpenApi` obsolete attempt reverted; not final. `OutputType` experiments on test projects reverted. 
6. **Worker** `OutputType=Exe`. 
7. **Docker user** original `risk` creation replaced with image-provided `app`. `wget` added for healthcheck. 
8. **Container URL** appsettings `Urls` conflict; explicit `app.Urls` override from `ASPNETCORE_URLS`. 
9. **Python optional metric `None`.** `_metric` no longer attempts `float(None)`; optional `sharpe`,`sortino`,`max_drawdown` omitted from `metrics`, explicit protobuf fields left unset. `_metric` required fields always numeric. 
10. **Python protobuf generated import** `risk.v1` rewritten to `app.generated.risk.v1`. 
11. **Validation tests** adjusted test syntax, not validation semantics. 
12. **`_prices_dataframe`,`_prepare`.** No formula edits. 
13. **Windows `grpcio-tools`,`grpcio`,`grpc`** blocked; used Docker. **Protoc Windows plugin** not final; no repo runtime dependency on local `protoc`. 
14. **Generated artifacts** removed; `.gitignore`. 
15. **No existing test failure was fixed by weakening it; no Phase-1 test expectation changed.** Failed verification attempts after generated-artifact contamination were resolved by restoring generated state / correct checks, not by changing requirements. 

## 6. Known limitations

- **No public portfolio/risk/simulation/stress endpoints**; no EF; no tenant; no auth; no DB schema changes; no migration; no Redis changes; no cache key redesign; no RabbitMQ/outbox/worker; no async jobs; no recommendation. 
- **Python `CalculateRisk`** receives already validated `price_history`; it does not fetch market data; `organization_id` not authorization. 
- `CalculateVolatilityMetrics`,`CalculateCovariance`,`CalculateDrawdown` preserve legacy formula issues; no correction. **CalculateRisk.MONTE_CARLO legacy misroute preserved.** 
- `CalculateRisk` `validation` Phase-2 rejects invalid `nan`, infinities, negative prices, mismatched lengths, duplicate tickers, insufficient observations; **this is contract validation, not formula correction.** 
- `RunMonteCarlo` outputs can include negative portfolio value / negative VaR depending legacy input; don't infer correctness. No convergence test; no cancellation of running NumPy. `num_simulations` capacity limits not added. 
- `PRICE_HISTORY` requires matching equal lengths; existing FastAPI can complete-case `log_returns`; adapter contract intentionally stricter but FastAPI unchanged. 
- `metadata.validation_errors` empty on success; invalid inputs `abort`. `warnings` include monte_carlo fallback, synthetic, unmatched tickers. 
- `risk_free_rate`,`minimum_acceptable_return`,`currency`,`quantity`,`current_price`,`market_data_*`,`input_snapshot_hash` transported; not used by current legacy formulas. 
- `CalculationMetadata.simulation_model="NONE"` for non-Monte-Carlo responses. `SimulationModel` currently one value. 
- **Docker** API healthcheck `wget`; no production TLS/mTLS/RLS/network policy; `0.0.0.0` Python bound only on trusted container network; no public `ports`. 
- **OpenTelemetry** registered + correlation; **`Grpc.Net.Client` trace injection may coexist with explicit `traceparent`; collector export only if endpoint configured.** 
- **Compose** PostgreSQL/Redis start for existing FastAPI but no FastAPI service included in Phase-2 compose; separate original `backend/docker-compose.yml` remains. 
- `.env.example` placeholders only. `Serilog` name in appsettings not wired; structured JSON console used. `DOTNET_ENVIRONMENT`,`ASPNETCORE_URLS`, etc in `.env.example`. 
- `dotnet format` attempted but generated artifacts and solution selection noise; **not a Phase-2 exit requirement**, but formatting CI remains later. 
- **Local Windows Application Control** prevented native test execution; full tests verified in Linux Docker, which honestly satisfies execution but local `cd tests; dotnet test` cannot run in this sandbox. 

## 7. Rollback instructions

**No data/schema rollback needed.** Phase 2 adds no migrations. 
1. Remove Phase-2 feature/registration if later wired; leave FastAPI base URL + routes intact. 
2. Revert tracked `.gitignore`, `docs/architecture/phase2-*`, `docs/architecture/migration-plan.md`, `.env.example`, `docker-compose.phase2.yml`, `contracts`, `python-risk-engine`, `src`, `tests`. Since no pre-existing `src`,`tests`,`contracts`,`python-risk-engine` dirs were found in Phase 0, removal would restore baseline, but no removal was performed. 
3. Delete only generated `bin`,`obj`,`__pycache__`,`.pytest_cache`,`frontend/tsconfig.tsbuildinfo` if regenerating; **not user content.** 
4. Revert `frontend/next-env.d.ts` if Next rewrites it (restored in verification). 
5. Stop/remove only `portfolio-risk-phase2-*` scratch compose containers + `postgres-data`,`redis-data` created for verification; never `FLUSHALL`, never drop shared PostgreSQL/Redis, never delete pre-existing `portfolio_db`/`fashion-db`. 
6. Re-run backend **184**, golden **29**, frontend `npm run build`, verify FastAPI `/health`. 

## 8. Confirmation

- **Phase 3 has not started.** No authentication, users, organizations, tenant isolation, RBAC, EF Core migrations, persistence changes, risk history, risk limits, Redis redesign, RabbitMQ, outbox, worker processing, stress engine, optimizer, AI, frontend cutover, FastAPI removal, formula correction, production deployment, Kafka, or other out-of-scope work. 
- **Existing Python `backend/app/analytics/*` formulas unchanged**; FastAPI + PostgreSQL + Redis + frontend unchanged. 
- **Golden outputs unchanged**; Phase-1 **184** + Phase-2 parity + Phase-2 regression **70** + Phase-2 .NET **25** verified. 
- **All Phase-2 exit criteria addressed**, except environment-specific notes above; no unverified success is claimed. 
