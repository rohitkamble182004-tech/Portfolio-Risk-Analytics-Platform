# Frontend API Dependency Map

Complete inventory of every HTTP API call made by the Next.js frontend (`frontend/`).
Evidence: reading `frontend/services/*`, `frontend/hooks/*`, `frontend/pages/*`, `frontend/components/*`, `frontend/types/*`, `frontend/utils/dataAdapter.ts`; `grep` for `apiClient.`, `portfolioApi.`, `riskApi.`, `simulationApi.`, `fetch(`, `axios`, `httpClient`.
There are **no other HTTP calls** in the app; `MarketTickerBar`, `PerformanceTabContent`, `AllocationTabContent`, `RiskMeter`, `Sparkline`, `MonteCarloCard`, `DashboardStatGrid`, `Stress*`, `Sim*` components render props/local state only. `next.config.js` `rewrites()` (`/api/*`→`NEXT_PUBLIC_API_URL`+`/api/v1/*`) is registered but **not used** by `apiClient`, which prefixes an absolute base URL.

## 0. Transport conventions (all calls)

- **Client:** `frontend/services/apiClient.ts`, singleton axios `httpClient`. Base URL `process.env.NEXT_PUBLIC_API_BASE_URL ?? "https://portfolio-risk-analytics-platform.onrender.com/api/v1"`. **`.env.local` sets `NEXT_PUBLIC_API_URL`, which is not read by `apiClient`.** Timeout 30 s (120 s upload); `Content-Type: application/json`; `Accept: application/json`. `X-Request-ID` (client counter `rl-n`), `X-Client: risklens-web`. `Authorization: Bearer localStorage["risklens_token"]` **if** set; nothing sets it; backend ignores it. `withCredentials=false`. Retry: up to 2 extra attempts, exponential backoff 600 ms→…→10 s + jitter, on network error / timeout / `status>=500`, **including POSTs; no idempotency key**. `PaginatedResponse` type exists but is not used. `ApiClientError{status,message,code,detail}`; message `detail.msg ?? detail ?? message`; FastAPI `detail` arrays are not flattened; backend `{"detail": "..."}`/`{"detail":[...]}`/ProblemDetails `detail`. 4xx are not retried.
- **Case conversion:** backend `CaseConversionMiddleware` recursively converts incoming JSON keys camelCase→snake_case and outgoing snake_case→camelCase. Frontend sends camelCase (holdings) or snake_case (risk/simulation); snake keys are unaffected. Responses are camelCase. Request `query params` would **not** be key-converted (middleware only rewrites JSON bodies); none are sent except `exportCsv`.
- **Auth requirement today:** none. **Target requirement** column lists the permission that Phase 3+ must enforce while keeping request/response shapes compatible.
- All current calls hit `/api/v1` paths.

## 1. Portfolio API (`frontend/services/portfolioApi.ts`, `BASE=/portfolios`)

### P1 `GET /portfolios` — `portfolioApi.list()`
- **Query:** none. **Body:** none. **Auth target:** `portfolio.read`.
- **Response DTO (declared):** `PortfolioSummary[]{id,name,description?,currency,holdingsCount,totalValue,totalCost,totalGainLoss,totalGainLossPct,updatedAt,createdAt}`.
- **Response DTO (actual backend):** `{id,name,value,holdingCount,createdAt,updatedAt,description?,currency,benchmark?}`. **Field mismatch.**
- **Errors:** `ApiClientError`; retry on 5xx/network. Callers rely on `summary.id`,`name`,`description`,`currency`,`createdAt`,`updatedAt`,`value`; `usePortfolioList` always re-fetches `portfolioApi.get(summary.id)`; its failure fallback reads `summary.totalValue`,`totalCost`,`totalGainLoss`,`totalGainLossPct`,`holdingsCount` which are absent.
- **Callers:** `usePortfolioList`; transitively `useDashboardPage`, `usePortfolioPage`, `useRiskMetricsPage`, `useSimulationPage`, `useStressPage`, `AppShell`, `PortfolioListSection`, `DashboardStatGrid`; `usePortfolioList` in `usePortfolio`. Components `PortfolioListSection`, `SimPortfolioSelectorBar`, `StressPortfolioSelectorBar`, `PortfolioSelectorBar` receive data as props.
- **Backward compatibility:** **required.** Recommend additive fields; do not break `value`→`holdingCount`. 

