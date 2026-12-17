# Phase 4B risk-calculation traceability

## Scope and migration

Phase 4B adds only `20261208111809_AddRiskCalculationTraceability`. It creates `risk_calculations` and `simulation_results`; it does not alter or remove existing tables/columns, original migrations, FastAPI routes, Python, frontend, Redis keys, protobuf contracts, fixtures, or configuration. No `simulation_jobs` table is added. Rollback target is `20261208092502_AddPortfolioTenantOwnership`; `Down` drops only `simulation_results`, then `risk_calculations`. Reapply target is `20261208111809_AddRiskCalculationTraceability`. Generated additive SQL is in `docs/database/phase4b/AddRiskCalculationTraceability.up.sql`; rollback SQL is `docs/database/phase4b/AddRiskCalculationTraceability.down.sql`.

**Migration verification.** A clean PostgreSQL 15 database received every migration. `AddRiskCalculationTraceability` created only the two new tables. `risk_calculations` has 34 columns; `simulation_results` has 14. `__EFMigrationsHistory` recorded `20261208111809_AddRiskCalculationTraceability`. `dotnet ef database update 20261208092502_AddPortfolioTenantOwnership` rollback and `dotnet ef database update 20261208111809_AddRiskCalculationTraceability` reapply both completed; reapply recorded migration id `1`; tables returned. Original-table scan found existing `portfolios`, `holdings`, `audit_logs`, `securities`, `daily_prices`, identity tables unchanged by this migration. The test verifies rollback rather than claiming it based only on generated `Down`. The temporary container is removed after verification. FastAPI Alembic verification against an existing FastAPI database remains part of final evidence; this EF migration does not run Alembic or drop FastAPI tables.

## `risk_calculations`

`RiskCalculation` + `EfCoreRiskCalculationRepository` persist one traceable record per requested calculation/simulation. `RiskCalculation.Create` creates `Id`, `RequestId`, organization + optional portfolio + initiating user, UTC timestamps, safe serialized request, SHA-256 `InputSnapshotHash`, generated requested state. `RequestId` is unique. `CalculationType` is `risk_metrics` or `simulation`. `Method` retains `historical`, `parametric`, `monte_carlo`; simulation method is `monte_carlo`. `Status` is `requested`, `completed`, or `failed`.

### Required fields

