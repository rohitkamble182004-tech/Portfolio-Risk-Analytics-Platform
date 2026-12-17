# Frontend Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in `frontend/` (excluding `node_modules/`, `.next/`) or from commands recorded in this session.

## 1. Page Inventory (actual behavior & wiring)

| Page | Behavior | Data/hooks/services |
|---|---|---|
| `pages/_app.tsx` | Minimal Next App wrapper; imports `../styles/globals.css`; sets Head title/favicon only. No auth provider, no route guard, no global error boundary. | — |
| `pages/index.tsx` (Dashboard) | Renders stats, market ticker, portfolio list, refresh/new-portfolio/delete actions. | `useDashboardPage` → `usePortfolioList`, `usePortfolioMutations`, dynamic `import("../services/riskApi")` per portfolio to aggregate VaR/Sharpe. |
| `pages/login.tsx` | Local sign-in form; redirects to `/` if already authenticated. | `authApi.login`, `authApi.storeToken`, `authApi.isAuthenticated`; catches `ApiClientError`. |
| `pages/register.tsx` | Registration status check; owner/invite/closed modes; retry on status-load failure. | `authApi.registrationStatus/register/storeToken`; uses `RegistrationStatus`/`RegisterRequest`. |
| `pages/portfolio.tsx` | New-portfolio form or portfolio detail with tabs (holdings/risk/allocation/performance), add holding, remove holding, refresh prices, simulate link. | `usePortfolioPage` → `usePortfolio`, `usePortfolioMutations`, `useRiskMetrics` (for selected portfolio holdings). |
| `pages/risk/var.tsx` | Portfolio selector + VaR controls/results. | `useRiskMetricsPage` → `usePortfolioList`, `usePortfolio`, `useRiskMetrics`, `riskApi.getMethods()`. |
| `pages/risk/stress.tsx` | Portfolio selector + scenario selection/run/results. | `useStressPage` → `usePortfolioList`, `usePortfolio`; **no API calls** (local computation). |
| `pages/risk-history.tsx` | Portfolio/filter-driven history table + detail JSON view. | `usePortfolioList`, `riskHistoryApi.list/get`, `ApiClientError` correlation display. |
| `pages/risk-limits.tsx` | Limits CRUD + breaches tables + permission gating. | `usePortfolioList`, `usePermissions` (`/auth/me`), `riskLimitsApi.list/breaches/create/update/remove`; shows correlation IDs on errors. |
| `pages/simulation.tsx` | Portfolio selector, sim controls, run/reset/results. | `useSimulationPage` → `usePortfolioList`, `usePortfolio`, `useSimulation`, `simulationApi.getDefaults`. |
| `pages/settings.tsx` | Local preference controls + system info from simulation defaults. | `useSettingsPage` → `simulationApi.getDefaults`; Save/Reset buttons are UI-only (no persistence handler). |

## 2. Component / Hook Inventory (major)

### Layout
- `AppShell`: header + sidebar + main slot. Sidebar links: `/`, `/portfolio`, `/simulation`, `/risk/var`, `/risk/stress`, `/settings`. Uses `usePortfolioList()` for portfolio count badge. No auth/user menu/sign-out.

### Dashboard
- `DashboardStatGrid`, `MarketTickerBar` (static ticker items), `PortfolioListSection`, `PortfolioCard`, `RiskMeter`, `Sparkline`, `StatCard`.

### Portfolio
- `PortfolioForm`, `NewPortfolioPanel`, `AddHoldingPanel`, `HoldingsTable`, `PortfolioStatGrid`, `PortfolioTabBar`.
- Tab contents: `Holdings`, `Risk`, `Allocation`, `Performance` (placeholder "coming soon").
- Charts/cards: `AllocationDonut`, `SectorExposureChart`, `RiskAllocationGauge`, `MonteCarloCard`, `MetricRow`.

