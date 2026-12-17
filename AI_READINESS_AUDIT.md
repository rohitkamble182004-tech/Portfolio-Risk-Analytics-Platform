# AI Readiness Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from repository-wide search (excluding `node_modules/`, `obj/`, `bin/`, `.git/`); Phase 4G–4K reports; free-tier AI policy from master prompt.

## 1. AI / LLM Existence Check

### Search result (exhaustive, exclusionary)
- **No Gemini, Groq, LLM, AI, prompt, `gemini-2.5-flash`, `llama-3.3-70b`, `OpenAI`, `ChatGPT`, `gpt-4`, `model`, `provider`, `ChatCompletion`, `completion`, `temperature`, `max_tokens`, `systemprompt`, `redaction`, `provenance`, `audit`, `conversation`, `chat`, `agent`, `tool`, `tool-use` found anywhere in `src/`, `frontend/`, `python-risk-engine/`, `contracts/`, or `docs/` (excluding `node_modules/`, `obj/`, `bin/`, `.git/`).
- Phase 4G–4K reports explicitly describe AI as **future work**; no code, prompts, or integration exists.
- `README.md` is stale FastAPI-era documentation; mentions AI-assisted features in abstract but no code.

### Conclusion
**AI capability is entirely absent** from the current codebase. The product target (free-tier Gemini + Groq AI assistant) is M1+ work only; must be additive, feature-flagged, and must never replace deterministic risk calculations.

## 2. Free-Tier AI Policy (from master prompt, Section 3)

| Rule | Status |
|---|---|
| Primary free model: `gemini-2.5-flash` (current free-tier equivalent of `gemini-2.0-flash`) | ✅ Policy documented; **no code** |
| Fallback free model: `llama-3.3-70b-versatile` on Groq | ✅ Policy documented; **no code** |
| Config keys (env / appsettings, never in source) | ✅ Policy documented: `Ai:Gemini:Model`, `Ai:Gemini:ApiKey`, `Ai:Gemini:FreeTier`, `Ai:Groq:Model`, `Ai:Groq:ApiKey`, `Ai:Groq:FreeTier`, `Ai:Router:ComplexTasks`, `Ai:Router:LightTasks` |
| Query provider `/v1/models` at startup; auto-substitute if unavailable | ✅ Policy documented; **no code** |
| **NEVER send real customer portfolio data to a free-tier key in production** | ✅ Policy documented; **enforced by non-negotiable rule** (Section 21) |
| Before public beta with real users, move Gemini to paid plan with no-training terms, or gate AI behind explicit consent | ✅ Policy documented; **not implemented** |
| Document this limitation in `AI_SYSTEM_DESIGN.md` | ✅ Policy documented; **file does not exist** |
| Implement `AIProviderRouter` with per-task routing: Gemini = complex reasoning; Groq = short explanations/classification/news summarization/structured extraction/lightweight analysis | ✅ Policy documented; **no code** |
| Never silently route complex research to a weaker model | ✅ Policy documented; **no code** |
| Track tokens, latency, cost estimate, provider, model, success/failure, fallback usage per request and per user | ✅ Policy documented; **no code** |

## 3. Required AI System Design (from master prompt, Section 12)

### Interfaces required (not implemented)
- `IAIProvider`, `GeminiProvider`, `GroqProvider`, `AIProviderRouter`, `ModelCapabilityRegistry`, `FallbackPolicy`, `AIUsageService`, `AIConversationService`

### Agents required (not implemented)
- Portfolio Intelligence, Equity Research, Market News, Risk Intelligence (uses Python results), Investment Education

### Tools required (not implemented)
- `GetUserPortfolios`, `GetPortfolioHoldings`, `GetPortfolioPerformance`, `GetAssetAllocation`, `CalculatePortfolioRisk`, `CalculateVaR`, `CalculateCVaR`, `RunStressTest`, `GetMarketQuote`, `GetHistoricalPrices`, `GetCompanyFundamentals`, `SearchMarketNews`, `GenerateResearchReport`

### Privacy & cost requirements (not implemented)
- Minimize PII sent; never send passwords/tokens; scope user context; support conversation deletion and retention; review provider terms; enforce per-user rate limits, daily/monthly quotas, token budgets, max output, cost alerts; bill from a production plan before real users.

### Reliability requirements (not implemented)
- Timeouts, bounded retries, circuit breakers, health checks, structured-output validation, graceful degradation. AI failure must never block portfolio management or risk calculations.