### P2 `GET /portfolios/{portfolioId}` — `portfolioApi.get(id)`
- **Path:** `portfolioId` UUID. **Query:** none. **Body:** none. **Auth target:** `portfolio.read` + org membership + portfolio access.
- **Response DTO (declared `Portfolio`; actual backend `PortfolioOut`):** `id,name,description?,currency,benchmark?,holdings[],value,marketValue,pnl,returnPct,createdAt,updatedAt`. Holdings `{id,ticker,quantity,avgCost,assetClass,currentPrice|null,marketValue|null,weight,gainLoss,gainLossPct}`. Declared `Holding` uses `avg_Cost`,`asset_Class`, required `name`, `currentPrice`, `marketValue`, `gainLoss`, `gainLossPct`, `assetClass...`; **runtime** shape is `avgCost`/`assetClass`. Consumers actually read `h.ticker`,`h.marketValue`,`h.id`,`h.quantity`,`h.avgCost`,`h.assetClass`,`h.currentPrice`,`h.weight`,`h.gainLoss`,`h.gainLossPct`. `dataAdapter.normalizeHolding` reads `holding.avgCost`, `holding.assetClass`. `value` = cost-basis snapshot; `marketValue`; `pnl`; `returnPct`.
- **Errors:** 404 `{"detail":"Portfolio not found"}`; 422 invalid UUID; 500; per-call catch in `usePortfolioList`. 
- **Callers:** `usePortfolio`, `usePortfolioList`, `usePortfolioPage`, `useRiskMetricsPage`, `useSimulationPage`, `useStressPage`; `handleCreatePortfolio` uses returned `id`.
- **Backward compatibility:** **required.**

### P3 `POST /portfolios` — `portfolioApi.create(data)`
- **Body `CreatePortfolioRequest` (frontend):** `name`, `description?`, `currency?`, `benchmark?`, `tags?`. Backend `PortfolioCreate` accepts `name`, `description?`, `currency="USD"`, `benchmark?`; `tags` ignored. No `value`, no `holdings` (created empty).
- **Response DTO (declared `Portfolio`; actual `PortfolioCreateResponse`):** `id,name,description?,currency,benchmark?`. Frontend `handleCreatePortfolio` uses `p.id`; `PortfolioForm` `CreatePortfolioForm` sends `currency` enum, `benchmark="SPY"`. 
- **Errors:** 422 (name 1..128, currency any string, etc.); 500; client retry can create duplicates (no idempotency). **201.**
- **Callers:** `createPortfolio` (`usePortfolioMutations`) ← `handleCreatePortfolio` (`usePortfolioPage`) ← `NewPortfolioPanel` ← `portfolio.tsx` `CreatePortfolioForm`; also `PortfolioForm`.
- **Backward compatibility:** **required**; response can be additive; creation must keep name/description/currency/benchmark semantics.

### P4 `PUT /portfolios/{portfolioId}` — `portfolioApi.update(id, data)`
- **Body (frontend `UpdatePortfolioRequest`):** `name?`, `description?`, `currency?`, `benchmark?`. **Backend `PortfolioIn` requires:** `name`, `holdings[1..50]`, `value`. **Contract mismatch — calls would 422.** Backend PUT replaces holdings + name + value; does **not** update description/currency/benchmark. Frontend `usePortfolioMutations.updatePortfolio` sends only metadata partial. **No in-repo caller currently**, but service contract + hook are public.
- **Response:** `PortfolioOut`. **Errors:** 422/404/500. **Auth target:** `portfolio.write`.
- **Backward compatibility:** **required.** Recommend frontend retarget PUT→PATCH or backend PUT semantics changed only after contract tests; not silently.

### P5 `PATCH /portfolios/{portfolioId}` — `portfolioApi.patch(id, data)`
- **Body `UpdatePortfolioRequest`:** any of `name`,`description`,`currency`,`benchmark`. Backend `PortfolioPatch`; `exclude_unset`. **No in-repo caller currently**; service method exposed.
- **Response:** `PortfolioOut`. **Errors:** 422 (name 1..128)/404/500. **Auth target:** `portfolio.write`.
- **Backward compatibility:** **required.**

### P6 `DELETE /portfolios/{portfolioId}` — `portfolioApi.delete(id)`
- **Response:** 204. **Errors:** 404; 500. Callers `deletePortfolio` ← `useDashboardPage.handleDelete`, `usePortfolioMutations`. `apiClient.delete` returns `undefined`. **Auth target:** `portfolio.delete`. **Backward compatibility:** **required.**

