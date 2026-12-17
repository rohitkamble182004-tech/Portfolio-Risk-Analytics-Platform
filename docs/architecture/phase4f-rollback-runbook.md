# Phase 4F Rollback Runbook

## Purpose
Restore frontend + API calls to FastAPI during the Phase 4F rollback window, without removing FastAPI, changing analytics, changing schemas, changing Redis keys, or touching Phase 4A-4E artifacts. FastAPI remains operational throughout.

## Preconditions
- Phase 4E accepted; Phase 4F only.
- FastAPI service running (`backend`, `uvicorn` / container `portfolio-risk-api` FastAPI? FastAPI service on `localhost:8000`, container name per environment). `backend` health `/docs`, `/health`, etc.
- ASP.NET Core API may remain running. PostgreSQL + Redis unaffected. No schema migration required. No `git revert` required for rollback if env-only.

## Quick rollback - env only (no code change)
Frontend reads `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`. 

```bash
# stop frontend; restart with:
NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true
NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1   # FastAPI base (or render URL)
# legacy alias NEXT_PUBLIC_API_ROLLBACK=true
npm run build
npm run start    # or npm run dev
```
- `apiClient.resolveBaseUrl()` returns `FASTAPI_BASE_URL`. 
- `NEXT_PUBLIC_API_URL` legacy falls back to `http://localhost:8000/api/v1` when rollback on. 
- FastAPI render `https://portfolio-risk-analytics-platform.onrender.com/api/v1` can be set in `NEXT_PUBLIC_FASTAPI_API_URL`. 

### Verification
```bash
# FastAPI baseline (must remain green)
cd backend && venv/Scripts/python -m pytest app/tests -q     # 184 passed, 9 warnings
cd python-risk-engine && ..\backend\venv\Scripts\python.exe -m pytest tests -v   # 70 passed
# frontend build with rollback flag
cd frontend && NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true NEXT_PUBLIC_FASTAPI_API_URL=http://localhost:8000/api/v1 npm run build
# frontend test: apiClient base URL test `rewrites to FastAPI when rollback flag is on`
```
- FastAPI `GET /api/v1/simulation/defaults`, `POST /api/v1/simulation/run`, portfolio + risk routes respond. 
- Confirm `apiClient.getBaseURL()` returns FastAPI base. 
- Confirm no `Authorization` header is forwarded to Python; only FastAPI receives Bearer. 

## Rollback contracts
- **Simulation**: rollback `useSimulation` async path? Env-only rollback changes base URL. But frontend Phase4F `useSimulation` uses async `POST /portfolios/{portfolioId}/simulations`. FastAPI render does NOT expose that async endpoint! Env-only `USE_FASTAPI_ROLLBACK` restores base URL but NOT sync simulation UX. 

### Sync compatibility fallback (FastAPI rollback of simulation UX)
- `simulationApi.run` (sync `POST /simulation/run`) retained in code. 
- To run sync UX against FastAPI, check out / enable pre-Phase4F `useSimulation` OR call `simulationApi.run` in app (kept). The flag restores FastAPI base but Phase4F `useSimulation` uses async. 
- `POST /api/v1/simulation/run` available on FastAPI + ASP.NET Core. 
- If rollback must restore synchronous UX, revert frontend change `hooks/useSimulation.ts` from backup `/tmp/useSimulation.ts.bak` (session artifact, not repo) or `git checkout HEAD~` appropriate tag; verify build. No backend change. 

