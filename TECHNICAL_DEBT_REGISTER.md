# Technical Debt Register (M0)

**Baseline:** `wip/baseline` @ `6d058e9 green baseline` (2026-12-17).
**Status:** living register. IDs are referenced by the per-layer M0 audits and by `IMPLEMENTATION_ROADMAP.md`.
**Rule:** every entry records existing implementation, actual problem, root cause, business impact, proposed fix, files affected, dependencies, risk, tests and priority. "Absent" means searched in source/docs and not found — never an assumption.

---

## TD-01 — Tracked FastAPI tree remains deployable after strangler completion

- **Existing implementation:** `backend/app/` FastAPI HTTP API, `backend/Dockerfile`, `backend/app_fastapi_archive/`, and guard `tests/PortfolioRisk.ArchitectureTests/Phase4kFastAPIDecommissionTests.cs`; Phase 4K reports state it is not deployed in `docker-compose.phase2.yml`.
- **Actual problem:** A second API world with weaker authorization/no tenant isolation is still in git and can be built from the committed Dockerfile.
- **Root cause:** Strangler rollback path retained; final removal decision deferred in Phase 4J/4K.
- **Business impact:** Accidental deployment or local use would bypass the verified ASP.NET Core auth/tenant boundary; reviewers may believe two APIs are supported.
- **Proposed fix:** Keep guard tests; add a compose/build architecture test that fails if FastAPI is published as an active service; schedule explicit removal or archived-label decision in M2 with consumer sign-off. Do not delete in M0.
- **Files affected:** `backend/app/**`, `backend/Dockerfile`, `docker-compose.phase2.yml`, `tests/PortfolioRisk.ArchitectureTests/Phase4kFastAPIDecommissionTests.cs`, `docs/architecture/phase4k-decommission-report.md`.
- **Dependencies:** M0 decisions R1/R5; consumer confirmation; architecture-test suite.
- **Risk:** High if deployed; medium while merely tracked.
- **Tests:** Existing `Phase4kFastAPIDecommissionTests.cs`; proposed compose-service absence test.
- **Priority:** **P1**.

---

## TD-02 — Accepted FastAPI rollback risk has an expiry that must be renewed or closed

- **Existing implementation:** `docs/architecture/phase4j-conditional-closure-report.md` records Path B acceptance of weaker FastAPI authorization/no tenant isolation for at most 4 hours per incident.
- **Actual problem:** The acceptance window is time-bounded; no fresh written approval or closure is recorded at M0.
- **Root cause:** Emergency rollback retained from strangler transition.
- **Business impact:** Security/compliance posture is ambiguous after expiry; incident responders may rely on an unapproved path.
- **Proposed fix:** Either close the window and require new written approval for any rollback, or remove the rollback artifacts with named owner and expiry.
- **Files affected:** `docs/architecture/phase4j-conditional-closure-report.md`, `docs/architecture/phase4k-clearance-full-wiring.md`, `CTO_ARCHITECTURE_REVIEW.md`.
- **Dependencies:** M0 decision R5; named owner.
- **Risk:** High (governance/security).
- **Tests:** Guard test from TD-01; documented sign-off.
- **Priority:** **P0** (must be decided at M0 review).

---

## TD-03 — Multi-asset support is schema-level only

- **Existing implementation:** `src/PortfolioRisk.Domain/Holding.cs` stores `AssetClass` as a free string defaulting to `equity`; `contracts/proto/risk/v1/risk.proto` accepts tickers/weights generically; no instrument master or FX model found.
- **Actual problem:** No asset-class-specific pricing, risk model selection, multi-currency valuation or instrument validation.
- **Root cause:** Prototype equity-only model carried forward; `holding.asset_class` was added as a string without domain rules.
- **Business impact:** Product cannot honestly claim multi-asset risk management; unsupported assets can be silently mispriced or mis-modeled.
- **Proposed fix:** Add additive `Instrument`/asset-class metadata and validation; select risk models per asset class; do not duplicate `Portfolio`/`Holding`.
- **Files affected:** `src/PortfolioRisk.Domain/Holding.cs`, `src/PortfolioRisk.Infrastructure/Persistence/PortfolioRiskDbContext.cs`, new EF migration, `contracts/proto/risk/v1/risk.proto`, Python risk engine.
- **Dependencies:** M3/M4; financial-correctness review; data migration on scratch DB.
- **Risk:** High (financial correctness).
- **Tests:** New cross-asset validation tests, tenant-filter tests, golden parity per asset class, `dotnet ef migrations has-pending-model-changes`.
- **Priority:** **P1**.

---

## TD-04 — Market-data ingestion is prototype-grade and can synthesize values

