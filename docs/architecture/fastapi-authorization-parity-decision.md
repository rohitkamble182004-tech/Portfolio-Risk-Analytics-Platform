# FastAPI Authorization Parity Decision - Phase 4I / Phase 4J

## Decision
### Phase4J Condition 1 resolution - Path B accepted-risk + startup warning
**Choice: Path B (Condition 1).** FastAPI remains a **bounded emergency-only rollback**, not a permanent FastAPI-only deployment. Condition 1 is satisfied by an explicitly recorded accepted-risk decision plus a startup warning; **Condition 1 Path A (additive FastAPI JWT) was evaluated but not implemented.** The historical Phase4I Choice A record below is not a claim that permanent closure was approved.

**Condition1 Path A evaluation.** Additive FastAPI JWT on `portfolio`, `risk`, `simulation`, verified claims, active membership, `Portfolio.OrganizationId`, missing/invalid/expired/cross-tenant tests, response-shape verification, and rollback-with-bearer-token testing would require code + test changes. In this checkout FastAPI `Portfolio` has no `organization_id`, no FastAPI organization-membership/tenant tables are present, and no schema/table changes are permitted. Existing `organization_id` / `org_id` claims in ASP.NET JWT tokens cannot by themselves prove FastAPI portfolio tenant ownership without persisted portfolio tenant scope. Path B was chosen rather than inventing schema or weakening claims.

**Accepted-risk decision record**
- **Decision ID:** `PHASE4J-COND1-PATHB-2026-12-11`.
- **Decision:** **ACCEPTED** for bounded emergency-only FastAPI rollback; **weaker FastAPI auth accepted**. No FastAPI JWT verification, FastAPI authorization, FastAPI tenant isolation, active-membership check, permission check, or portfolio-ownership check will be added in Phase4J.
- **Risk accepted:** any caller who can reach FastAPI can reach portfolio/risk/simulation routes; FastAPI cannot enforce multi-tenant isolation; portfolio reads/writes and risk/simulation work are not constrained to verified JWT `sub` + `organization_id` / `org_id` claims; `Authorization: Bearer ...` sent by a caller is **not verified** by FastAPI. No claim of JWT safety, tenant safety, `Portfolio.OrganizationId` safety, or response-shape change is made. No new sensitive endpoints are added.
- **Required safeguards:** ASP.NET Core remains secure primary; use FastAPI rollback only when ASP.NET Core cannot serve; expose FastAPI only to a trusted network; place an **authenticated reverse proxy / gateway** in front that validates JWT + organization + permissions + portfolio ownership if rollback must preserve those guarantees; no multi-tenant exposure; no client `organization`, `user`, `tenant`, `role`, `permission`, or `portfolio` overrides; disable `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK` + restore ASP.NET Core at window end. FastAPI sync `POST /api/v1/simulation/run`, `POST /simulation/run`, portfolio, risk metrics, methods, defaults are retained. **No async simulation, risk history, risk limits, breaches, `RiskLimitBreachedEvent`, or `SimulationCompletedEvent` reliance under FastAPI-only rollback.**
- **Duration:** maximum **4 hours of active FastAPI serving per incident**; no permanent accepted-risk window; renewal or extension requires explicit re-approval; restore ASP.NET Core at expiry. The same bounded window applies to Condition 2 accepted losses.
- **Accepted by / approval reference:** `Phase4J requester`, explicit Condition 1 Path B accepted-risk selection; recorded **2026-12-11**. This document records repository-level explicit acceptance; an independently signed external wet/eID/countersigned artifact was not provided in the repository.
- **Signed accepted-risk decision (recorded acceptance; external countersignature if required):** `Accepted: yes` / `Role: Phase4J task sponsor` / `Signature or approval reference: Phase4J Condition 1 Path B instruction` / `Date: 2026-12-11` / `Countersignature: attach separately if organizational policy requires`.
- **Startup warning implemented:** `backend/app/main.py::create_app` emits `logger.warning(...)` at FastAPI startup. The warning says no JWT authentication, authorization, or tenant isolation is enforced on `portfolio`, `risk`, `simulation`; FastAPI is for bounded emergency rollback only; ASP.NET Core remains secure primary; async + Phase4E + consumers are unavailable. Scratch verification observed exactly one `warning` event per `create_app()` call with no disallowed payload. No response-shape change; no FastAPI route/service/schema/model/migration removal; no auth schema change; no JWT→Python; no Python analytics change.
- **Rollback flag / transport:** `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=true` + `NEXT_PUBLIC_FASTAPI_API_URL` restore FastAPI base URL (`NEXT_PUBLIC_API_URL_FASTAPI`, `NEXT_PUBLIC_FASTAPI_API_BASE_URL`, `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_API_URL` fallbacks in `frontend/services/apiClient.ts`); `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK=false` returns ASP.NET Core. A bearer token may be attached by callers/frontend infrastructure, but FastAPI itself does not verify it; external gateway verification is required. Under FastAPI rollback use sync `simulationApi.run`, not async `useSimulation`, unless sync `useSimulation` is restored.
- **Capability matrix + losses:** `docs/architecture/rollback-capability-matrix.md`. **Final Phase4J report:** `docs/architecture/phase4j-conditional-closure-report.md`.