### P7 `GET /portfolios/{portfolioId}/analytics` — *(backend only; no frontend service method)*
- **Response `PortfolioAnalytics`.** No current frontend call. Listed because frontend-compatibility review must preserve it. **Backward compatibility:** retain.

### P8 `POST /portfolios/{portfolioId}/holdings` — `portfolioApi.addHolding(portfolioId, holding)`
- **Body `AddHoldingRequest` (frontend):** `ticker`, `quantity`, `avgCost`, `assetClass`, optional `name`,`sector`,`country`,`exchange`,`isin`,`currency`,`notes`. **Backend `HoldingIn` requires** `ticker`, `quantity`, `avg_cost`, optional `asset_class="equity"`. Middleware maps `avgCost→avg_cost`,`assetClass→asset_class`. **Extra keys ignored.** `ticker` trim+uppercase server-side; backend `ticker` max_length=10; `quantity`/`avg_cost` `float`>0. `assetClass` frontend enum includes `real_estate`; backend free string.
- **Response:** `PortfolioOut`. **Errors:** 404 portfolio; 422; 500; no duplicate check. 
- **Callers:** `addHolding` (`usePortfolioMutations`) ← `handleAddHolding` (`usePortfolioPage`) ← `AddHoldingPanel`/`AddHoldingForm`. `AddHoldingForm` sends `ticker`,`quantity`,`avgCost`,`assetClass`. 
- **Auth target:** `portfolio.write`. **Backward compatibility:** **required.**

### P9 `PATCH /portfolios/{portfolioId}/holdings/{holdingId}` — `portfolioApi.updateHolding(...)`
- **Body `HoldingUpdateRequest`:** `quantity?`>0, `avgCost?`>0, `assetClass?`. Middleware `avgCost→avg_cost`. Backend `HoldingPatch`. Cannot change ticker. 
- **Response:** `PortfolioOut`. **Errors:** 404 portfolio-or-holding; 422; 500. **No in-repo caller**; `usePortfolioMutations` does not expose `updateHolding`. **Auth target:** `portfolio.write`. **Backward compatibility:** **required** (service method).

### P10 `DELETE /portfolios/{portfolioId}/holdings/{holdingId}` — `portfolioApi.removeHolding(...)`
- **Response:** `PortfolioOut`. **Errors:** 404 portfolio; holding-missing returns `PortfolioOut` not 404; 500. **Callers:** `removeHolding` ← `handleRemoveHolding`. **Auth target:** `portfolio.write`. **Backward compatibility:** **required.**

### P11 `POST /portfolios/{portfolioId}/refresh` — `portfolioApi.refreshPrices(portfolioId)`
- **Called from UI:** `usePortfolioPage.handleRefreshPrices` ← `portfolio.tsx` "Refresh Prices". **Backend route does not exist** → 404 (or 500); mutation error shown. **Response (declared):** `Portfolio`. **No query/body.** **Auth target:** `portfolio.write`. **Backward compatibility:** **required** (UI button); implement compatible endpoint or retarget.
- *(Also `GET /portfolios/{portfolioId}/export` CSV `exportCsv`, Accept `text/csv`, response Blob; backend route absent; **no in-repo caller**; `CaseConversionMiddleware` would pass non-JSON through. **Backward compatibility:** "whether endpoint must retain" — not currently relied on; preserve if consumers exist externally.)*

## 2. Risk API (`frontend/services/riskApi.ts`)

### R1 `POST /risk/metrics` — `riskApi.getMetrics(params)`
- **Request (sent):** `tickers`, `weights`, `lookback_days`, `confidence_level`, `time_horizon`, `method`, `portfolio_value`. 
  - Frontend `riskApi` filters `weights` to positive finite; renormalizes; filters `tickers` keeping index-alignment **bug** (filters `tickers` independently of `weights`); slices `weights.slice(0, validTickers.length)`. `tickers` trim+uppercase. `method?: "historical"|"parametric"` (backend also `monte_carlo`). `lookback_days=252`, `confidence_level=0.95`, `time_horizon=1`, `portfolio_value=100000`, `method="historical"` defaults. `portfolioId` accepted by callers but **not sent**.
  - Backend `RiskRequest`: `tickers[1..50]`, `weights[1..50]`, `portfolio_value>0`, `confidence_level∈[0.90,1.0)`, `time_horizon∈[1,252]`, `lookback_days∈[30,1260]`, `method`.