- **Existing implementation:** `backend/app/services/market_data_service.py` uses yfinance; `backend/app/config.py` declares `alpha_vantage` but it is unused; `market_data_fallback_enabled` defaults true and production validator forces false; no Finnhub adapter found.
- **Actual problem:** No production-grade provider with provenance, staleness, rate-limit budgeting or recorded fixtures; synthetic fallback can produce non-real prices outside production.
- **Root cause:** Legacy prototype configuration retained through migration; provider contract was never hardened.
- **Business impact:** Risk metrics may be computed from stale/synthetic data; multi-asset claims are unsupported; fabrication risk violates non-negotiables if surfaced as real data.
- **Proposed fix:** Implement Finnhub-first adapter with explicit `source`, `as_of`, `synthetic=false` in production, Redis caching and rate-limit budget; remove or implement dead `alpha_vantage` config; fail closed when provider data unavailable.
- **Files affected:** `backend/app/config.py`, `backend/app/services/market_data_service.py`, `.env.example` files, `docs/architecture/market-data*`, .NET risk market-data provider.
- **Dependencies:** Provider keys in secret store; fixture set; M2.
- **Risk:** High (data integrity/financial correctness).
- **Tests:** Mocked provider tests with no live calls; provenance/staleness assertions; config test that production forbids synthetic fallback.
- **Priority:** **P0**.

---

## TD-05 — No AI/LLM capability exists despite product target

- **Existing implementation:** Repository-wide search (excluding `node_modules`, `obj`, `bin`, `.git`) found no Gemini, Groq, LLM, prompt registry, schema validator, provenance recorder or AI endpoint. Phase 4G–4K reports explicitly describe AI as future work.
- **Actual problem:** Target AI-assisted recommendation/explanation feature is entirely absent.
- **Root cause:** Sequencing placed AI after backend/strangler stabilization.
- **Business impact:** Product cannot meet roadmap target; any ad-hoc future integration risks leaking PII/secrets or overriding deterministic calculations.
- **Proposed fix:** Add deterministic recommendation facts first, then feature-flagged Gemini `gemini-2.5-flash` primary / Groq `llama-3.3-70b-versatile` fallback with strict JSON schema, redaction, provider/model/prompt versions, timeouts/circuit breaker and honest "AI unavailable" fallback. LLM must never mutate portfolios or replace VaR/CVaR/Monte Carlo.
- **Files affected:** New AI provider/service/controllers/tests and `AI_READINESS_AUDIT.md`; no existing numeric code to rewrite.
- **Dependencies:** M5/M6; provider keys/privacy review; schema fixtures.
- **Risk:** Medium (missing feature), high if implemented without safeguards.
- **Tests:** Schema tests with recorded provider responses; privacy tests; feature-disabled path; cost/rate-limit test; manual sample review.
- **Priority:** **P1**.

---

## TD-06 — Stress-test page produces client-side randomized results

- **Existing implementation:** `frontend/hooks/useStressPage.ts` drives `/risk/stress` with client-side percentage impacts; scenario `parameters` are not used; `contracts/proto/risk/v1/risk.proto` has no stress RPC.
- **Actual problem:** UI presents simulated numbers as if they were backend risk results.
- **Root cause:** Prototype UI was never wired to the gRPC/API calculation path.
- **Business impact:** Misleading financial output; violates "do not fabricate data" non-negotiable if shown as real.
- **Proposed fix:** Add backend stress calculation (additive proto/API) and wire UI; until then label outputs clearly as demo-only and disable export/share.
- **Files affected:** `frontend/hooks/useStressPage.ts`, `frontend/pages/risk/stress.tsx`, `src/PortfolioRisk.Api/Controllers/*`, `contracts/proto/risk/v1/risk.proto`, Python engine.
- **Dependencies:** M4 financial review; contract tests.
- **Risk:** High (financial correctness/honesty).
- **Tests:** Frontend hook tests, proto contract test, golden stress fixtures.
- **Priority:** **P0**.

---

## TD-07 — Access token stored in `localStorage`

- **Existing implementation:** `frontend/services/apiClient.ts` defines `TOKEN_STORAGE_KEY = "risklens_token"` and reads/removes it from `localStorage`; `frontend/services/authApi.ts` stores the access token there; login/register use the shared key (see `_final_verification.md:60-70,105-115`).
- **Actual problem:** Access tokens remain readable by any XSS in the frontend origin. Refresh token is HttpOnly cookie with CSRF, but access token exfiltration is still possible.
- **Root cause:** Prototype frontend token persistence retained after auth hardening.
- **Business impact:** Session theft within token lifetime; undermines otherwise strong refresh-token security.
- **Proposed fix:** Keep access token in memory only; rely on HttpOnly refresh cookie + CSRF for renewal; clear in-memory token on logout/tab close; add CSP.
- **Files affected:** `frontend/services/apiClient.ts`, `frontend/services/authApi.ts`, `frontend/pages/login.tsx`, `frontend/pages/register.tsx`.
- **Dependencies:** M7 auth UX; no backend contract change.
- **Risk:** Medium-high (XSS blast radius).
- **Tests:** Frontend auth flow tests; XSS-oriented unit test; E2E refresh-after-reload.
- **Priority:** **P1**.

---

## TD-08 — Market-data refresh endpoint is a deliberate 501 stub