### Phase4I historical record - Choice A
**Choice: A (Phase4I).** FastAPI rollback was considered acceptable only for a **bounded emergency rollback window with documented weaker FastAPI auth**, provided risk is mitigated outside FastAPI + loss of ASP.NET-only features is accepted. Phase4I made no FastAPI behavior changes; Phase4J Condition 1 now records Path B accepted-risk + startup warning. No analytics changes. No FastAPI removal. 

**Original Choice B not implemented.** If FastAPI itself must enforce JWT before permanent closure, implement additive FastAPI JWT verification + tenant scope + permission checks + tests. Phase4J did not take that route. 

**Single Phase4I closure readiness recommendation remains historical in `docs/architecture/phase4i-closure-readiness.md`; Phase4J recommendation is recorded separately.** 

## Checkout-precise FastAPI authorization
### Which FastAPI routes verify JWT
**None in this checkout.** `backend/app/api/v1`. `portfolio`. `risk`. `simulation`. 

- No `Authorization`. No `Depends`. `Depends`. FastAPI injection only for `get_db`, `get_portfolio_service`, `get_risk_service`, `get_simulation_service`, etc. 
- No `Bearer`. No `JWT`. No `JwtBearer`. No JWT middleware in `create_app`. No FastAPI `Authorization` verification. 
- `CORS`. 
- `Authorization` headers sent by callers (e.g. `Authorization: Bearer test-jwt`.) are ignored by FastAPI. 

### FastAPI routes inventory
**Portfolio `portfolio.py`.** 
- `GET /api/v1/portfolios`. 
- `POST /api/v1/portfolios`. 
- `GET /api/v1/portfolios/{portfolio_id}`. 
- `PUT /api/v1/portfolios/{portfolio_id}`. 
- `PATCH /api/v1/portfolios/{portfolio_id}`. 
- `DELETE /api/v1/portfolios/{portfolio_id}`. 
- `POST /api/v1/portfolios/{portfolio_id}/holdings`. 
- `PATCH /api/v1/portfolios/{portfolio_id}/holdings/{holding_id}`. 
- `DELETE /api/v1/portfolios/{portfolio_id}/holdings/{holding_id}`. 
- `POST /api/v1/portfolios/{portfolio_id}/refresh`. 
- `GET /api/v1/portfolios/{id}/export`. 

**Risk `risk.py`.** `POST /api/v1/risk/metrics`. `GET /api/v1/risk/methods`. 
**Simulation `simulation.py`.** `POST /api/v1/simulation/run`. `GET /api/v1/simulation/defaults`. 
**Health + docs.** `GET /health`. `GET /docs`. 

**Which FastAPI routes verify JWT:** **none.** 

## Checkout-precise ASP.NET Core permissions
`PortfolioRisk.Api`. `[Authorize]`. `Authorize(Policy=...)`. 

