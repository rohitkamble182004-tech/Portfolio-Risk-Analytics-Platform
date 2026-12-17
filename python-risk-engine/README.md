# PortfolioRisk Python gRPC Risk Engine

Internal calculation-only service for `risk.v1.RiskEngineService`. It **wraps**, does not rewrite, `backend/app/analytics/*`. No FastAPI routes, authentication, tenant authorization, database access, Redis, RabbitMQ, cache invalidation, or public exposure is added.

## Contract

Versioned source: `contracts/proto/risk/v1/risk.proto`, protobuf package `risk.v1`, contract version `1`. C# namespace `PortfolioRisk.RiskGrpc.V1`.

Methods:
- `CalculateRisk`
- `RunMonteCarlo`
- `CalculateVolatilityMetrics`
- `CalculateCovariance`
- `CalculateDrawdown`
- `CheckEngineHealth`
- standard `grpc.health.v1.Health`

No `RunStressTest`, optimizer, recommendation, JWT, or LLM methods in Phase 2.

Every response carries `CalculationMetadata`: `request_id`, `correlation_id`, `engine_version`, `calculation_version`, `simulation_model`, `duration_ms`, `warnings`, `validation_errors`. `EngineHealthResponse` returns `engine_version`, component probes, `correlation_id`, `warnings`. `organization_id` is opaque trace context only. **No JWT is accepted.**

### Compatibility
- `CalculateRisk.method=HISTORICAL` calls existing historical VaR/CVaR.
- `CalculateRisk.method=PARAMETRIC` calls existing `parametric_var` + `parametric_cvar`, `ewma_covariance`.
- `CalculateRisk.method=MONTE_CARLO` preserves legacy fallback: **historical VaR/CVaR**, `sample_covariance`, `historical` auxiliary metrics; it does **not** call `run_simulation`. Use `RunMonteCarlo` for actual seeded current-model Monte Carlo. The `monte_carlo` label mismatch is preserved, not “fixed.”
- `RunMonteCarlo` calls existing `run_simulation`, `simulation_summary`, `sample_paths`.
- `simulation_model=CORRELATED_ARITHMETIC_NORMAL_V1`. Current model is **correlated arithmetic-normal simple-return simulation followed by arithmetic compounding**, not conventional lognormal GBM. No formula changes.
- Calculation version defaults to `legacy-python-1` when `RiskInputBase.calculation_version` is empty. Engine version `1.0.0-phase2`.
- Validation errors are explicit; invalid values are not silently converted to `0`, `null`, or dropped. Legacy calculations still receive already validated data; known output sanitization in existing Python remains unchanged.
- Historical inputs are oldest→newest positive finite prices; matching series lengths; unique tickers; non-empty holdings; finite weights. Required observations are checked. Confidence `(0,1)`; horizon/lookback positive; `num_simulations` positive; `portfolio_value` finite `>0`. Weights are re-normalized by existing `_align_weights`; no shorts/leverage/FX/stress/optimizer work in Phase 2.
- `RunMonteCarlo.random_seed` uses proto3 explicit presence. Seed `0` is valid. No seed generates an `int32`-range seed and returns `actual_random_seed`. Seeded requests are not cached. No seed does not imply `seed=0`.
- `CORRELATED_ARITHMETIC_NORMAL_V1`. 
- Errors: `INVALID_ARGUMENT`, `FAILED_PRECONDITION`, `NOT_FOUND`, `RESOURCE_EXHAUSTED`, `DEADLINE_EXCEEDED`, `INTERNAL`. Unexpected exception details stay in internal logs; callers receive safe status text.
- `asyncio.to_thread` prevents event-loop blocking; **cancellation of an already-running NumPy thread cannot be guaranteed**; gRPC deadline can end client waiting but cannot prove numerical work stopped.

## Regenerate protobuf
CI can run from repo root:
```bash
python -m grpc_tools.protoc \
  -Icontracts/proto contracts/proto/risk/v1/risk.proto \
  --python_out=python-risk-engine/app/generated \
  --grpc_python_out=python-risk-engine/app/generated
```
Adjust generated import `risk.v1`→`app.generated.risk.v1`, or add `app/generated` to `PYTHONPATH`; checked-in generated output already has the repo-local import. The local Windows sandbox could not execute `grpc_tools._protoc_compiler`; generated output was produced in a Linux `python:3.12-slim` Docker `grpcio-tools` container in verification. `protoc-gen-grpc_python` is not called by runtime.

## Run locally
```powershell
pip install -r python-risk-engine/requirements.txt
$env:PYTHONPATH="python-risk-engine"
$env:RISK_ENGINE_GRPC_PORT="50051"
python -m app.grpc_server
```
Repo root must contain `backend/app/analytics`. Backend FastAPI remains unchanged. 

### Environment (`python-risk-engine/.env.example`)
`RISK_ENGINE_GRPC_PORT`, `RISK_ENGINE_LOG_LEVEL`, `RISK_ENGINE_ENVIRONMENT`, `RISK_ENGINE_ENABLE_REFLECTION`, `RISK_ENGINE_BIND_HOST`, `RISK_ENGINE_MAX_RECEIVE_MESSAGE_BYTES`, `RISK_ENGINE_SHUTDOWN_GRACE_SECONDS`. No secrets in this phase.

## Security / deployment
Bind internal network only; no `ports` publication in production. Use mTLS/service mesh or network policy when available; Phase 2 uses insecure gRPC **only on trusted internal network**. Do not forward caller JWTs. Limit message size, simulation counts, CPU/memory, concurrency, timeouts at caller. `RISK_ENGINE_ENABLE_REFLECTION=false` by default. Container is non-root.

## Tests
```powershell
cd python-risk-engine
python -m pytest tests -v
```
Tests are deterministic; no network. **Golden tests pin current output, not financial correctness.**
