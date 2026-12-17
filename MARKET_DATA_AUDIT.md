# Market Data Audit (M0)

**Repository:** `Portfolio-Risk-Dashboard`, branch `wip/baseline`, commit `6d058e9 green baseline` (2026-12-17).
**Evidence rule:** all statements derived from files in `backend/`, `src/`, `contracts/`, and `python-risk-engine/` (excluding `node_modules/`, `obj/`, `bin/`, `.git/`).

## 1. Provider Inventory

| Provider | Code location | Configuration | Rate limit / caps | Free/paid | Coverage notes |
|---|---|---|---|---|---|
| **yfinance** | `backend/app/services/market_data_service.py` | `MarketDataProvider: yfinance` in config; `market_data_fallback_enabled: bool = True` with production validator forcing false | Unofficial; subject to Yahoo terms; no hard cap exposed but prone to 403/429 | Free | US equity focus; international limited; used for historical daily prices in legacy adapter |
| **alpha_vantage** | `backend/app/config.py` declares `alpha_vantage` but **unused** (no provider code path found) | Config key present; no active wiring | Undocumented (likely 5 req/min free tier) | Free (with paid plans) | Declared but not wired; dead config persists from earlier architecture |
| **Finnhub** | **Not wired** in .NET or Python codebases (search exit 0, no matches) | No implementation; no env/config key found in inspected files | Hard cap 30 calls/second across all plans; exceeded → HTTP 429 | Free tier (limited), paid plans available | Free profile2 is limited; company profile2 only; many advanced endpoints PREMIUM (full company profile, executives, ownership, fund ownership, institutional profiles, press releases, news sentiment); company news North American only; streaming trades cover US stocks plus some FX/crypto; not all international exchanges |
| **Synthetic fallback** | `backend/app/config.py: market_data_fallback_enabled: bool = True` (production validator forces false) | Global toggle; runtime guard in `RiskApplicationService.RejectSyntheticMarketData` | N/A (internal flag) | N/A | Fail-closed in production; dev may have synthetic enabled |

## 2. .NET Market Data Provider

| Component | Behavior | Evidence |
|---|---|---|
| `DailyPriceRiskMarketDataProvider.cs` | Returns `IsSynthetic=false` for real/empty snapshots (`lines 15-16, 78-82`). `RiskApplicationService` rejects synthetic snapshots before engine call (`RejectSyntheticMarketData`, lines 97, 224, 461-469) with `synthetic_market_data_blocked`. | ✅ Verified in source |
| `IMarketDataProvider` / abstraction | No .NET provider implementation found in `src/` beyond `DailyPriceRiskMarketDataProvider`. | Search exit 0, no matches |
| `MarketDataProviderFactory` | Not found; DI does not register a market data provider beyond the existing provider | — | — |
| Config keys (env/appsettings) | `MarketData:Provider` (possible values not documented); no Finnhub key config found | — | — |

## 3. Python Market Data Service

| Component | Behavior | Evidence |
|---|---|---|
| `market_data_service.py` | yfinance provider for historical daily prices; `sanitize.py` utility; Redis cache (`prices` key) | `backend/app/services/market_data_service.py` |
| Config | `backend/app/config.py`: `market_data_provider: str = "yfinance"`; `market_data_fallback_enabled: bool = True`; `alpha_vantage` declared but unused | `backend/app/config.py` |
| Rate limiting / caching | Redis cache keys for prices; no explicit rate-limit budget documented | `backend/app/analytics/sanitize.py` references Redis |
| Provider capability | yfinance: historical EOD, limited international; no Finnhub, no alpha_vantage wired | code inspection |

## 4. Defect List (Market Data)