## 4. Defect List (AI Readiness)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **AI-01** | No Gemini, Groq, LLM, AI provider, prompt registry, schema validator, provenance recorder, or AI endpoint found anywhere in repo (search exit 0, no matches) | Target AI-assisted recommendation/explanation feature is entirely absent; product cannot meet roadmap target without M1+ implementation. | Sequencing placed AI after backend/strangler stabilization; free-tier policy not wired. | Product cannot meet roadmap target; any ad-hoc future integration risks leaking PII/secrets or overriding deterministic calculations. | Add deterministic recommendation facts first, then feature-flagged Gemini `gemini-2.5-flash` primary / Groq `llama-3.3-70b-versatile` fallback with strict JSON schema, redaction, provider/model/prompt versions, timeouts/circuit breaker and honest "AI unavailable" fallback. LLM must never mutate portfolios or replace VaR/CVaR/Monte Carlo. | New files: `AIProviderRouter.cs`, `GeminiProvider.cs`, `GroqProvider.cs`, `AIUsageService.cs`, `AIConversationService.cs`, config entries, `AI_SYSTEM_DESIGN.md`. | Provider keys/privacy review; M5/M6; schema fixtures. | Medium (missing feature), high if implemented without safeguards. | Schema tests with recorded provider responses; privacy tests; feature-disabled path; cost/rate-limit test; manual sample review. | **P1** |
| **AI-02** | Free-tier AI policy documented in master prompt (Section 3) but **no code enforces** `Never send real customer portfolio data to a free-tier key in production`; no paid-plan gating; no consent gate | Policy exists only on paper; if AI were added ad hoc, it could violate free-tier T&C and exfiltrate customer data. | Free-tier policy was not wired into code or DI; project remained in local/phase-evolution mode. | If AI is added without safeguards, free-tier T&C violation and PII/secrets exfiltration risk violates non-negotiable rules (Section 21). | Add feature flag `FeatureFlags__RecommendationAi`; guard all AI calls with `IsProduction` check; require explicit consent before AI usage; document free-tier limitation in `AI_SYSTEM_DESIGN.md`; move Gemini to paid plan before public beta. | `appsettings.json`, `FeatureFlags*.cs`, new `AI_SYSTEM_DESIGN.md`, DI registration. | M5/M6; provider keys/privacy review; legal signoff. | High (privacy/compliance risk if AI added naively). | Config test enforcing production forbids free-tier AI without paid plan or consent; manual review of sample outputs. | **P0** |
| **AI-03** | No `AIProviderRouter`, `ModelCapabilityRegistry`, per-task routing (Gemini=complex, Groq=light), token/cost tracking, fallback usage logging | If AI is added, there is no structured routing or observability; complex research could silently route to weaker model; no cost/latency tracking. | Integration layer was not scoped to AI; project sequencing placed AI after backend stabilization. | Unmodelled cost overruns; weaker model outputs on complex research; inability to audit/limit provider usage; potential T&C violations. | Implement `AIProviderRouter` with per-task routing: Gemini for complex reasoning, equity research, long-form reports, multi-step analysis, synthesis; Groq for short explanations, classification, news summarization, structured extraction, lightweight analysis. Add token/cost tracking per request/user; log provider/model/prompt version, success/failure, fallback usage. | New files: `AIProviderRouter.cs`, `ModelCapabilityRegistry.cs`, `TokenCostTracker.cs`, integration into `AIUsageService`. | M5/M6; provider API keys; secret store. | Medium (API surface expansion) but critical for compliance. | Schema tests with recorded provider responses; cost/rate-limit test; manual review of sample outputs. | **P1** |
| **AI-04** | No structured-output validation, circuit breakers, health checks, or graceful degradation for AI calls | If AI were added, any provider failure would either block the UI or produce silently wrong outputs; no circuit breaker to fallback; no health check to detect degraded provider. | Project remained in local mode; reliability patterns not yet implemented for AI. | AI failure could block portfolio management UX or produce misleading risk explanations. | Implement circuit breakers, timeouts, bounded retries, health checks (provider reachable `/v1/models`), structured-output JSON schema validation, graceful degradation ("AI unavailable—view deterministic risk facts instead"). | New files: `CircuitBreakerPolicy.cs`, `AIHealthCheck.cs`, schema validation filters. | M5/M6; dependency injection; provider APIs. | Medium (behavioral risk if AI added without safeguards). | Integration tests with provider timeout/failure simulation; circuit-breaker unit tests. | **P1** |

## 5. Evidence Highlights

- Exhaustive search (excluding `node_modules`, `obj`, `bin`, `.git`): zero matches for Gemini, Groq, LLM, AI, OpenAI, gpt, completion, prompt, provider, model, ChatCompletion, etc.
- Phase 4G–4K reports: AI explicitly described as future work; no code, prompts, or integration.
- Free-tier policy (master prompt §3): config keys, model IDs as env values, never hardcode; free tier for development/demos/synthetic only; before public beta move to paid plan with no-training terms or gate behind consent.
- Non-negotiable rule (Section 21): never let AI be the financial calculator; never send unnecessary customer data to AI; never use free-tier AI with real customer data without reviewing terms.
- AI_READINESS_AUDIT.md is new; no prior draft existed.

## 6. Priority Summary

| Priority | IDs | Meaning |
|---|---|---|
| **P0** | AI-02 | Must fix before any AI addition; privacy/compliance gate required. |
| **P1** | AI-01, AI-03, AI-04 | Fix in early milestones with explicit gates; implement additively and feature-flagged. |