### Risk VaR
- `PortfolioSelectorBar`, `VarControlsPanel`, `VarResultsPanel`, `MethodSelector`, `RiskMetricCard`.

### Risk stress
- `StressPortfolioSelectorBar`, `StressScenarioPanel`, `StressResultsColumn`, `StressResult`, `ScenarioCard`.

### Simulation
- `SimPortfolioSelectorBar`, `SimControlsPanel`, `SimResultsPanel`, `PathsFanChart`, `ChartTooltip`, `SimStat`.

### Settings
- `SimulationDefaultsSection`, `RiskAnalysisSection`, `DisplaySection`, `SystemInfoSection`, `SettingsLoading`, `SettingRow`.

### Hooks
- `useApi` (generic), `usePortfolioList/usePortfolio/usePortfolioMutations`, `useDashboardPage`, `usePortfolioPage`, `useRiskMetrics`, `useRiskMetricsPage`, `useSimulation`, `useSimulationPage`, `useStressPage`, `usePermissions`, `useSettingsPage`.

## 3. Auth / Session Handling

- **Login/register API:** `services/authApi.ts` calls `POST /auth/login`, `POST /auth/register`, `GET /auth/registration-status` via `apiClient`. Stores token with `localStorage.setItem("risklens_token", token)`; reads/clears same key; `isAuthenticated()` = token presence (`login.tsx` uses it for redirect).
- **Token injection:** `services/apiClient.ts` request interceptor adds `Authorization: Bearer <token>` when `window` exists and `localStorage.getItem("risklens_token")` is present. Also adds `X-Request-ID` (`rl-n` counter) and `X-Client: risklens-web`. No CSRF header/cookie handling; `withCredentials: false`.
- **Refresh/cookie/CSRF:** none implemented. No refresh token flow, no 401 interceptor/redirect, no logout endpoint call, no cookie/session revalidation.
- **Permission-driven UI:** `hooks/usePermissions.ts` fetches `GET /auth/me` on mount, stores `permissions[]`; `has(permission)`. Used by `pages/risk-limits.tsx` for `risklimits.read` / `risklimits.manage` (gates view and CRUD actions; backend noted as authoritative). No other page uses `usePermissions`.
- **Route guards:** none global. Only `login.tsx:19-23` redirects authenticated users away. Protected pages do not check auth; unauthenticated API failures surface as component errors.
- **Defect: `TOKEN_STORAGE_KEY` missing export** — `services/authApi.ts:4` imports `TOKEN_STORAGE_KEY` from `./apiClient` but `services/apiClient.ts` does **not export** `TOKEN_STORAGE_KEY` (only exports `ApiClientError`, `ApiError`, `PaginatedResponse`, `apiClient`, default). Confirmed by grep. This is a real build/type risk and explains test quarantine drift.

## 4. Feature Coverage vs Backend

### Consumed by frontend (actual API calls)
- Portfolio: `GET /portfolios`, `GET /portfolios/{id}`, `POST /portfolios`, `PUT /portfolios/{id}`, `PATCH /portfolios/{id}`, `DELETE /portfolios/{id}`, `POST /portfolios/{id}/holdings`, `PATCH /portfolios/{id}/holdings/{holdingId}`, `DELETE /portfolios/{id}/holdings/{holdingId}`, `POST /portfolios/{id}/refresh`, `GET /portfolios/{id}/export` blob.
- Risk: `POST /risk/metrics`, `GET /risk/methods`.
- Simulation: `POST /simulation/run`, `GET /simulation/defaults`.
- Risk history: `GET /portfolios/{portfolioId}/risk-history`, `GET /portfolios/{portfolioId}/risk-history/{riskHistoryId}`.
- Risk limits: `GET/POST/PUT/DELETE /portfolios/{portfolioId}/risk-limits[...]`, `GET /portfolios/{portfolioId}/risk-limit-breaches`.
- Auth/identity: `POST /auth/login`, `POST /auth/register`, `GET /auth/registration-status`, `GET /auth/me`.

