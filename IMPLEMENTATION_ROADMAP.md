# Implementation Roadmap (M0 proposal — awaiting review)

**Status:** proposed sequencing only. No work in M1–M11 has started. Every milestone below is gated on M0 approval and must end with pasted, actual command output (build/tests/lint/proto/migrations), not a verbal claim of completion.

---

## 0. Rules that apply to every milestone

1. Never hand-edit `PortfolioRiskDbContextModelSnapshot.cs`; regenerate with `dotnet ef migrations add`.
2. Never leave `NotImplementedException` in production paths; deliberate unimplemented behavior must be an explicit, mapped error (e.g. current `PortfolioNotImplementedException` for market-data refresh).
3. Never trust client tenant/user/role IDs; organization scope comes from verified claims (`ICurrentUser`/`ITenantContext`).
4. Never fabricate data, citations or compliance; distinguish mocked/stubbed/synthetic outputs in code, docs and UI.
5. Do not duplicate entities or recreate working endpoints; extend additively.
6. Preserve `docs/architecture/` decision + execution reports; add a report per milestone with exact outputs.
7. Keep the legacy Python analytics and golden fixtures unchanged unless a financial-correctness correction is explicitly approved and versioned.

---

## 1. Milestone sequence

| Milestone | Scope (proposed) | Exit gate (actual output required) |
|---|---|---|
| **M0 (current)** | Baseline restore + 13 audit documents + STOP for review | `dotnet build ... -warnaserror` 0/0, Infrastructure 34/34, Application 60/60, no auth stub, `green baseline` commit |
| **M1 — Foundation hardening** | Resolve M0 P0/P1 auth/DB/API defects; CI skeleton; migration job separation; archive FastAPI decision; enum/version inventory | build + two baseline suites re-pasted; `dotnet ef migrations has-pending-model-changes` = no changes; `grep NotImplementedException` scoped check |
| **M2 — Market data** | Finnhub adapter with provenance/staleness/rate-limit budget; disable synthetic data in production; fixture-based provider tests; retire dead `alpha_vantage` config or implement it | Python pytest with mocked provider (no live calls); .NET integration tests; recorded fixture parity; no synthetic fallback in production config |
| **M3 — Multi-asset schema/domain** | Additive instrument/asset-class metadata, FX/currency policy, per-asset-class validation; keep existing `Portfolio`/`Holding` intact and backfill safely | EF migration + `has-pending-model-changes`, cross-tenant tests, data migration test on scratch DB, build -warnaserror |
| **M4 — Risk models** | Asset-class-aware risk model selection behind existing gRPC contract extensions (additive fields only); golden parity per asset class; versioned CalculationVersion | Python golden/parity tests + contract tests + .NET orchestration tests |
| **M5 — Deterministic recommendations** | Rule/fact-based recommendation service (no LLM), strict output schema, feature flag, audit + provenance; educational-only language | unit/integration tests incl. disabled path; no DB mutation by recommendation code |
| **M6 — AI assistant** | Gemini `gemini-2.5-flash` primary, Groq `llama-3.3-70b-versatile` fallback; timeouts, circuit breaker, redaction, provider/model/prompt versions, opt-in feature flag, honest fallback when unavailable | schema tests with recorded provider responses; privacy tests (no PII/secrets in prompts); cost/rate-limit test; manual review of sample outputs |
| **M7 — Frontend contract parity** | Wire method/confidence/horizon; replace randomized stress with backend results; align DTOs; auth/session UX; no `localStorage` tokens; ProblemDetails errors | `npm test`, `npm run build`, `tsc --noEmit`, frontend↔API contract tests, screenshots/manual verification |
| **M8 — Multi-user/admin UX** | Organization switching only among verified memberships, invite management, role/permission administration, audit viewer | auth integration tests, cross-tenant denial tests, role-policy tests, audit query tests |
| **M9 — Operations & compliance** | CI/CD pipelines, migration job, secret manager, vulnerability scanning, health/SLO dashboards, runbooks, data retention and privacy review (no claimed certification) | pipeline logs pasted; `dotnet list package --vulnerable`, `npm audit`, `pip-audit`; runbook review |
| **M10 — Performance & resilience** | Load test risk/simulation paths, bounded concurrency, DLQ/drain drills, cache stampede/staleness policy, worker recovery, cost cap for AI providers | load-test report, DLQ drill evidence, retry/idempotency tests, resource metrics |
| **M11 — Rollout/closure** | Staged rollout, rollback rehearsal, final documentation sync, explicit FastAPI removal decision, stakeholder acceptance | full suite paste, rollback rehearsal evidence, final M0 defect closure table sign-off |

---

## 2. Cross-cutting acceptance criteria

- **Evidence:** each milestone report includes exact command lines and verbatim output; failing or environment-blocked tests are reported as such, never relabelled as passed.
- **Financial correctness:** any change to VaR/CVaR/Monte Carlo formulas requires a versioned correction, golden fixture update with review, and before/after values.
- **Security:** cross-tenant tests for every new tenant-owned entity; all new endpoints covered by permission policies; no new `IgnoreQueryFilters` without a recorded reason and audit trail.
- **AI safety:** LLM never executes trades, mutates DB rows, invents market data, or is cited as a regulated/advisory authority; deterministic engine remains authoritative.
- **Privacy/rate limits (free tiers):** Finnhub/Gemini/Groq keys only in env/secret store; no client secrets in frontend; redact PII; respect free-tier request budgets; record provider/model/prompt versions and failures.
- **Docs:** update `CTO_ARCHITECTURE_REVIEW.md`, `CURRENT_SYSTEM_ARCHITECTURE.md`, `PROJECT_FEATURE_INVENTORY.md` and per-layer audits as milestones close; keep defect IDs traceable in `TECHNICAL_DEBT_REGISTER.md`.

---

## 3. Immediate next action after M0 approval

1. Record decisions R1–R5 from `CTO_ARCHITECTURE_REVIEW.md`.
2. Start M1 with the P0 items in `TECHNICAL_DEBT_REGISTER.md`, one branch per fix, never a big-bang rewrite.
3. Re-run and paste the four Phase -1 gates before any merge.