| ID | Existing implementation | Actual problem | Root cause | Business impact | Proposed fix | Files affected | Dependencies | Risk | Tests | Priority |
|---|---|---|---|---|---|---|---|---|---|---|
| **MD-01** | `DailyPriceRiskMarketDataProvider` returns `IsSynthetic=false` for real/empty snapshots; `RiskApplicationService.RejectSyntheticMarketData` guard (`lines 97, 224, 461-469`) | Guard exists, but no production provider path currently produces synthetic data; any future provider setting `IsSynthetic=true` will fail at runtime after fetch. Legacy FastAPI-era docs indicate drift risk. | Safety guard added without a single explicit typed contract test in this .NET path and with provider behavior split across legacy/new systems. | Either false confidence (if synthetic source introduced elsewhere) or unexpected hard failures when synthetic fallback enabled for dev. Needs explicit policy alignment. | Keep fail-closed for approved calculations; add explicit tests for provider+service behavior and configuration guardrails; ensure no dev synthetic provider is wired into approved prod path. | `RiskApplicationService.cs`, `DailyPriceRiskMarketDataProvider.cs`, DI/config, tests. | market data source policy. | Medium (behavioral policy). | Existing: none observed in inspected C# tests. Proposed: unit test that synthetic snapshot throws `RiskCalculationFailedException`/`synthetic_market_data_blocked`; provider test ensuring no synthetic flag. | **P1** |
| **MD-02** | No Finnhub adapter exists in .NET codebase; `alpha_vantage` declared but unused in `backend/app/config.py`; yfinance is the only active provider | Product target requires Finnhub-first adapter; currently no .NET provider to fulfill M3 requirements; dead `alpha_vantage` config persists. | Provider contract never implemented; Finnhub not wired; legacy prototype configuration retained through migration. | Cannot claim Finnhub integration for production multi-asset risk; vendor lock-in risk if later wired ad hoc; synthetic fallback may surface outside production. | Implement Finnhub-first adapter per M3 spec: `IMarketDataProvider`, `FinnhubProvider`, capability registry, rate-limit budget, provenance, staleness, synthetic=false fail-closed. Remove or implement dead `alpha_vantage` config; fail closed when provider data unavailable. | New files: `FinnhubProvider.cs`, `MarketDataProviderFactory.cs`, config/env entries, provider capability registry. `backend/app/config.py`, `backend/app/services/market_data_service.py`, .NET risk market-data provider. | Provider API keys; secret store; M3/M2 sequencing. | High (can't meet M3 target without provider). | Mocked Finnhub provider tests with no live calls; config test enforcing production forbids synthetic fallback. | **P0** |
| **MD-03** | yfinance provider in `market_data_service.py`; `sanitize.py` utility; Redis cache for prices; `market_data_fallback_enabled` toggle | Provider selection logic is incomplete; dead `alpha_vantage` config persists; synthetic fallback defaults on outside production; no Finnhub adapter. | Legacy prototype configuration retained through migration; provider contract never hardened. | Risk metrics may be computed from stale/synthetic data; multi-asset claims are unsupported; fabrication risk if synthetic data surfaces as real. | Implement Finnhub-first adapter with explicit `source`, `as_of`, `synthetic=false` in production, Redis caching and rate-limit budget; remove or implement dead `alpha_vantage` config; fail closed when provider data unavailable. | `backend/app/config.py`, `backend/app/services/market_data_service.py`, `.env.example`, .NET risk market-data provider, `DailyPriceRiskMarketDataProvider.cs`. | Provider keys in secret store; fixture set; M2/M3. | High (data integrity/financial correctness). | Mocked provider tests with no live calls; provenance/staleness assertions; config test that production forbids synthetic fallback. | **P0** |
| **MD-04** | Finnotubase not wired; no Finnhub provider in .NET or Python; yfinance active; `alpha_vantage` dead config; synthetic toggle | Free-tier constraints undocumented; no rate-limit budget; no provenance/staleness tracking; no capability registry; provider selection logic incomplete. | Provider integration was never completed after prototype phase. | Inability to reliably source real market data for multi-asset risk; free-tier key may be used in production violating terms; no audit trail of provider usage. | Document free-tier constraints; implement Finnhub adapter with rate-limit budget and provider provenance; add staleness tracking; fail-closed config for production; remove dead `alpha_vantage`; add provider capability registry. | `backend/app/config.py`, `backend/app/services/market_data_service.py`, new `.NET` provider files, `FinnhubProvider.cs`, capability registry, `.env.example`. | Provider API keys; secret store; M3/M2 sequencing; compliance review of Finnhub T&C. | High (free-tier risk + data integrity). | Mocked provider tests; config test enforcing production forbids synthetic fallback; Finnhub terms review. | **P1** |

## 5. Evidence Highlights

- yfinance active: `backend/app/services/market_data_service.py`, `backend/app/config.py`.
- alpha_vantage dead: `backend/app/config.py` declares but no provider code; grep exit 0 no matches in `.NET`.
- Finnhub not wired: repo-wide search (excluding `node_modules`, `obj`, `bin`, `.git`) found no Finnhub strings.
- Synthetic guard: `RiskApplicationService.cs:97, 224, 461-469`; `DailyPriceRiskMarketDataProvider.cs:15-16, 78-82`.
- Free-tier disclaimer: `docs/architecture/phase4b-execution-report.md`, `financial-correctness-review.md` note known limitations.
- `market_data_fallback_enabled: bool = True` with production validator forcing false: `backend/app/config.py`.

## 6. Priority Summary

| Priority | IDs | Meaning |
|---|---|---|
| **P0** | MD-02, MD-03 | Must fix before production claims or M1/M3 progression. |
| **P1** | MD-01, MD-04 | Fix in early milestones with explicit gates. |
