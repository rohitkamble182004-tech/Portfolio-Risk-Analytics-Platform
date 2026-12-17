# Phase 4F Frontend Cutover Decisions

## Objective
Cut the frontend over from FastAPI to the accepted ASP.NET Core `PortfolioRisk.Api`, move simulation UX from synchronous `POST /simulation/run` to async simulation jobs, surface risk history + risk limits + breaches, and preserve FastAPI for rollback. No Phase 4A-4E behavior, no Python analytics, no gRPC contracts, no PostgreSQL schema, no Redis key format, no financial-calculation changes. FastAPI is not removed. **No Kafka, market-data redesign, stress testing, AI recommendations, or new risk analytics.** Phase 4F only.

## Non-negotiables preserved
- Python analytics formulas unchanged; Python gRPC contracts unchanged.
- PostgreSQL schemas unchanged; existing migrations unchanged; no new tables.
- Redis key formats unchanged; FastAPI `REDIS_URL`, cache keys, `RedisCacheService`, `ICacheService`, `CacheKeyBuilder`, `CachePolicy`, `CacheEnvelope`, `Simulation`, `Risk` cache keys unchanged.
- No FastAPI routes/services removed; `backend/` untouched.
- `historical`, `parametric`, `monte_carlo` legacy historical fallback preserved; golden fixtures preserved; `POST /simulation/run` retained; sync `POST /api/v1/simulation/run` retained.
- Tenant + user identity from verified JWT claims; no client-controlled tenant/user/portfolio injection; no JWT forwarded to Python; worker reads trusted message payloads only.
- No LLM-computed financial metric; no synthetic market data; `DailyPriceRiskMarketDataProvider`, `DailyPrice`, `MarketDataSource`, `MarketDataAsOfReference`, `MarketDataIsSynthetic`, `log_returns`, `RandomSeed` handling unaffected.

## API Client Cutover

### Base URL + auth centralization
- `frontend/services/apiClient.ts` remains the single HTTP client. Axios instance; `Content-Type`, `Accept`, `X-Request-ID`, `X-Client`, `X-Correlation-ID`; `Authorization: Bearer <token>` read from `localStorage["risklens_token"]` when present; `withCredentials` session-friendly. No JWT forwarded to Python; only `PortfolioRisk.Api` receives `Authorization`.
- Base URL resolution (centralized, Phase4F):
  ```ts
  USE_FASTAPI_ROLLBACK = truthy(NEXT_PUBLIC_USE_FASTAPI_ROLLBACK ?? NEXT_PUBLIC_API_ROLLBACK ?? NEXT_PUBLIC_FASTAPI_ROLLBACK)
  FASTAPI_BASE_URL = NEXT_PUBLIC_FASTAPI_API_URL ?? NEXT_PUBLIC_FASTAPI_API_BASE_URL ?? NEXT_PUBLIC_API_URL_FASTAPI ?? "http://localhost:8000/api/v1"
  ASPNET_BASE_URL  = NEXT_PUBLIC_API_BASE_URL ?? NEXT_PUBLIC_API_URL ?? "http://localhost:5280/api/v1"
  API_BASE_URL     = USE_FASTAPI_ROLLBACK ? FASTAPI_BASE_URL : ASPNET_BASE_URL
  ```
- `apiClient.setBaseURL()` / `getBaseURL()` retained.
- Retries with bounded exponential backoff (`MAX_RETRY_ATTEMPTS=2`, base 600ms, max 10s) only for retryable (network / timeout / 5xx); 4xx not retried. Non-destructive `GET`/`POST` in services already use `request`.
- **No FastAPI render hardcoding**: `.env.local` now points `NEXT_PUBLIC_API_URL` at ASP.NET Core `http://localhost:5280/api/v1`, adds `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false`, `NEXT_PUBLIC_FASTAPI_API_URL` rollback (commented FastAPI render + local). `.env.local` change is env config, not FastAPI.