### Permission policies
**Portfolio.** `PortfolioRead`. `PortfolioWrite`. 
**Risk.** `RiskCalculate`. 
**Simulation.** `SimulationRun`. 
**Risk limits.** `RiskLimitsRead`. `RiskLimitsManage`. 
**`RiskCalculate`. `SimulationRun`. `RiskLimitsRead`. `RiskLimitsManage`.** 
**`RiskCalculate`.** `GET risk-history`. `GET risk-history/{id}`. 
**`SimulationRun`.** sync `POST /simulation/run`. async `POST /portfolios/{portfolioId}/simulations`. async status + result. `simulation`. 

### Endpoint policy map
| Controller | Routes | Policy |
|---|---|---|
| `PortfolioController` | `GET /portfolios`. `GET /portfolios/{id}`. `GET export`. `GET CSV`. | `PortfolioRead` |
| `PortfolioController` | `POST`. `PUT`. `PATCH`. `DELETE`. holding add + update + remove. `POST refresh`. `POST replace`. | `PortfolioWrite` |
| `RiskController` | `POST /risk/metrics`. `GET /risk/methods`. | `RiskCalculate` |
| `SimulationController` | `POST /simulation/run`. `GET /simulation/defaults`. | `SimulationRun` |
| `SimulationJobController` | `POST /portfolios/{portfolioId}/simulations`. `GET /simulations/{id}/status`. `GET /simulations/{id}`. | `SimulationRun` |
| `RiskManagementController` | `GET risk-history`. `GET risk-history/{id}`. | `RiskCalculate` |
| `RiskManagementController` | `GET risk-limits`. `GET risk-limits/{id}`. `GET risk-limit-breaches`. | `RiskLimitsRead` |
| `RiskManagementController` | `POST risk-limits`. `PUT risk-limits/{id}`. `DELETE`. | `RiskLimitsManage` |

### Authority invariants
- `ITenantContext`. `ICurrentUser`. verified JWT claims only. 
- `sub`. `nameidentifier`. `organization_id`. `org_id`. `role`. `permission`. `security_stamp`. `session_id`. 
- `currentUser.UserId`. `tenantContext.OrganizationId`. 
- `IsActiveMemberAsync`. `HasPermissionAsync`. 
- `organization`. `user`. `tenant`. `portfolio`. `role`. `permission`. NOT from client payload. `SimulationJobService`. 
- `portfolioId`. organization `portfolio.OrganizationId`. 
- No JWT→Python. Python receives no auth. `RabbitMq`. no JWT. `RunMonteCarloSimulationCommand`. `SimulationCompletedEvent`. `RiskLimitBreachedEvent`. no JWT. 
- `ProblemDetails`. `correlationId`. `traceId`. `X-Correlation-ID`. safe. 

## Rollback risk assessment
1. **FastAPI no JWT + no tenant** in checkout means `NEXT_PUBLIC_USE_FASTAPI_ROLLBACK` can restore base URL but not auth parity. Must add **external gateway JWT injection** OR implement Choice B + **not rely on FastAPI for tenant isolation** + **hide Phase4E + async + admin + risk limits** in rollback. 
2. **Weaker FastAPI auth can be accepted only** for bounded emergency rollback + trusted network + authenticated reverse proxy + no multi-tenant exposure + no sensitive new endpoints. 
3. **FastAPI-only rollback loses** async + risk history + risk limits + breach monitoring + RiskLimitBreachedEvent + `SimulationCompletedEvent` + `RiskCalculation` + `SimulationResult`. 
4. **FastAPI retains** `historical`. `parametric`. `monte_carlo`. **legacy historical fallback.** `POST /simulation/run`. Seeded. `RandomSeed=0`. 

## What Choice B would require (not implemented)
```text
Add FastAPI Depends verifying Bearer JWT.
Claims. `sub`. `nameidentifier`. `org`. `organization_id`. `org_id`. `tenant`. `role`. `permission`. 
Require membership + permission. 
Portfolio ownership `Portfolio.organization_id`. `Portfolio`. 
Do not accept client `organization`. `user`. `tenant`. `role`. `permission`. 
Tests. `401`. `403`. cross-tenant. claims-only. no-JWT-to-Python. 
```
But **not in Phase4I; no FastAPI changes.** 

**Confirmation FastAPI remains operational + no decommissioning + no analytics changed.**