### Hardcoded parameters / behavior (no backend wire)
- `useRiskMetrics.ts` hardcodes `lookback_days: 252, confidence_level: 0.95, time_horizon: 1, method: "historical"`, `portfolio_value: totalValue` (lines ~108-117). Debounced fetch 500ms.
- `useRiskMetricsPage.ts` exposes `method/confidence/horizon` state + controls but `handleRunAnalysis()` calls `refresh()` only; never passes selected params; `useRiskMetrics` ignores them. `getMethods()` fetched but method selection not wired into calculation.
- `useDashboardPage.ts` hardcodes risk aggregation params (`lookback_days 252, confidence_level 0.95, time_horizon 1, method historical`).
- `useSimulationPage.ts` defaults/fallbacks 5000/252/0.95; sends user-selected values. `useStressPage.ts` uses hardcoded local scenarios and random `impactPct` (`0.7 + Math.random()*0.6`), not backend stress API.
- `apiClient.ts` base URL fallback hardcoded to Render URL (`https://portfolio-risk-analytics-platform.onrender.com/api/v1`) and commented localhost; timeout 30s; retry max 2, 5xx/network/timeout only.

### Legacy / shim / contract adapter
- `utils/dataAdapter.ts` normalizes backend-ish portfolio/holding shapes (handles `avg_Cost`/`avgCost`, `asset_class`/`assetClass`, `marketValue/pnl/returnPct/value` etc.).
- `services/adapters/portfolioAdapter.ts` also normalizes portfolio/holding/summary (different mapping rules, incl. ASP.NET vs FastAPI field names). **Not imported by any page/hook/service** (only defined); dead/legacy parallel adapter.
- `hooks/usePortfolio.ts` uses `utils/dataAdapter` (`normalizePortfolio`, `normalizePortfolioList`, `safeNumber/String`, `logRawResponse`) not `services/adapters/portfolioAdapter.ts`. It also refetches full portfolio for every summary on list (`N+1`).
- `docs/architecture/frontend-api-dependency-map.md` describes FastAPI-era contracts while current code includes ASP.NET-oriented auth/risk-history/limits endpoints — partial drift noted.

### UI promising / mismatch vs backend (evidence-based)
- "Refresh Prices" button calls `POST /portfolios/{id}/refresh` (`usePortfolioMutations.refreshPrices` → `portfolioApi.refreshPrices`); UI assumes route exists; cannot confirm backend contract definitively but route is a deliberate 501 stub (see BACKEND_AUDIT.md TD-08).
- Settings "Save Settings"/"Reset to Defaults" buttons have no handlers (`pages/settings.tsx`).
- Portfolio "Performance" tab is placeholder ("coming soon") per component naming/usage; no backend perf endpoint consumed.
- Stress tests page is fully local/random simulation, not backend stress-test execution.
- VaR method/confidence/horizon controls are visible but not applied to risk requests (hardcoded in hook).
- `usePortfolioList` fallback maps `summary.totalValue/totalCost/.../holdingsCount` but `PortfolioSummary` type and dependency map indicate backend summary shape mismatch (`value/holdingCount`); adapter normalizes different names than `PortfolioSummary` type.

### Backend features without obvious UI
- `portfolioApi.update/patch/updateHolding/exportCsv` exist in service layer but no UI callers found.
- `simulationApi`/types support `random_seed`; UI does not expose seed.
- Risk history page exists but not linked in `AppShell`/`BottomTabBar` navigation (only routable directly). Risk limits page similarly not linked.
- Auth registration/login pages exist but no sign-out/user identity display; no "invite/admin" management UI beyond registration token entry.

## 5. Test Setup and Status

