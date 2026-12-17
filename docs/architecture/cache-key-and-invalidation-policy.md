# Cache key and invalidation policy

## Scope + source of truth

Phase 4C applies only to ASP.NET Core risk + simulation acceleration. PostgreSQL source-of-truth + `RiskCalculation` + `SimulationResult` + `AuditLog` persistence remains required; Redis cache miss/error never skips calculation or audit. Cache keys are not PostgreSQL ids for calculation content; `RiskCalculation.RequestId`, `CorrelationId`, `TraceId`, `OrganizationId`, `PortfolioId`, `InitiatingUserId`, output + provenance are persisted per request. FastAPI `price_key`, `risk_key`, `simulation_key`, `prices`, `risk`, `sim`, `cache_*`, `cache_delete_pattern`, serialization, TTL are untouched. No original migrations or tables. Phase4D not started.

## `CacheKeyBuilder`

**Risk**
```text
portfolio-risk:v1:{organizationId}:{portfolioId}:{requestHash}
```
`organizationId` from verified `ITenantContext`, `portfolioId` optional verified `PortfolioId`, `Guid.Empty` when absent, `requestHash` lower-case SHA-256. `organizationId`, `portfolioId`, `requestHash`. 
**Simulation**
```text
portfolio-simulation:v1:{organizationId}:{portfolioId}:{requestHash}
```
**Market data**
```text
market-data:v1:{source}:{ticker}:{lookback}:{asOf}
```
Real key shape exactly; synthetic source is `source.synthetic`, real source is `source`, separate namespace. `source`,`ticker`,`lookback`,`asOf`. `Uri.EscapeDataString` escapes segment separators. Shared market data has no organization key; tenant-specific market provider must include tenant in `source`/tenant wrapper. **No collision through concatenation**, no raw request embedded. 
**Version** `v1`, `CacheSerializationOptions.CurrentSerializationVersion=1`. `CacheSerializationVersion`. Serialization key namespace + envelope version. **Request hash versioning** `CalculationVersion`, `EngineVersion`, `SimulationModel`, market source/version + `MarketDataContentHash`, serialization version does not accidentally reuse incompatible value. `CachePolicy.EngineVersion=1.0.0-phase2`. `CalculationVersion=legacy-python-1`. `EngineVersion`, `CalculationVersion`, `SimulationModel`. 
**Risk requestHash fields**
```text
OrganizationId
PortfolioId
Tickers                    caller order preserved, not sorted
Weights                    caller order preserved, decimal values
PortfolioValue
LookbackDays
Method                     historical | parametric | monte_carlo
ConfidenceLevel
TimeHorizon
RiskFreeRate               .05 in current Phase4B
MinimumAcceptableReturn    .05 in current Phase4B
MarketDataSource
MarketDataAsOfReference    MarketDataAsOf + source as-of/version
MarketDataAsOf
MarketDataIsSynthetic      false in approved real-data path; true would not reach Python and key includes it
MarketDataContentHash      SHA-256 canonical PriceHistory
MarketDataVersion          asOf + content hash
CalculationVersion
EngineVersion
HoldingsWeightsSnapshot    ticker + weight + quantity + currentPrice placeholders + tickers/weights; original snapshot or reference
Holdings                    as transported to Python; no invented market prices
PriceHistory                actual oldest→newest Prices + Dates per series, hashed in MarketDataContentHash
Currency                   USD
```
No field which can change `RiskMetrics`, `SimulationResult`, Python numeric output is omitted. `RiskMetrics.Var`, `CVaR`, `SharpeRatio`, `SortinoRatio`, `MaxDrawdown`, `AnnualizedReturn`, `AnnualizedVolatility`, `CorrelationMatrix`, `Tickers`, etc. are outputs derived from these inputs. `CorrelationId`, `TraceId`, `RequestId`, `InitiatingUserId`, `CreatedAtUtc`, `CompletedAtUtc`, `DurationMs`, `Warnings`, `ValidationErrors`, `ResultJson`, `FailureCode`, `SafeError`, `RandomSeedPolicy`, output `RandomSeed` handling as applicable. `Warnings`, `ValidationErrors`, `DurationMs`, `EngineVersion`, `CalculationVersion` output `CalculationMetadata`. `ConfidenceLevel`, `TimeHorizon`, `Method`, etc. 
**Simulation requestHash fields**
```text
All risk-cache inputs (where applicable; Method=monte_carlo)
NumSimulations
TimeHorizon
ConfidenceLevel
SimulationModel=CORRELATED_ARITHMETIC_NORMAL_V1
RandomSeedPolicy         generate_and_record | explicit
RandomSeed               null when unseeded; requested integer incl. 0 when explicit; actual random seed if a seeded-cache policy is explicitly enabled
CalculationVersion
EngineVersion
```
`RandomSeedPolicy` + `RandomSeed`. `RandomSeed=0`, explicit presence, `RandomSeed=null`, absent seed. `num_simulations`, `numSimulations`, `time_horizon`, `timeHorizon`, `confidence_level`, `confidenceLevel`, `random_seed`, `randomSeed`, `lookback_days`, `lookbackDays`, `portfolio_value`, `portfolioValue`, `risk_free_rate`, `riskFreeRate`, `minimum_acceptable_return`, `minimumAcceptableReturn`, `portfolio_id`, `portfolioId`, `organization_id`, `organizationId`. `SimulationRequest`, `RiskRequest`. 