| Area | Persisted fields |
|---|---|
| Tenant / ownership | `organization_id`, nullable `portfolio_id`, `initiating_user_id`; `portfolio_id` FK `portfolios(id)`, `organization_id` FK `organizations(Id)`; `Portfolio.OrganizationId` verified before calculation. EF global query filter + repository `organization_id` predicates. `FindAsync`, `ListAsync`, `SaveChangesAsync`. |
| Correlation | `request_id`, `correlation_id`, `trace_id`; safe bounded `X-Correlation-ID`; ASP.NET `Activity.TraceId` / safe fallback; no raw request id accepted from client. |
| Type / method / status | `calculation_type`, `method`, `status`, `simulation_model`. |
| Versions | `calculation_version=legacy-python-1`, `engine_version`, `calculation_version`, response `CalculationMetadata`. `EngineVersion` becomes `1.0.0-phase2` (or actual Python `CalculationMetadata.engine_version`) only on completion; initial `unknown`; failed records retain safe failure state. `DurationMs`; `CreatedAtUtc`, `CompletedAtUtc`, UTC `DateTimeOffset`. |
| Original input | `input_snapshot_json` JSONB containing safe `RiskRequest` / `SimulationRequest` values (tickers, weights, portfolio value, confidence, horizon, lookback, method, optional `portfolioId`, `numSimulations`, `timeHorizon`, explicit `randomSeed` incl. `0`, etc. as applicable); `input_snapshot_hash=SHA256(UTF-8(input_snapshot_json))`; `holdings_weights_snapshot_json` JSONB `[{ticker,weight,quantity,currentPrice}]`; no JWT, authorization, secrets, raw HTTP payload, claims, connection strings, or provider errors. Original request snapshot is not overwritten with full market-data history. |
| Holdings | `holdings_weights_snapshot_json`; requested tickers + original weights, `quantity=1`, `current_price=1` transport placeholders; Python receives actual market prices separately in `price_history`, not invented holding prices. `portfolio_id` is verified portfolio ownership, not client-selected tenant. |
| Market provenance | `market_data_source`, `market_data_as_of_reference`, `market_data_is_synthetic`; `daily_prices` + latest shared `YYYY-MM-DD`, `no_data`, `not_loaded`, or provider value. Real `DailyPriceRiskMarketDataProvider` emits `market_data_is_synthetic=false`; synthetic=true would be explicitly persisted and then rejected. Source prices are not relabeled. `market_data_as_of_reference` is not confused with `CreatedAtUtc`. |
| Confidence / horizon / value | `confidence_level`, `time_horizon`, `lookback_days`, `portfolio_value`, `risk_free_rate=.05`, `minimum_acceptable_return=.05`; risk `confidence [.90,1)`, time horizon `[1,252]`, lookback `[30,1260]`; simulation `confidence [.90,1)`, horizon `[1,1260]`, `numSimulations` separately in `SimulationResult`; FastAPI + app validation. `portfolio_value>0`. |
| Randomness | `random_seed`: requested explicit seed for pending/failed; actual `CalculationMetadata`/`actual_random_seed` on completed simulation; explicit `0`, positive, or generated actual `int32` non-negative; null for risk calculations and unseeded simulation until actual seed returned. |
| Result | `result_json` JSONB camelCase `RiskMetrics` or `SimulationResult`, null on failed; `warnings_json`, `validation_errors_json`, `failure_code`, `safe_error`. `Warnings`, `ValidationErrors`, `DurationMs`, `RandomSeed`, `EngineVersion`, `CalculationVersion`. `result_json` retains full precision output; no result is invented on failure. Safe `SafeError` is bounded + sensitive markers omitted; raw exception `ToString`, stack trace, secrets, raw provider payloads, raw market payloads, passwords, tokens, JWT, connection strings are not persisted. |
| Events | `AuditLogs` (`audit_logs`) rows sanitized by `EfCoreAuditStore.Sanitize`; `ActorUserId`, `OrganizationId`, `EntityType=RiskCalculation`, `EntityId`, `CorrelationId`, `TraceId`, safe `IP address` + `UserAgent`, UTC `OccurredAtUtc`. No raw payload audit. `PayloadJson` only safe metadata. |

### Required audit actions

- `risk.calculation.requested`
- `risk.calculation.completed`
- `risk.calculation.failed`
- `simulation.requested`
- `simulation.completed`
- `simulation.failed`

Every calculation `Add(calculation)` + `AddAudit(requested)` then `SaveChangesAsync`. Completed adds `MarkCompleted`, `AddAudit(completed)`, and `SaveChangesAsync`; simulation completed also `AddSimulationResult`. Failed calls `MarkFailed`, `AddAudit(failed)`, `SaveChangesAsync`. EF `SaveChangesAsync` saves persistence changes + audit in one `SaveChangesAsync` call (EF transaction per call); requested/terminal lifecycle events are separate saves. `EfCoreRiskCalculationRepository.AddAudit` calls `EfCoreAuditStore.Sanitize`. `AddSimulationResult` accepts `PortfolioRisk.Domain.SimulationResult`. No raw sensitive payloads are placed in audit `PayloadJson`. Requested payload `{}`; completed risk `{method}`, completed simulation `{actualRandomSeed}`; failed `{failureCode}`; simulation requested `{randomSeedPolicy}`. Authorization denials before a verified/tenant-approved calculation are handled safely by existing authorization middleware; no cross-tenant event is written.

### Audit payload rules

Only safe string metadata; no request body echo. `EfCoreAuditStore` removes `PayloadJson` if it contains `password`, `passwd`, `secret`, `token`, `refresh`, `jwt`, `authorization`, `connectionstring`, `connection_string`, `connection string`, `apikey`, `api_key`. Fields containing actual raw tickers/weights/prices are not in audit `PayloadJson`; they are only in `RiskCalculation.input_snapshot_json` / `holdings_weights_snapshot_json` when required for traceability. `SafePayload` keys + values are safe.