- **Runner/config:** Jest + `ts-jest`, `testEnvironment: jsdom`, setup `jest.setup.ts` (`@testing-library/jest-dom`, `next/router` mock, `window.matchMedia` mock, `ResizeObserver` mock) (`jest.config.ts`).
- **Scripts (`package.json`):** `test` = `jest --passWithNoTests`; `test:watch`; `test:coverage`; also `lint`, `type-check`.
- **Path/module mapping:** aliases `@/`, `@components/`, `@hooks/`, `@services/`, `@types/`, `@styles/`; CSS mocked to `__mocks__/styleMock.ts`.
- **Coverage:** collects from `components/**/*.{ts,tsx}`, `hooks/**/*.{ts,tsx}`, `services/**/*.{ts,tsx}`; thresholds global 60/70/70/70.
- **Test files (20+):** service tests (`apiClient`, `portfolioApi`, `riskAndSimulationApi`), hook tests (`useApi`, `usePortfolio`, `useSimulation`), page/component tests (login/register/layout/portfolio/risk/simulation/debug), `phase4f/Phase4f.test.tsx`, and `__tests__/QUARANTINE.md`.
- **Status from `__tests__/QUARANTINE.md`:** 15 pre-existing broken suites (41 failed/37 passed across 78 tests) outside quarantine; quarantined run passes (`2 suites / 22 tests`) and Phase4F passes (12 tests). I did not execute tests (read-only/no-run requested).
- **Notable drift (evidence):** `services/apiClient.test.ts` imports non-existent named exports (`get/post/put/patch/del`) and expects `errors` field not in `ApiClientError`. `services/portfolioApi.test.ts` expects old API names/shapes (`getById`, `del`, `refresh-prices`, allocation/performance endpoints, etc.). `hooks/usePortfolio.test.ts` expects `getById/clearError/isError` not present. `hooks/useSimulation.test.ts` expects old async job API while hook uses sync `simulationApi.run`. `phase4f/Phase4f.test.tsx` expects API/client behaviors not present in current `apiClient` (e.g., `TOKEN_STORAGE_KEY`, correlation/trace/problem-details fields, `NEXT_PUBLIC_API_URL` precedence, `simulationApi.runAsync/getStatus/getResult`, `useSimulation` async state) — indicates stale/aspirational test relative to current code.