- **Response `RiskMetrics`:** `var{varPct,varDollar,confidenceLevel,timeHorizon,method}`, `cvar{cvarPct,cvarDollar,confidenceLevel,timeHorizon}`, `sharpeRatio|null`, `sortinoRatio|null`, `maxDrawdown|null`, `annualizedReturn|null`, `annualizedVolatility|null`, `correlationMatrix|null`, `tickers`; `beta|null`. Required VaR/CVaR numeric on backend; optional sanitized to `null`. Sanitized `0.0` for required.
- **Errors:** client-side `No tickers provided`, `No valid weights provided`, `No valid tickers with positive weights`. Backend 422 `tickers and weights must have the same length`, `ValueError`, FastAPI validation, 500 (with `Risk computation failed: <exc>` detail); `ApiClientError`. `useRiskMetrics` maps `detail.includes("No valid weights")`, `status===422`. 
- **Callers:** `useRiskMetrics`; `useDashboardPage` (loops portfolios; `method="historical"`); `usePortfolioPage`; `useRiskMetricsPage`; `RiskTabContent`, `VarResultsPanel`, `PortfolioStatGrid`, `DashboardStatGrid` receive props.
- **Request shaping in `useRiskMetrics`:** `symbol`→`ticker`, `marketValue`, aggregation; `weights=marketValue/totalValue`. `useRiskMetricsPage` hardcodes `lookback_days=252,confidence_level=0.95,time_horizon=1,method="historical"` **regardless of page `method`,`confidence`,`horizon` selections.** `useRiskMetrics` itself hardcodes the same. 
- **Auth target:** `risk.calculate` + `portfolio.read`. **Backward compatibility:** **required.**

### R2 `GET /risk/methods` — `riskApi.getMethods()`
- **Response:** `{methods:{id,description}[]}`; ids `historical`,`parametric`,`monte_carlo`. `monte_carlo` id is advertised but backend computes historical. `useRiskMetricsPage.methods`. **Errors:** swallowed (`.catch(()=>{})`). **Auth target:** `risk.calculate`. **Backward compatibility:** **required.**

## 3. Simulation API (`frontend/services/simulationApi.ts`)

### S1 `POST /simulation/run` — `simulationApi.run(req)`
- **Request `SimulationRequest` (sent):** `tickers`, `weights`, `portfolio_value`, `num_simulations`, `time_horizon`, `confidence_level`, `random_seed?`. `useSimulation` sends `portfolio_value`, no `lookback_days`, no `random_seed`; `num_simulations`, `time_horizon`, `confidence_level` from page. **Weights are re-normalized server-side over returned tickers.** Backend `SimulationRequest`: `num_simulations∈[100,100000]`, `time_horizon∈[1,1260]`, `lookback_days=252`, `confidence_level∈[0.90,1.0)`, `portfolio_value>0`. `num_simulations > max_simulations(100000)` → 422. 
- **Response `SimulationResult`:** `numSimulations`,`timeHorizon`,`initialValue`,`finalValues{p5,p10,p25,p50,p75,p90,p95}`,`varDollar`,`cvarDollar`,`probabilityOfLoss`,`expectedFinalValue`,`pathsSample:number[][]|null`. Sanitized non-finite→`0`. `pathsSample` 50 downsampled rounded paths.
- **Errors:** 422 lengths/limits; `ValueError`; 500 `Simulation failed: <exc>`. Frontend `AbortController` in `useSimulation` **created but not passed to `simulationApi.run`; abort does not cancel server work**; `simulationApi.run` type has no signal; `AbortError` branch unreachable. 
- **Callers:** `simulationApi.run` ← `useSimulation.runSimulation` ← `useSimulationPage.handleRun`; `PathsFanChart`, `SimResultsPanel`, `DistributionChart`, `ChartTooltip`, `SimStat` render. 
- **Auth target:** `simulation.run`. **Backward compatibility:** **required.**