## `simulation_results`

`SimulationResult.Create` persists a separate domain result linked one-to-one to `RiskCalculation`. `RiskCalculation.result_json` also retains the exact returned API `SimulationResult`. Fields:

- `id`, `risk_calculation_id` FK cascade, `organization_id` FK + tenant query filter, `num_simulations`, `time_horizon`, `initial_value`, `created_at_utc` UTC.
- `final_values_json` JSONB `p5`, `p10`, `p25`, `p50`, `p75`, `p90`, `p95`.
- `var_dollar`, `cvar_dollar` (EF property `CVarDollar`), `probability_of_loss`, `expected_final_value`, `paths_sample_json`, `actual_random_seed`.
- `numSimulations`, `timeHorizon`, `initialValue`, `finalValues`, `varDollar`, `cvarDollar`, `probabilityOfLoss`, `expectedFinalValue`, `pathsSample`, `actualRandomSeed` are not alternate API output names; output names are those listed in `result_json`, while DB columns are snake_case.
- `CORRELATED_ARITHMETIC_NORMAL_V1`; **not conventional lognormal GBM**; `monte_carlo` risk-metrics fallback is separate. No Phase 4C cache or Phase 4D queue result transport.

### Indexes and relationships

`risk_calculations`: PK `id`; unique `request_id`; `organization_id`; `portfolio_id`; `input_snapshot_hash`; `created_at_utc`; `(organization_id,created_at_utc)`. `simulation_results`: PK `id`; unique `risk_calculation_id`; `organization_id`; `(organization_id,created_at_utc)`. `audit_logs` existing tenant/correlation/entity indexes are reused. FKs + query filters prevent cross-tenant reads/writes; database-level FKs are not substituted for verified membership + permission + portfolio ownership.

## Determinism, errors, and no synthetic data

- `input_snapshot_json`, `input_snapshot_hash`, `market_data_*`, holdings/weights, `random_seed`, `actual_random_seed`, `engine_version`, `calculation_version`, `duration_ms`, `warnings`, `validation_errors`, `correlation_id`, `trace_id`, request id, organization id, initiating user id, and timestamps support reproducibility/audit. Seed `0` is explicit, not missing. Same seed + identical NumPy version + market snapshot + inputs reproduce Python output; no-seed runs record generated actual seed.
- Failed records persist `failure_code`, safe `safe_error`, `validation_errors`, `warnings`, `duration_ms`, `status=failed`, `completed_at_utc`; output/simulation result are not added. Validation, insufficient data, not found, forbidden, Python validation/failed, insufficient data, cancellation, unavailable/timeout, and unknown failures are classified safe. No raw error from an unknown provider is returned.
- Market data source is actual provider source; as-of is actual aligned `market_data_as_of`, not calculation time. Synthetic flag is explicit. No synthetic market data is silently generated. `DailyPriceRiskMarketDataProvider` neither invokes FastAPI `MarketDataService._generate_synthetic_prices` nor `market_data_fallback_enabled`, nor creates missing prices/dates. Empty/invalid/insufficient/non-positive/synthetic data fails explicitly. `market_data_is_synthetic=true` would require explicit labeling and remains blocked from approved risk/simulation.
- FastAPI `RiskService`, `SimulationService`, Python `RiskEngineService`, `legacy_analytics_adapter`, `RiskEngineGrpcClient`, generated `RiskEngineService`, `RiskEngineService` formula contracts, `historical`, `parametric`, `monte_carlo`, `CORRELATED_ARITHMETIC_NORMAL_V1`, seeded output, `RandomSeed=0`, `RandomSeed` explicit presence, output camelCase, and `RiskMetrics`, `SimulationResult`, `SimulationDefaults`, `RiskRequest`, `SimulationRequest` remain. No formula corrections are applied.