### ProblemDetails + correlation
- `ApiClientError` carries `status`, `message`, `detail`, `title`, `errorCode`, `correlationId`, `traceId`, `instance`, `type`, `validationErrors`, `code`. 
- Response interceptor reads RFC7807 `ProblemDetails` `{type,title,status,detail,instance,errorCode,correlationId,traceId,validationErrors}` (ASP.NET Core `ProblemResults.Problem`, `RiskProblemMapping.Problem`, `AuthController.Failure`, `PortfolioController.Map`, `SimulationJobController`, `ExceptionHandlingMiddleware`) + `X-Correlation-ID` response header (`CorrelationIdMiddleware.HeaderName`); FastAPI `detail` string / `detail.msg` legacy; safe message only; raw provider errors are server-sanitized `safeDetail`/`SafeError`. Correlation id propagated to UI error state; `CorrelationIdMiddleware` reads incoming `X-Correlation-ID`. 
- Hooks `useSimulation`, `RiskHistory`, `RiskLimits`, `Portfolio`, `Dashboard`, `Settings`, `Simulation` preserve existing loading / error / empty states; Phase4F adds `simulationState`, `correlationId`, `failureCode`, `safeError`, `cancel`, `simulationId`.

### Contract preservation + adapters
- Existing frontend contracts preserved; no frontend breaking renames. 
- `services/adapters/portfolioAdapter.ts` `adaptHolding`, `adaptPortfolio`, `adaptPortfolioSummary` normalize FastAPI rollback + ASP.NET Core outputs into existing `Portfolio`, `PortfolioSummary`, `Holding`. Backend `PortfolioOut` `value`,`marketValue`,`pnl`,`returnPct`,`createdAt`,`updatedAt`,`holdings`, `HoldingOut` `avgCost`,`assetClass`,`currentPrice`,`marketValue`,`weight`,`gainLoss`,`gainLossPct`; FastAPI `market_value`,`return_pct`,`created_at`,`updated_at`,`value`,`avg_cost`,`asset_class`. No numeric formula changes; missing numeric → `0`; no synthetic prices; no `currentPrice=0` synthetic if unknown - adapter preserves `null→0` only for display `currentPrice`; `marketValue` `0` when no price per backend; no invented values.
- `portfolioApi.list/get/create/update/patch/addHolding/updateHolding/removeHolding/refreshPrices` wrapped with `adaptPortfolio(...)`; `list` `adaptPortfolioSummary(...)`. `update()` metadata-only routes to backend `PATCH`, holding replacement routes to `PUT Replace` with explicit holdings + value; full update + patch both retained. `update()` no longer risks wiping holdings for metadata-only calls (backend `PUT Replace` would empty holdings; routing metadata-only to `PATCH` preserves accepted Phase4A `PATCH`).
- Simulation conversion `toAsyncSimulationRequest` maps frontend `SimulationRequest` snake_case `{tickers,weights,portfolio_value,num_simulations,time_horizon,confidence_level,random_seed}` → backend `SimulationRequest` camelCase `{tickers,weights,portfolioValue,numSimulations,timeHorizon,lookbackDays,confidenceLevel,randomSeed,portfolioId,riskFreeRate,minimumAcceptableReturn}`. Backend `SimulationJobService` rewrites `PortfolioId`. `randomSeed` `null` when unseeded; `randomSeed` integer when seeded. `randomSeed=0` preserved (not conflated with unseeded). 
- Sync `simulationApi.run` retained; sends legacy snake_case which `RiskRequestJson.ParseSimulationRequest` accepts (`tickers`, `weights`, `portfolio_value|portfolioValue`, `num_simulations|numSimulations`, `time_horizon|timeHorizon`, `lookback_days|lookbackDays`, `confidence_level|confidenceLevel`, `random_seed|randomSeed`, `portfolio_id|portfolioId`). Sync output `SimulationResult`. 

## Async Simulation UX