## 6. Defects (Frontend)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **FD-01** | `services/authApi.ts:4` imports `TOKEN_STORAGE_KEY` from `./apiClient` | Imported symbol is absent; `apiClient.ts` does not export it | Refactor left key constant as literal and never added export | Auth module may not compile/deploy; login/register/session restore broken | Export `TOKEN_STORAGE_KEY` from `apiClient.ts` and use it in both interceptor and `authApi` (or invert dependency) | `frontend/services/apiClient.ts`, `frontend/services/authApi.ts` | none | low behavior risk; must keep key value `risklens_token` for existing sessions | add/fix unit test for token storage/injection | **P0** |
| **FD-02** | only `login.tsx:19-23` redirects if already authenticated; `_app.tsx` has no guard | unauthenticated users can open protected pages and trigger failing API calls; expired/invalid token yields errors but no redirect/clear-token flow | auth wiring added for login/register but no centralized guard/interceptor | confusing UX; potential partial data exposure of UI shells; failed workflows after session expiry | add auth guard (HOC/wrapper or per-page) + 401 handler to clear token and redirect to `/login` (with safe loop avoidance) | `frontend/pages/_app.tsx` (or guard component), `frontend/services/apiClient.ts`, possibly `frontend/services/authApi.ts`, pages/layout | backend 401 semantics/cookie model | redirect loops / breaking public register-login flow | add component/integration tests for unauthenticated redirect and 401 handling | **P0** |
| **FD-03** | `useRiskMetricsPage.ts` stores `method/confidence/horizon` (lines 14-16); `handleRunAnalysis` calls `refresh()` only (57-59) | UI suggests configurable analysis but request parameters never change | state lifted in page but not threaded into hook/API request | misleading risk results; user cannot evaluate selected method/confidence/horizon | extend `useRiskMetrics` to accept risk params and include them in fetch key/request; pass from `useRiskMetricsPage`; validate `method` against `/risk/methods` | `frontend/hooks/useRiskMetrics.ts`, `frontend/hooks/useRiskMetricsPage.ts`, maybe `frontend/hooks/useDashboardPage.ts` | backend support for method/confidence/horizon values (already in API contract) | changed numbers; cache/fetch-key bugs | update/add hook tests for parameterized requests | **P1** |
| **FD-04** | real service is `frontend/services/simulationApi.ts` (imports `./apiClient`); duplicate `frontend/api/simulationApi.ts` imports `"../services/apiClient"` | two sources of truth; the `frontend/api/*` copy can drift and is stale/misleading | leftover file from earlier structure | maintenance drift; wrong import could reintroduce stale behavior | remove `frontend/api/simulationApi.ts` or replace with re-export; keep one canonical module | `frontend/api/simulationApi.ts`, any imports (none found) | none | low if unused | type-check/build test | **P1** |
| **FD-05** | `utils/dataAdapter.ts` used by `usePortfolio.ts`; `services/adapters/portfolioAdapter.ts` defines `adaptHolding/adaptPortfolio/adaptPortfolioSummary` but is unused | two normalization schemes for similar DTOs; conflicting field assumptions (e.g. totalCost/value fallback rules) | phased migration left old adapter behind | future fixes may be applied to wrong adapter; subtle data-display bugs | consolidate on one adapter with tests; delete or wire the unused one | `frontend/services/adapters/portfolioAdapter.ts`, `frontend/utils/dataAdapter.ts`, `frontend/hooks/usePortfolio.ts` | backend response shape confirmation | data mapping regressions | add unit tests for adapter mappings | **P1** |
| **FD-06** | `usePortfolioList` fetches summaries then `Promise.all` fetches `portfolioApi.get(summary.id)` for every portfolio (`hooks/usePortfolio.ts:35-74`) | extra load/latency; per-item failure logs warn and builds fallback from summary fields which may not match actual summary DTO | summary endpoint lacked needed fields historically | slow dashboard; noisy console; possible incorrect totals when detail fetch fails | align summary DTO consumption with backend contract (or use adapter) and avoid N+1 when summary is sufficient; handle partial failures explicitly | `frontend/hooks/usePortfolio.ts`, `frontend/types/portfolio.ts`, `frontend/utils/dataAdapter.ts` | backend portfolio summary fields | dashboard metric changes | hook tests with summary/detail responses | **P1** |
| **FD-07** | `apiClient.ts` `request()` retries on network/timeout/5xx for any method including POST mutations | duplicate create/add-holding/simulation submissions possible on transient 5xx/timeouts | generic retry wrapper | duplicate portfolios/holdings or repeated compute jobs | restrict retry to idempotent methods by default or require idempotency key for unsafe methods | `frontend/services/apiClient.ts` | backend idempotency support (risk-limits API already has idempotency concepts; client not sending key) | reduced resilience for POST reads; needs careful policy | apiClient unit tests | **P1** |
| **FD-08** | `useDashboardPage.ts` loops portfolios sequentially (`for...of`), catches per-portfolio errors with `console.warn`, sets aggregated metrics from successful subset only | slow with many portfolios; partial failures produce misleading aggregate with no UI warning | simple client-side aggregation | incorrect/misleading AUM risk signals | parallelize with bounded concurrency, track partial-failure state, or move aggregation to backend endpoint | `frontend/hooks/useDashboardPage.ts`, dashboard components | backend aggregate endpoint (if chosen) | load spikes | hook tests for partial failure behavior | **P1** |
| **FD-09** | `useStressPage.ts` defines static `STRESS_SCENARIOS` and computes `lossAmount/lossPct` locally with `Math.random()` for holdings impact; no service call | results are non-deterministic and not derived from backend stress engine | UI prototype logic left in production hook | users may treat stress results as real analytics | label as demo or integrate real stress endpoint; remove randomness for deterministic placeholder | `frontend/hooks/useStressPage.ts`, `frontend/pages/risk/stress.tsx`, stress components | backend stress API availability | changing displayed results | hook/component tests | **P1** |
| **FD-10** | `pages/settings.tsx` renders Save/Reset buttons with no `onClick` handlers; `useSettingsPage` loads defaults from `/simulation/defaults` only; method/confidence/sims/horizon state is local and not persisted or used by simulation/risk pages | user changes are not saved/applied globally | incomplete feature | misleading settings UX | persist settings (localStorage/API) and wire consumers, or mark read-only | `frontend/pages/settings.tsx`, `frontend/hooks/useSettingsPage.ts`, simulation/risk hooks | product decision | behavior changes across pages | UI test for persistence | **P1** |
| **FD-11** | `apiClient` lacks `TOKEN_STORAGE_KEY` export and RFC7807/correlation fields expected by `phase4f` tests; tests expect old service method names (`getById`, `del`, `refresh-prices`, etc.) | test suite gives noisy failures (per `__tests__/QUARANTINE.md`) and masks real regressions; docs are not reliable for current contract | migration incomplete across code/tests/docs | reduced confidence; slower safe changes | reconcile canonical contract, update tests/quarantine to reflect real supported surface, update dependency map | `frontend/services/*`, `frontend/__tests__/*`, `docs/architecture/frontend-api-dependency-map.md` | backend contract decision | test churn | align Phase4F/quarantined suites with agreed contract | **P1** |
| **FD-12** | AppShell/BottomTabBar only link dashboard/portfolio/simulation/risk(var/stress)/settings; no links to `/risk-history` or `/risk-limits`, no logout action despite token auth | delivered pages are undiscoverable; users cannot clear session from UI | navigation not updated | feature invisibility; auth hygiene issue on shared devices | add nav entries/permissions-aware links and a sign-out control calling `authApi.clearToken()` + redirect | `frontend/components/Layout/AppShell.tsx`, `frontend/constants/navigation.tsx`, `frontend/services/authApi.ts` | permission model for nav visibility | minor UX/layout | layout/nav render tests | **P2** |
| **FD-13** | `apiClient.ts` `request()` retries on network/timeout/5xx for any method (`request` used by get/post/put/patch/delete/upload) with no idempotency key | same as FD-07 (duplicate in defects) | same as FD-07 | same as FD-07 | same as FD-07 | same as FD-07 | same as FD-07 | same as FD-07 | **P1** (duplicate entry — keep for emphasis) |

**Priority summary**

| Priority | IDs | Meaning |
|---|---|---|
| **P0** | FD-01, FD-02 | Must fix before production deployment; compile/runtime break or auth bypass. |
| **P1** | FD-03 through FD-11 | Fix in early milestones with explicit gates. |
| **P2** | FD-12 | Documentation/hygiene; fix without code risk. |

## 7. Build / Test Evidence (read-only, no execution)

```
# Quarantine report (from __tests__/QUARANTINE.md)
15 pre-existing broken suites (41 failed / 37 passed across 78 tests) outside quarantine.
Quarantined run passes (2 suites / 22 tests).
Phase4F passes (12 tests).

# Notable test drift (code evidence, not execution)
services/apiClient.test.ts imports non-existent named exports (get/post/put/patch/del)
services/portfolioApi.test.ts expects old API names/shapes (getById, del, refresh-prices, etc.)
hooks/usePortfolio.test.ts expects getById/clearError/isError not present
hooks/useSimulation.test.ts expects old async job API while hook uses sync simulationApi.run
phase4f/Phase4f.test.tsx expects API/client behaviors not present in current apiClient
```