- **Existing implementation:** `src/PortfolioRisk.Api/Controllers/PortfolioController.cs:242` exposes `POST /api/v1/portfolios/{id}/refresh`; `src/PortfolioRisk.Application/Portfolio/PortfolioApplicationService.cs:286` throws `PortfolioNotImplementedException`.
- **Actual problem:** Route exists but performs no refresh; clients may treat it as functional.
- **Root cause:** Phase 4A explicitly deferred market-data refresh while preserving the route for compatibility.
- **Business impact:** Confusing API surface; stale prices if a consumer calls it expecting updates.
- **Proposed fix:** Implement via M2 market-data adapter or hide behind a feature flag with documented ProblemDetails; keep explicit mapped error, never `NotImplementedException`.
- **Files affected:** `PortfolioController.cs`, `PortfolioApplicationService.cs`, API contract tests/docs.
- **Dependencies:** TD-04/M2 provider.
- **Risk:** Medium.
- **Tests:** API contract test asserting current 501 mapping; post-M2 refresh test.
- **Priority:** **P1**.

---

## TD-09 — EF snapshot/migration fragility

- **Existing implementation:** `src/PortfolioRisk.Infrastructure/Persistence/Migrations/PortfolioRiskDbContextModelSnapshot.cs` and `20261217073907_AddInviteEntity.cs` are regenerated cleanly; `dotnet ef migrations has-pending-model-changes` reports no changes after Phase -1 repair.
- **Actual problem:** A corrupt invite migration with shadow `OrganizationId1` had to be removed and regenerated; nothing currently prevents a future hand-edit from reintroducing drift.
- **Root cause:** Snapshot was previously edited/created from an inconsistent Designer; non-generated FK configuration (`HasOne<Organization>()`) caused shadow property.
- **Business impact:** Broken schema migrations, incorrect FK constraints, silent tenant-isolation failure.
- **Proposed fix:** Add CI gate `dotnet ef migrations has-pending-model-changes` and architecture test forbidding manual snapshot edits in review; keep regeneration-only workflow.
- **Files affected:** `PortfolioRiskDbContext.cs`, migrations directory, `.github/workflows/*` (new).
- **Dependencies:** `dotnet-ef` in CI; M1.
- **Risk:** High if drift reappears.
- **Tests:** `dotnet ef migrations has-pending-model-changes`; migration apply test on scratch PostgreSQL.
- **Priority:** **P1**.

---

## TD-10 — No CI/CD, migration job or production secret manager

- **Existing implementation:** No `.github/workflows` found; `docker-compose.phase2.yml` is local topology only; migrations are applied by API startup path (`Database.MigrateAsync` usage found in source); secrets come from environment variables.
- **Actual problem:** No enforced build/test/proto/frontend gates, no separate migration job, no documented production secret store or vulnerability scanning.
- **Root cause:** Project remained in local/phase-evolution mode.
- **Business impact:** Regressions can merge unnoticed; multi-replica startup migration races; secret handling is undefined for production.
- **Proposed fix:** Add CI pipelines that paste actual build/test/lint/proto/migration output; separate migration job; integrate secret manager and `dotnet list package --vulnerable`, `npm audit`, `pip-audit`.
- **Files affected:** `.github/workflows/*` (new), Dockerfiles, `docs/architecture/operations-runbook.md` (new).
- **Dependencies:** M9; infrastructure credentials.
- **Risk:** Medium-high.
- **Tests:** Pipeline logs; migration concurrency test; secret-scan check.
- **Priority:** **P1**.

---

## TD-11 — Root verification docs describe an obsolete registration/invite contract

- **Existing implementation:** `_final_verification.md:22-37,60-70` and `_final_summary.md:10-19` describe a config `InviteToken`, `FixedTimeEquals` comparison and `localStorage["risklens_token"]` as the completed registration model. Current auth uses `InviteTokenService`/DB invites, HttpOnly refresh cookie + CSRF and a claim-scoped `/auth/me`.
- **Actual problem:** Historical reports contradict current implementation and can mislead reviewers into assuming the old config-token flow is live.
- **Root cause:** Reports were not marked as superseded after later auth refactor.
- **Business impact:** Incorrect audit assumptions; possible reintroduction of config-based invite tokens or client-side token storage.
- **Proposed fix:** Add a "Historical — superseded by M0 audit" banner and link to `AUTHENTICATION_SECURITY_AUDIT.md`; preserve content as evidence, do not delete.
- **Files affected:** `_final_verification.md`, `_final_summary.md`, `AUTHENTICATION_SECURITY_AUDIT.md`.
- **Dependencies:** None.
- **Risk:** Low.
- **Tests:** Documentation cross-check in M0 review.
- **Priority:** **P2**.

---

## Priority summary

| Priority | IDs | Meaning |
|---|---|---|
| **P0** | TD-02, TD-04, TD-06 | Must be decided/fixed before production claims or M1 progression. |
| **P1** | TD-01, TD-03, TD-05, TD-07, TD-08, TD-09, TD-10 | Fix in early milestones with explicit gates. |
| **P2** | TD-11 | Documentation hygiene; fix without code risk. |

**Note:** Additional layer-specific defects from the four M0 investigation reports will be appended with the same field set before M0 is presented for review. No defect is closed in M0; closure requires pasted test/build evidence in a later milestone.