### API
```ts
simulationApi.runAsync(portfolioId, req, idempotencyKey?)  → SimulationJobCreated    // POST /portfolios/{portfolioId}/simulations (202)
simulationApi.getStatus(simulationId)                        → SimulationJobStatusDetail // GET /simulations/{id}/status
simulationApi.getResult(simulationId)                        → SimulationJobResult      // GET /simulations/{id}
simulationApi.run(req)                                       → SimulationResult          // POST /simulation/run (sync retained)
simulationApi.getDefaults()                                  → SimulationDefaults        // GET /simulation/defaults
```
- `SimulationJobStatus` = `queued` | `processing` | `retrying` | `completed` | `failed`. Terminal = `completed`, `failed`. `ACTIVE` = queued/processing/retrying. 
- `SimulationJobCreated` `{simulationId,jobId,portfolioId,status,statusUrl,resultUrl,correlationId,traceId,requestId,idempotencyKey,idempotencyReplay,createdAtUtc,updatedAtUtc}`.
- `SimulationJobStatusDetail` `{simulationId,portfolioId,status,correlationId,traceId,requestId,idempotencyKey,attemptCount,maxAttempts,createdAtUtc,updatedAtUtc,startedAtUtc?,completedAtUtc?,failureCode?,safeError?,statusUrl,resultUrl}`.
- `SimulationJobResult` `{simulationId,portfolioId,status,result?,failureCode?,safeError?,correlationId,traceId,requestId,createdAtUtc,completedAtUtc?,resultUrl}`.
- `Idempotency-Key` optional header; server `SimulationJobService` `NormalizeIdempotencyKey`, `StoredIdempotencyKey`, `FindByIdempotencyKeyAsync`, `FindIdempotencyRecordAsync`, `SimulationJobConflictException`, request-hash replay; `IdempotencyRecord`. 
- `202 Accepted`. 

### `useSimulation` rework
- `runSimulation(params {numSimulations,horizonDays,confidenceLevel,randomSeed?}, positions {symbol,weight,marketValue?}[], portfolioValue?, opts {pollIntervalMs=1000,timeoutMs=120000,idempotencyKey?})`. 
- `SimulationState` `idle|queued|processing|retrying|completed|failed`. `isRunning` true while queued/processing/retrying. `results`, `error`, `safeError`, `failureCode`, `correlationId`, `simulationId`, `reset`, `cancel`. 
- Flow: `runAsync` → set `simulationId`,`correlationId`; initial `queued`; poll `getStatus` every `pollIntervalMs`; `normalizeStatus`; `queued/processing/retrying` keep polling; `completed` → `getResult` → `results = result.result`, `simulationState=completed`, `correlationId`, `return`; `failed` → `safeError ?? failureCode ?? "Simulation failed"`, `failureCode`, `correlationId`, `results=null`. 
- Submit/transport `ApiClientError` → `safeError` + `failureCode` + `correlationId`; `error`. `num_simulations`, etc. server `RiskValidationException` `ProblemDetails` surfaced safe. 
- `cancel` stops polling; backend job may continue (no backend cancel call in Phase4F); `reset`. 
- **Preserved outputs**: `SimulationResult` `PercentileResult` `p5/p10/p25/p50/p75/p90/p95`, `varDollar`,`cvarDollar`,`probabilityOfLoss`,`expectedFinalValue`,`initialValue`,`numSimulations`,`timeHorizon`,`finalValues`,`pathsSample`. Historical/parametric/monte_carlo outputs at transport; monte_carlo legacy historical fallback; seeded + unseeded. 

### Page UX
- Existing `pages/simulation.tsx` + `useSimulationPage` + `SimControlsPanel` + `SimResultsPanel` preserved; `handleRun` eventually `runSimulation`. No removal. `SimulationState` + `correlationId` + `failureCode` + `safeError` available. 

## Risk History + Limits UI

### `riskHistoryApi`
```ts
riskHistoryApi.list(portfolioId, {from,to,method,status,calculationType,page,pageSize,sortBy,sortDirection}) → RiskHistoryPage
riskHistoryApi.get(portfolioId, riskHistoryId) → RiskHistoryItem
```
- Backend `RiskManagementController`. `RiskHistoryItem` mirrors `RiskHistoryResponse`. `RiskHistoryPage {items,page,pageSize,totalCount,totalPages}`. `sortBy=createdAtUtc`, `sortDirection=desc`. method `historical|parametric|monte_carlo`. status `completed`. calculationType `risk_metrics`, `simulation`. 