### Risk history + limits pages
- `pages/risk-history.tsx`, `pages/risk-limits.tsx`, `services/riskHistoryApi.ts`, `services/riskLimitsApi.ts`, `hooks/usePermissions.ts`, `services/adapters/portfolioAdapter.ts`, `AppShell` nav additions are additive. Removing them doesn't affect existing pages. 
- Backend Phase4E remains; FastAPI lacks `risk-history` + `risk-limits` endpoints. Risk history + limits UI requires ASP.NET Core (unless FastAPI rollback doesn't need those pages; remove links or hide). If `USE_FASTAPI_ROLLBACK`, `risk-history` + `risk-limits` pages would call `/portfolios/.../risk-history` which FastAPI doesn't serve; hide nav links `risk-history` + `risk-limits`. No FastAPI changes. 

### Portfolio contract
- `adaptPortfolio` handles FastAPI rollback shapes (`value`,`market_value`,`pnl`,`return_pct`,`created_at`,`updated_at`,`avg_cost`,`asset_class`,`current_price`,`gain_loss`,`gain_loss_pct`) + ASP.NET Core `value`,`marketValue`,`pnl`,`returnPct`,`createdAt`,`updatedAt`,`avgCost`,`assetClass`,`currentPrice`,`gainLoss`,`gainLossPct`. 
- `update()` uses `PATCH` for metadata; `PUT Replace` only with explicit holdings. FastAPI PATCH + PUT both supported. 

## `git` rollback (code change rollback)
```bash
# revert Phase4F frontend changes only (not Phase4A-4E); never `git clean` FastAPI
git diff frontend/ > phase4f-frontend.patch
git checkout HEAD~1 -- frontend/   # only if Phase4F frontend commit exists + approved
# restore env
NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true
NEXT_PUBLIC_FASTAPI_API_URL=<fastapi-base>
# build + test
cd frontend && npm run build
```
- `frontend/.env.local` Phase4F env-only edit can revert `NEXT_PUBLIC_API_URL`, `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`, `NEXT_PUBLIC_FASTAPI_API_URL`. 
- `frontend/next-env.d.ts` restored; `tsconfig.tsbuildinfo` not committed. 
- No `Microsoft.Bcl.Cryptography` change is Phase4F; Phase4E `src/Directory.Packages.props` remains. 

## Not rollback targets / not removable
- Do NOT remove FastAPI `backend/`. Do NOT remove `POST /simulation/run`. Do NOT remove async `SimulationJobController`. Do NOT delete `RiskManagementController`. Do NOT remove RiskHistory / RiskLimit / Breach tables. Do NOT run `dotnet ef database update` to roll back Phase4E unless separately approved; Phase4F has no migration. 
- Do NOT alter Python `app/`, `python-risk-engine/`, `contracts/`, `Risk*`, `Simulation*`, `DailyPrice`, `log_returns`, `MarketData*`, `RandomSeed`. 
- Do NOT change `MarketDataIsSynthetic`, cache keys, `REDIS_URL`, `Cache__*`, `FastAPI` Redis serialization, `CacheKeyBuilder`, `CachePolicy`, `CacheEnvelope`, `Simulation`, `Risk` keys. 

## Rollback window
- Keep FastAPI operational + FastAPI render/local URL documented. Keep sync `simulationApi.run` + `POST /simulation/run`. Keep `USE_FASTAPI_ROLLBACK`. Monitor `/health/ready` (FastAPI) + `/health/ready-phase4e` (ASP.NET Core + infra) + frontend errors `correlationId`. No FastAPI removal until rollback window explicitly closed. 
- Known limitation: FastAPI does not implement Phase4E risk-history/risk-limits; those pages are ASP.NET-only additive. 
- Known limitation: FastAPI does not implement async `POST /portfolios/{portfolioId}/simulations`; async UX requires ASP.NET Core. Env-only base-URL rollback to FastAPI does not make async endpoints exist; use sync `simulationApi.run`. 

## Security
- No JWTs logged. `Authorization: Bearer` only to API; never forwarded to Python. No tenant/user injection; backend verified JWT. Correlation IDs logged safe. `ProblemDetails` safe. No connection string output in health/metric/error. No secret in frontend `NEXT_PUBLIC_*`. 
- `localStorage["risklens_token"]` token is not printed. 

---

## Phase 4H addendum - accurate parity + remediation

**`SimulationCompletedEvent`.** Phase4G finding corrected in Phase4H. `simulation.completed`. Durable `portfolio-risk.simulation-completed`. `SimulationCompletedEventConsumer`. `simulation.completed.observed`. No silent drop. 

**FastAPI authorization parity (precise for checkout).** No FastAPI `backend/app/api/v1` route verifies JWT internally; no `Authorization`. `Depends`. Only infrastructure `Depends`. Verified FastAPI repo. FastAPI `portfolio`. `risk`. `simulation`. `GET /health`. `GET /docs`. No FastAPI middleware. `CORS`. Sending `Authorization: Bearer` is accepted but not verified. `tenant`. 

FastAPI does NOT expose async `POST /portfolios/{id}/simulations`. FastAPI does NOT expose `risk-history`. `risk-limits`. `risk-limit-breaches`. FastAPI sync `POST /api/v1/simulation/run`. 

**Rollback capability matrix**: `docs/architecture/rollback-capability-matrix.md`. 

**Ports** `5432`. `15432`. 

**FastAPI operational + no decommissioning + no analytics change.** 