## Canonical request hash
`JsonSerializer.SerializeToNode` + recursive object-key ordinal sort + array order preserved + camelCase + nulls + no omitted fields + canonical JSON + UTF-8 + `SHA256`. `DictionaryKeyPolicy`, `PropertyNamingPolicy`. **SHA-256**. Independently verified known `{"a":"x","b":1}`. Property insertion order does not matter; caller order in tickers + weights + price series does. `Sha256Canonical`. `InputSnapshotHash` for per-calculation audit remains SHA-256 of original `RiskRequest` / `SimulationRequest` snapshot, separate from cache `requestHash`; cache key does not replace `RiskCalculation.InputSnapshotHash`. `CalculationVersion`, `EngineVersion`, `SerializationVersion`. 

## TTL
- Risk `RiskCacheTtlSeconds=60` (`RiskCacheTtl=60`), simulation `SimulationCacheTtlSeconds=600`, market `MarketDataCacheTtlSeconds=300`. `CachePolicy`. 
- Redis `StringSetAsync` `expiry=TimeSpan`; no persistent key. `SET EX/PX`, `SET NX PX`. `RegistryTtlSeconds=3600` + key ttl; registry has explicit expiry, not indefinite. 
- `LockExpirySeconds=30`, bounded `LockWaitSeconds=10`, `LockPollIntervalMilliseconds=50`. Lock `SET NX PX`, expires; checked `LockReleaseAsync`. 
- `CachePolicy.Enabled`, `RiskCacheEnabled`, `SimulationCacheEnabled`, `CacheSeededSimulation`. 
- **Seeded simulation:** `RandomSeed` explicit `0`, positive, generated actual `RandomSeed` are never cached by default. `RandomSeedPolicy=explicit` bypasses cache unless `CachePolicy.CacheSeededSimulation=true`; `RandomSeedPolicy=generate_and_record` caches only already allowed unseeded results; `RandomSeedPolicy=explicit` + `RandomSeed` + exact key required when `CacheSeededSimulation=true`. **If seeded results are cached, exact `RandomSeed`, `RandomSeedPolicy`, `RandomSeed=0`, `CalculationVersion`, `EngineVersion`, `SimulationModel`, `MarketData`, holdings, `NumSimulations`, `ConfidenceLevel`, `TimeHorizon`, `RandomSeed` policy + all other inputs are keyed.** FastAPI seeded `RandomSeed` bypass unchanged. No seeded result cached unless explicitly required + documented here + `CacheSeededSimulation`. 