### `riskLimitsApi`
```ts
riskLimitsApi.list(portfolioId, {enabled,scope,limitType,metric,severity,page,pageSize}) → RiskLimitPage
riskLimitsApi.get(portfolioId, riskLimitId) → RiskLimit
riskLimitsApi.create(portfolioId, CreateRiskLimitRequest) → RiskLimit
riskLimitsApi.update(portfolioId, riskLimitId, UpdateRiskLimitRequest) → RiskLimit
riskLimitsApi.remove(portfolioId, riskLimitId) → void
riskLimitsApi.breaches(portfolioId, {riskLimitId,severity,limitType,from,to,page,pageSize}) → RiskLimitBreachPage
```
- `RiskLimit` mirrors `RiskLimitResponse`. `RiskLimitBreach` mirrors `RiskLimitBreachResponse`. `scope portfolio|organization`. `limitType var|cvar|volatility|concentration|drawdown|exposure|custom`. `comparisonOperator GreaterThan|GreaterThanOrEqual|LessThan|LessThanOrEqual|Equal|NotEqual`. `severity info|warning|critical`. `threshold` `decimal`. `enabled`. `effectiveFromUtc`/`effectiveToUtc`. `description`. `safeMessage`. `failureCode`. `correlationId`,`traceId`,`traceContext`,`traceParent`,`traceState`,`idempotencyKey`. `RiskLimitBreachedEvent`. 
- `CreateRiskLimitRequest`/`UpdateRiskLimitRequest`. 

### `pages/risk-history.tsx`
- Portfolio selector; method + status + calculation type + date range + pagination + `sortBy` + `sortDirection`; list + `View` detail `riskHistoryApi.get`. Loading / error w/ correlation / empty states. Safe rendering (React escaping; no raw provider error; no secrets; no `dangerouslySetInnerHTML`). 

### `pages/risk-limits.tsx`
- Portfolio selector; filters `enabled`, `severity`, `limitType`; `RiskLimit` list + `Breach` list + pagination. CRUD `Create risk limit`, `Edit`, `Delete`. Fields `name`, `scope`, `limitType`, `metric`, `threshold`, `comparisonOperator`, `severity`, `enabled`, `effectiveFromUtc`, `effectiveToUtc`, `description`. 
- Permission `RiskLimitsRead` `risklimits.read` → show list + breaches. `RiskLimitsManage` `risklimits.manage` → show Create/Edit/Delete + mutate. `RiskCalculate`, `SimulationRun`. Backend authoritative. 
- `usePermissions` reads verified `GET /api/v1/auth/me` `MeResponse.permissions`. 
- Nav `AppShell` adds `risk-history`, `risk-limits`. Preserves dashboard, portfolio, simulation, var, stress, settings, `risk/stress`, `risk/var`, `/simulation`, `/portfolio`. 

## Synchronous Compatibility Retirement

- **Retained**: backend sync `POST /api/v1/simulation/run` `SimulationController.Run`. Frontend `simulationApi.run`. Not deleted. `FastAPI POST /simulation/run`. `FastAPI` not removed. 
- **Retained**: all FastAPI routes/services/models/migrations/Redis keys. 
- **Frontend no direct FastAPI**: `apiClient` base URL targets ASP.NET Core; `USE_FASTAPI_ROLLBACK` restores FastAPI; no other hardcoded FastAPI calls. 
- **Feature flag**: `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK` `true/false` (aliases `NEXT_PUBLIC_API_ROLLBACK`, `NEXT_PUBLIC_FASTAPI_ROLLBACK`). `NEXT_PUBLIC_FASTAPI_API_URL` `NEXT_PUBLIC_FASTAPI_API_BASE_URL`. 
- **Retirement scope**: frontend UX `useSimulation` migrates from sync `simulationApi.run` to `runAsync`. Sync `simulationApi.run` kept but uncalled by `useSimulation`. "Retire where safe" = stop using sync path in UX, not delete compatibility API. 

## What Phase 4F does NOT include
No Kafka; no market-data ingestion redesign; no stress testing; no AI recommendations; no Python formula changes; no new risk analytics; no FastAPI removal; no PostgreSQL schema changes; no existing migration changes; no Redis key format changes; no Python gRPC contract changes; no new synchronous risk/simulation endpoints. 

## See also
- `docs/architecture/phase4f-execution-report.md`
- `docs/architecture/phase4f-rollback-runbook.md`
- Phase4A-4E preserved.