### S2 `GET /simulation/defaults` — `simulationApi.getDefaults()`
- **Actual response keys:** `numSimulations`,`maxSimulations`,`timeHorizon`,`confidenceLevel`. **Frontend `SimulationDefaults` type + readers use snake_case** `num_simulations`,`max_simulations`,`time_horizon`,`confidence_level`. **Contract mismatch**; callers fall back to 5000/100000/252/0.95. Server `time_horizon=1`. **Callers:** `useSimulationPage`, `useSettingsPage`. **Errors:** swallowed→fallback. **Auth target:** `simulation.run`. **Backward compatibility:** **required**; respond additively with snake_case keys or adapt frontend type.

## 4. `apiClient` capabilities not used by any current call
`put`,`patch`,`delete`,`upload`,`setBaseURL`,`getInstance`,`getBaseURL`. `upload` multipart. No `AbortSignal`, no per-request timeout override except `upload`, no `Idempotency-Key`, no `ETag`, no `If-Match`, no pagination/sorting/filtering params, no query serialization customization. 

## 5. Pages / components calling APIs (call graph)

| Page | Hooks / calls |
|---|---|
| `pages/index.tsx` Dashboard | `useDashboardPage`→`usePortfolioList`,`usePortfolioMutations`, `riskApi.getMetrics` (per portfolio); `handleDelete`→`portfolioApi.delete`. `MarketTickerBar` static. |
| `pages/portfolio.tsx` | `usePortfolioPage`→`usePortfolio`,`usePortfolioMutations`,`useRiskMetrics`; `portfolioApi` indirect. `handleCreatePortfolio`,`handleAddHolding`,`handleRemoveHolding`,`handleRefreshPrices`,`deletePortfolio`. `NewPortfolioPanel`,`AddHoldingPanel`. |
| `pages/risk/var.tsx` | `useRiskMetricsPage`→`usePortfolio(List)`,`useRiskMetrics`,`riskApi.getMethods`. Method/confidence/horizon controls **do not affect requests** (hardcoded in `useRiskMetrics`). |
| `pages/risk/stress.tsx` | `useStressPage`→`usePortfolio(List)`. **No API calls; local random scenario results.** |
| `pages/simulation.tsx` | `useSimulationPage`→`usePortfolio(List)`,`useSimulation`,`simulationApi.getDefaults`. |
| `pages/settings.tsx` | `useSettingsPage`→`simulationApi.getDefaults`. Local-only settings otherwise. |

## 6. Request/response type inventory (frontend `types/`)

- `portfolio.ts`: `AssetClass`, `Currency`, `Holding`, `Portfolio`, `PortfolioSummary`, `CreatePortfolioRequest`, `AddHoldingRequest`, `SectorAllocation`, `AssetClassAllocation`, `CountryAllocation`. Several fields aspirational (`name`,`sector`,`country`,`exchange`,`isin`,`notes`,`priceUpdatedAt`,`owner`,`tags`,`benchmarkTicker` in stale tests). Backend accepts only a subset; response `Holding` type doesn't match runtime.
- `risk.ts`: `RiskRequest`, `VaRResult`, `CVaRResult`, `RiskMetrics`, `RiskBreakdown` (no backend), plus stale test references `RiskCalculationParams`, `RiskBreakdownResponse`, `MonteCarloParams`. `RiskRequest.method` excludes `monte_carlo`.
- `simulation.ts`: `SimulationRequest`, `SimulationResult`, `SimulationDefaults`, `PercentileResult`; `SimulationDefaults` snake_case; `SimulationRequest` snake_case request; stale `SimulationResults`. Backend actual `SimulationResult` camelCase.

## 7. Backward-compatibility verdict per call

| Call | Must retain backward compatibility? |
|---|---|
| GET/POST/PUT/PATCH/DELETE `/portfolios[/{id}]` | Yes |
| PATCH/DELETE `/portfolios/{id}` holdings; POST holdings | Yes |
| GET `/portfolios` `/portfolios/{id}` shapes | Yes (additive only; keep `value`,`marketValue`,`pnl`,`returnPct`,`holdingCount`,`holdings[].avgCost/assetClass/...`) |
| GET `/portfolios/{id}/analytics` | Yes (not currently called) |
| POST `/portfolios/{id}/refresh` | Yes (currently called; currently broken) |
| GET `/portfolios/{id}/export` | Preserve if external consumers; not in repo |
| POST `/risk/metrics`, GET `/risk/methods` | Yes |
| POST `/simulation/run`, GET `/simulation/defaults` | Yes (additive; alias snake_case keys; fix type) |
| `GET /health` | Yes; add `/health/live`,`/health/ready` |