## Targeted invalidation triggers
- `PortfolioCreated` `CreateAsync`. 
- `PortfolioUpdated` `PatchAsync`, `ReplaceAsync`, `Patch`, `Replace`, metadata + holdings updates. 
- `PortfolioDeleted`. 
- `HoldingAdded`, `HoldingUpdated`, `HoldingRemoved`, `ReplaceHoldings`, `RemoveHolding`, `AddHolding`, `PatchHolding`. 
- `HoldingRemoved` unknown-holding case remains legacy successful + no output change; invalidation failure is safe. 
- `MarketDataChanged` `CacheInvalidation.InvalidateMarketDataAsync(source,ticker,lookback,asOf,isSynthetic?,ct)`. `RemoveAsync(exact market-data key)`. Relevant source/as-of/content changes produce new `MarketDataContentHash` + `MarketDataVersion` key even before explicit removal. No market-data ingestion redesign. 
- Invalidation runs **after successful `SaveChangesAsync`**. No invalidation on permission denial, validation failure, cross-tenant denial, not found, uncommitted source-of-truth, calculation-only failure. 
- Portfolio/holding mutation handlers are `PortfolioApplicationService.CreateAsync`, `ReplaceAsync`, `PatchAsync`, `DeleteAsync`, `AddHoldingAsync`, `PatchHoldingAsync`, `RemoveHoldingAsync`. No client tenant id; `RequirePermissionAsync` uses verified `OrganizationId`,`UserId`, persisted permission. `portfolio.Write`, `portfolio.Delete`, `portfolio.Read` policy names in HTTP are actual `portfolio.write`,`portfolio.delete`,`portfolio.read`. 
**Implementation**
`InvalidatePortfolioAsync(organizationId,portfolioId,cancellationToken)`.
```text
for namespace in [portfolio-risk, portfolio-simulation]:
  registry = cache-index:v1:{namespace}:{organizationId}:{portfolioId}
  keys = SMEMBERS registry
  DEL exact keys...
  DEL registry
```
Only registered keys for matching `keyNamespace`, `organizationId`, `portfolioId`. Registry `SETADD` key on cache write. `RemoveAsync` `DEL exact key` + `SREM`. `KeyDeleteAsync`. No `KEYS`, `SCAN`, `SCAN pattern`, `FLUSH`, broad `*`, `cache_delete_pattern`. No pattern deletion. Production `FastAPI cache_delete_pattern` not called. 
**Invalidation failure** logs + `CacheErrors` + `CacheInvalidations` metrics appropriately; never turns committed mutation into failure; no queue/outbox. **TTL** + changed requestHash + versioned key + restart-cold-cache bounds staleness. 
**No invalidation of `market-data` on portfolio changes**; portfolio invalidation removes portfolio risk/simulation keys; market data source changes use `InvalidateMarketDataAsync`. 

## Serialization versioning
```json
{
  "serializationVersion": 1,
  "createdAtUtc": "...UTC...",
  "value": { }
}
```
Output camelCase + `RiskMetrics`, `SimulationResult`, `RiskCalculationEngineResponse`, `SimulationEngineResponse`, `CalculationMetadata`, `PercentileResult`, `FinalValues`, `SampledPaths`, `PathsSample`, `CorrelationMatrix`, `ValidationErrors`, `Warnings`, `RandomSeed`, `ActualRandomSeed`. 
Unknown version, malformed JSON, incompatible shape, serialization failure => cache miss; never deserialize into incomplete result. `CacheSerializationOptions`, `CacheEnvelope`. No `TypeNameHandling`, arbitrary CLR type deserialization, secrets, JWT, raw claims, raw payloads. 

## Observability + safe logging
Metric names + safe `TagList` fields listed in `phase4c-cache-decisions.md`. No key/tenant/payload/secret/JWT metric tags. `CacheErrors`, `CacheMisses`, `CacheHits`, `CacheInvalidations`, `CacheSerializationFailures`, `LockAcquisitions`, `LockContentions`, `LockFailures`, `LockExpiry`, `SerializationFailures`, `CacheSerializationFailures`. 
Structured logs contain `Event`, `Operation`, `ExceptionType`; no `key`, `CacheKey`, `Payload`, `Exception.Message`, `RedisValue`, `JWT`, `password`, `secret`, `ConnectionString`, raw request, raw response, organization id, portfolio id, user id. Cache failures are `LogWarning`, calculation correctness unaffected. 

## Rollback
Set `Cache:Enabled=false`, or `Cache:RiskCacheEnabled=false`, `Cache:SimulationCacheEnabled=false`; no cache reads/writes. Existing Redis cache entries can expire; optional exact targeted `RemoveAsync` / `InvalidatePortfolioAsync`; **no need for `FLUSHALL`, `KEYS`, `SCAN`, or `FLUSHDB`.** No FastAPI changes to roll back. No migration to reverse. 
**Phase 4D has not started.**
