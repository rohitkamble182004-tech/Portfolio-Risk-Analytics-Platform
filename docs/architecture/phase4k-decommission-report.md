# Phase 4K Decommission Report

**Approval Date**: 2026-12-13  
**Option**: Phase 4K Option 2 — Permanent FastAPI retirement  
**Status**: Code decommission complete. **Native runtime acceptance is VERIFIED** (Phase 4K-R3, 2026-12-13). Full `docker-compose.phase2.yml` execution was not repeated; remaining caveats are listed in Phase 4K-R3.  
**Revision**: Phase 4K-R3 — native runtime verification added (supersedes the R2 runtime-status gap; R2 code/archive/test findings are retained)  
**Test state**: .NET **191/192** with warm Redis; the 30 formerly Docker-blocked tests are **51/51 green** (one cache-sensitive integration test; Section B).

---

## Summary

Per Phase 4K Option 2 (approved 2026-12-13), FastAPI has been retired from the active runtime path. The frontend no longer resolves to FastAPI under any flag, and the legacy FastAPI service has been removed from the backend support Compose file. The primary runtime pathway is ASP.NET Core (`src/PortfolioRisk.*`) plus the Python gRPC risk engine (`python-risk-engine/`).

This revision combines the R2 code/test closure with the R3 native runtime verification. The R2 findings were:

- The full running Compose stack was **not** started with FastAPI absent at R2 (Docker daemon unavailable).
- At R2, health checks, async simulation, event consumption, persistence rows, idempotency, DLQ emptiness, and frontend end-to-end were **not** observed post-removal. They were observed on the native stack in R3.
- The FastAPI source is **not** fully removed from the working tree: `backend/app/` still exists, and `backend/app_fastapi_archive/` is an **untracked copy**.
- The R2 .NET suite completed with exact reported counts; it did **not** yield "189 passed." The previously Docker-blocked projects were re-run successfully in R3.

### Phase 4K-R3 update (2026-12-13)

Docker became available after R2. The runtime gap was closed **on the native stack**, not by re-running the full Compose file:

- PostgreSQL 18.1 (native, `portfolio_risk_dotnet`), Redis 7, RabbitMQ 4-management, the .NET worker, the .NET API, Next.js, and the Python gRPC engine were all running together.
- `/health/ready-phase4e` returned **200 Healthy** with `postgresql`, `redis`, `rabbitmq`, `worker`, `outbox_publisher`, and `python_risk_engine` all Healthy.
- The async simulation lifecycle was observed end to end: **202 Accepted → queued → processing → completed**, with `SimulationCompletedEvent` consumed, all expected persistence rows created, duplicate `Idempotency-Key` submissions producing **zero** new rows, and both DLQs remaining empty.
- The real `/simulation` page completed a run in Chrome with zero HTTP or console errors.
- The two runtime fixes noted below are included: CORS now allows `Authorization`/`X-Client`, and the VaR request now forwards `portfolio_id` so new `risk_history` rows are scoped to the portfolio.

The R2 text below is retained for the code/archive/test history. Statements that runtime was unverified are historical and are superseded by **Phase 4K-R3**.

---

## What Was Removed / Changed

### Frontend

- **`frontend/.env.local`**: Removed the FastAPI rollback variables (`NEXT_PUBLIC_USE_FASTAPI_ROLLBACK`, `NEXT_PUBLIC_FASTAPI_API_URL`). The only active variable is `NEXT_PUBLIC_API_URL=http://localhost:5280/api/v1`; `NEXT_PUBLIC_API_BASE_URL` is present but commented out.
- **`frontend/services/apiClient.ts`**: Removed the `USE_FASTAPI_ROLLBACK` constant, the `FASTAPI_BASE_URL` constant, and the `truthyFlag` utility. Base-URL resolution unconditionally targets the ASP.NET Core API.
- **`frontend/__tests__/phase4f/Phase4f.test.tsx`**: Removed the "rewrites to FastAPI when rollback flag is on" test. Re-observed in R2: **12 passed / 12 total**.

### Deployment (Compose)

- **`backend/docker-compose.yml`**: Removed the FastAPI `app` service (uvicorn on port 8000). The file now defines only `db` (PostgreSQL) and `redis`. This file is support/legacy infrastructure only; it does **not** govern the full running stack.
- No FastAPI service, `uvicorn`, or port `8000` remains in any active Compose file (see Section D).

### Backend / Archive — honest state

- **`backend/app/` still exists** in the working tree and remains tracked by git (64 tracked files). It was **not** deleted.
- **`backend/app_fastapi_archive/`** is a **copy** of the FastAPI tree. It is **not tracked by git** (0 tracked files). It is not deployed and not started.
- **`backend/Dockerfile`** was **not** modified in R2. It still contains a FastAPI final stage (`COPY app/`, `EXPOSE 8000`, `uvicorn app.main:app`) and a test stage (`pytest app/tests`). This Dockerfile is **not** referenced by the running stack (`docker-compose.phase2.yml`); it is referenced only by the test-only `backend/docker-compose.test.yml` (`app_test` service).
- **`backend/pyproject.toml`**: Added `testpaths = ["app/tests"]` and `norecursedirs = [..., "app_fastapi_archive", ...]` so the archive can never be collected as live tests (see Section E).

---

## Phase 4K-R2: Honest Closure

### A. Phase 6 — Runtime Verification Status (R2 historical)

> **Historical R2 state:** Docker was unavailable at the time, so the stack was not started with FastAPI absent. This gap was subsequently closed on the native stack in Phase 4K-R3.

Observed Docker failure during the R2 stack startup:

```
unable to get image 'postgres:15': failed to connect to the docker API at
npipe:////./pipe/dockerDesktopLinuxEngine; check if the path is correct and if
the daemon is running: open //./pipe/dockerDesktopLinuxEngine: The system cannot
find the file specified.
```

At R2 the following were **unproven** and were not read as verified: `/health/live`, `/health/ready-phase4e`, async `POST /api/v1/portfolios/{portfolioId}/simulations` lifecycle (202 → queued → processing → completed), `SimulationCompletedEvent` consumption via the outbox, RiskHistory/RiskLimitBreach/audit/idempotency persistence rows, duplicate-submission no-op behavior, DLQ emptiness (`commands.dlq`, `events.dlq`), and frontend end-to-end with zero failed API calls. **All of these were observed in Phase 4K-R3.**

### B. .NET Test Suite — R2 Blocked, R3 Re-run

**NU1903 resolution (feasible, applied).** The advisory `NU1903` (`Microsoft.Bcl.Cryptography` 10.0.2, GHSA-jhxf-6qff-p2jg) blocked restore for five test projects because `TreatWarningsAsErrors=true`. It was resolved by pinning the transitive package to a fixed version in `tests/Directory.Packages.props`:

```xml
<PackageVersion Include="Microsoft.Bcl.Cryptography" Version="10.0.16" />
```

This mirrors the existing pin already present in `src/Directory.Packages.props`. After the pin, `dotnet restore PortfolioRisk.Tests.sln` restored all 7 test projects with no NU1903 error.

**R2 run (Docker unavailable):** `dotnet test PortfolioRisk.Tests.sln --no-restore` completed all 7 projects.

| Project | Total | Passed | Failed | Notes |
|---|---:|---:|---:|---|
| PortfolioRisk.Domain.Tests | 9 | 9 | 0 | |
| PortfolioRisk.Application.Tests | 60 | 60 | 0 | |
| PortfolioRisk.ContractTests | 17 | 17 | 0 | |
| PortfolioRisk.Infrastructure.Tests | 34 | 13 | 21 | 21 failures = `DockerUnavailableException` (Testcontainers) |
| PortfolioRisk.WorkerTests | 17 | 8 | 9 | 9 failures = `DockerUnavailableException` (Testcontainers) |
| PortfolioRisk.ArchitectureTests | 21 | 21 | 0 | includes the 3 Phase 4K guards (Section C) |
| PortfolioRisk.Api.IntegrationTests | 34 | 34 | 0 | |
| **Total** | **192** | **162** | **30** | 30 failures are **all** Docker/Testcontainers |

- **192 tests** = the prior **189** + **3** new Phase 4K architecture guards.
- **162 passed.**
- **30 failed**, and every failure is `DotNet.Testcontainers.Builders.DockerUnavailableException` (`Failed to connect to Docker endpoint at 'npipe://./pipe/docker_engine'`). There were **0 non-Docker failures**.
- At R2, Infrastructure.Tests (21 failures) and WorkerTests (9 failures) were **not verified** because Docker was unavailable. They were re-run in R3 below.
- **The "189 passed" result is explicitly NOT claimed.** The R2 full suite did not pass end-to-end in that environment.

**R3 re-run (Docker available, same 192 tests):**

| Project | Total | Passed | Failed | Notes |
|---|---:|---:|---:|---|
| PortfolioRisk.Domain.Tests | 9 | 9 | 0 | |
| PortfolioRisk.Application.Tests | 60 | 60 | 0 | |
| PortfolioRisk.ContractTests | 17 | 17 | 0 | |
| PortfolioRisk.Infrastructure.Tests | 34 | **34** | 0 | all 21 formerly Docker-blocked tests pass |
| PortfolioRisk.WorkerTests | 17 | **17** | 0 | all 9 formerly Docker-blocked tests pass |
| PortfolioRisk.ArchitectureTests | 21 | 21 | 0 | 3 Phase 4K guards pass |
| PortfolioRisk.Api.IntegrationTests | 34 | 33 | 1 | one cache-sensitive test; see below |
| **Total** | **192** | **191** | **1** | 0 Docker/Testcontainers failures |

- The 30 tests that previously failed on Docker/Testcontainers are now **51/51 green** (Infrastructure.Tests 34/34, WorkerTests 17/17).
- The one remaining failure is
  `Phase4bRiskOrchestrationApiTests.Simulation_random_seed_absent_and_explicit_null_are_distinct_from_zero_and_camelCase_dto_names_work`,
  at `engine.SimulationRequests.Single()` (`Sequence contains no elements`).
  **Root cause:** with Redis available, the second identical unseeded sync simulation request is served from the simulation cache, so the fake engine is not invoked. The test assumes a cold cache.
  Evidence: the same test passes **1/1** when the test process is pointed at an unused Redis endpoint (`REDIS_URL=redis://localhost:6399/0`), forcing the cache-unavailable fallback.
  This is a test-isolation assumption, not an analytics or runtime regression; R2 passed it only because Redis was down.
- No test was modified to force a green run, and no analytics, gRPC, or migration behavior was changed.

### C. Architecture Guards — Proven to Run

- **Exists**: `tests/PortfolioRisk.ArchitectureTests/Phase4kFastAPIDecommissionTests.cs`.
- **In the solution**: `PortfolioRisk.ArchitectureTests` is referenced in `tests/PortfolioRisk.Tests.sln` (project GUID `{E24B5170-CDE4-47E6-8B96-531A0913678D}`).
- **References needed projects**: `PortfolioRisk.ArchitectureTests.csproj` references `PortfolioRisk.Api`, `PortfolioRisk.Application`, `PortfolioRisk.Domain`, `PortfolioRisk.Infrastructure`, and `PortfolioRisk.RiskGrpc`.

**Command run:**

```
dotnet test tests/PortfolioRisk.ArchitectureTests --no-restore
```

**Result:** `Test Run Successful. Total tests: 21, Passed: 21, Failed: 0.`

The 3 Phase 4K guards specifically:

```
Passed PortfolioRisk.ArchitectureTests.Phase4kFastAPIDecommissionTests.No_frontend_source_references_FastAPI_rollback_flag_or_base_URL
Passed PortfolioRisk.ArchitectureTests.Phase4kFastAPIDecommissionTests.No_ASPNETCore_or_Worker_source_references_FastAPI_endpoints
Passed PortfolioRisk.ArchitectureTests.Phase4kFastAPIDecommissionTests.Synchronous_endpoint_exists_matching_Phase3_decision
```

Guard intent (as implemented):
1. **No frontend FastAPI rollback/base-URL identifiers** in `.env.local` or `.ts/.tsx/.js` source (scanning from a deterministically located repo root; build artifacts excluded).
2. **No FastAPI route literal** (`/simulation/run`) in `PortfolioRisk.Api` `.cs` source and no `FastAPI` string in `PortfolioRisk.Worker` `.cs` source.
3. **Synchronous endpoint retained**: class route `SimulationController` = `api/v{version:apiVersion}/simulation`, and `Run` carries a single `POST` HTTP method attribute with template `run` (Phase 3 decision).

> Note: an earlier draft of this guard file failed to compile (wrong `RouteAttribute` namespace, missing `System.Reflection`, and a method-level `RouteAttribute` lookup that does not exist). The guards above were corrected and are the ones actually executed.

### D. Compose Ambiguity — Resolved

- **`docker-compose.phase2.yml` governs the full running stack.** Services: `portfolio-risk-api`, `portfolio-risk-engine`, `postgres`, `redis`, `rabbitmq`, `portfolio-risk-worker`. It builds the .NET API/Worker images and the Python gRPC engine image; it never builds or runs FastAPI.
- **`backend/docker-compose.yml` is support/legacy infrastructure only.** Services: `db`, `redis`.
- **`backend/docker-compose.test.yml` is test-only.** It defines `db_test` and `app_test`; `app_test` builds `backend/Dockerfile` and runs `pytest -v`. It is not part of the running stack.

**Grep proof across all active Compose files:**

```
$ grep -rniE "fastapi|uvicorn|8000" docker-compose.phase2.yml backend/docker-compose.yml backend/docker-compose.test.yml
(no output; exit code 1 = no matches)
```

**Caveat (disclosed, not hidden):** the test-only `backend/Dockerfile` referenced by `backend/docker-compose.test.yml` still contains `COPY app/`, `EXPOSE 8000`, and `uvicorn app.main:app`. It is **not** used by `docker-compose.phase2.yml`. Removing or rewriting that legacy Dockerfile is a follow-up decision, not part of R2.

### E. Archive Semantics — Stated Honestly

- **Excluded from builds:** `backend/Dockerfile` copies only `app/` (`COPY app/ ./app/` and `COPY --chown=appuser:appuser app/ ./app/`). `app_fastapi_archive/` is never copied into any image.
- **Excluded from imports:** a repository-wide search finds **no** reference to `app_fastapi_archive` outside the archive itself.
- **Excluded from pytest collection:** after adding `testpaths = ["app/tests"]` and `norecursedirs = ["app_fastapi_archive", ...]`, running `pytest --collect-only -q` from `backend/` collects **184 tests, 0 archive paths**. Running `pytest -q` from `backend/` yields **184 passed, 9 warnings**. (Before the exclusion, collection from `backend/` reached the archive and produced 5 `import file mismatch` errors — this is why the explicit exclusion was added.)
- **Recovery requires restoring from version control:** the tracked source of truth is `backend/app/` (64 git-tracked files). The `backend/app_fastapi_archive/` directory is an **untracked working-tree copy (0 tracked files)** and cannot itself be recovered from git; recovery must come from the tracked `backend/app/` history.
- **Not deployed and not started:** the running stack (`docker-compose.phase2.yml`) contains no FastAPI service. At R2, FastAPI was not started because Docker was unavailable; in R3 the verified native stack also runs no FastAPI service.

---

## Phase 4K-R3 — Native Runtime Verification (2026-12-13)

### Environment

| Component | State |
|---|---|
| PostgreSQL | **Native PostgreSQL 18.1** on `::1:5432`; database `portfolio_risk_dotnet`; data directory `C:/Program Files/PostgreSQL/18/data` |
| Redis | Docker `redis:7` container `risklens-redis`, host `6379` |
| RabbitMQ | Docker `rabbitmq:4-management` container `risklens-rabbitmq`, host `5672`, management `15672` |
| Worker | `dotnet run --project PortfolioRisk.Worker` as a native process |
| API | .NET API on `5280` |
| Frontend | Next.js dev server on `3000` |
| Risk engine | Python gRPC on `50051` |

**Database ambiguity resolved.** The legacy Docker `portfolio_db` container was stopped and its restart policy set to `no`; the data volume was left in place. Native PostgreSQL is the only active `5432` stack member. The API still reports `/health/postgresql` **200 Healthy**, `current_database() = portfolio_risk_dotnet`, `inet_server_addr() = ::1`, and the native data directory. The legacy `portfolio_risk` database was not modified.

### Health — all green

| Endpoint | HTTP | Status / checks |
|---|---:|---|
| `/health/live` | 200 | `Healthy` (process liveness) |
| `/health/postgresql` | 200 | `postgresql=Healthy` |
| `/health/redis` | 200 | `redis=Healthy` |
| `/health/cache` | 200 | `redis=Healthy` |
| `/health/rabbitmq` | 200 | `rabbitmq=Healthy`; topology reachable |
| `/health/worker` | 200 | `worker=Healthy`; required consumers registered |
| `/health/outbox` | 200 | `outbox_publisher=Healthy`; 0 pending, 0 retry, 0 dead-lettered, 0 expired claims |
| `/health/ready` | 200 | `python_risk_engine=Healthy` |
| `/health/ready-phase4e` | 200 | **all six checks Healthy**: `postgresql`, `redis`, `rabbitmq`, `worker`, `outbox_publisher`, `python_risk_engine` |

RabbitMQ topology after the worker connected:

| Queue | Messages | Consumers |
|---|---:|---:|
| `portfolio-risk.simulation` | 0 | 1 |
| `portfolio-risk.simulation-completed` | 0 | 1 |
| `portfolio-risk.risk-limits` | 0 | 1 |
| `portfolio-risk.commands.dlq` | **0** | 0 |
| `portfolio-risk.events.dlq` | **0** | 0 |

### Async simulation lifecycle — observed

Controlled API probe (camelCase request matching the frontend contract):

- `POST /api/v1/portfolios/982b1be2-1569-484a-a21c-1a451bff5c17/simulations` → **202 Accepted**, status `queued`, `idempotencyReplay=false`.
- Status polling observed `queued → processing → completed`, `attemptCount=1`, no failure code.
- `GET /api/v1/simulations/{id}` → **200**, status `completed`.
- Parameters were persisted as submitted: **2,000 simulations**, **21-day horizon**, portfolio value **$73,370.828**, seed **20261213**.
- Result: `varDollar=5589.3238`, `cvarDollar=6934.8511`, `probabilityOfLoss=0.462`, `expectedFinalValue=73795.5758`, percentiles `p5=67781.50`, `p50=73741.58`, `p95=79790.30`.

Persistence evidence for that run:

| Row | Observed |
|---|---|
| `simulation_jobs` | `fed6a3c5-3196-41c4-a997-7ba8ac84924e`, `completed`, `attempt_count=1`, seed `20261213` |
| `risk_calculations` | `bda61623-76bd-4076-9780-1ced61713745`, type `simulation`, status `completed`, horizon `21`, lookback `252` |
| `simulation_results` | `dbfa3f53-8f72-4d11-a098-ec52dd704c34`, `num_simulations=2000`, `var_dollar=5589.3238`, `cvar_dollar=6934.8511` |
| `risk_history` | `bd1098f8-340f-47b7-ba55-db658f682ce1`, scoped to portfolio `982b1be2-…`, linked to the calculation and result |
| `audit_logs` | six rows, including `simulation.job.created`, `simulation.requested`, `risk.history.recorded`, `simulation.completed`, `simulation.job.completed`, `simulation.completed.observed` |
| `outbox_messages` | `RunMonteCarloSimulationCommand` **published**; `SimulationCompletedEvent` **published** |

`SimulationCompletedEvent` was consumed: the worker wrote the idempotency receipt
`simulation.completed.observed:fed6a3c5-3196-41c4-a997-7ba8ac84924e:…` and the
`simulation.completed.observed` audit row.

### Idempotency and DLQ — observed

- Submitting the same `Idempotency-Key` a second time returned **202** with the **same**
  `simulationId` and `idempotencyReplay=true`.
- Row-count deltas between the first and duplicate submission were **all zero**:
  `simulation_jobs 0`, `simulation_results 0`, `risk_calculations 0`,
  `risk_history 0`, `audit_logs 0`, `idempotency_records 0`, `outbox_messages 0`.
- Both DLQs remained **empty** after processing.

### Redis latency — observed

With Redis unreachable, cold risk calls had taken roughly **17–31 s** while the cache layer timed out. With Redis healthy:

| Call | Latency |
|---|---:|
| Risk call 1 | **0.471 s** |
| Risk call 2 | **0.311 s** |

VaR/CVaR values were unchanged (`varPct=0.01757542742014285`, `cvarPct=0.02305477270410982`), confirming a cache/latency improvement rather than an analytics change.

### Browser and functional verification — observed

- JWT auth: login **200** with a token, `/api/v1/auth/me` **200**
  (`admin@risklens.local`, `OrganizationOwner`), authenticated `/api/v1/portfolios`
  **200**, anonymous portfolios **401**.
- Demo portfolio: 3 holdings (AAPL/MSFT/NVDA), market value **$73,370.83**.
- Login stored `localStorage["risklens_token"]` (1,460 chars) and redirected to `/`.
- All eight routes loaded with the token and **0 HTTP 401/500, 0 network failures, 0 console errors**:
  `/`, `/portfolio`, `/simulation`, `/risk/var?id=…`, `/risk-history`, `/risk-limits`, `/risk/stress`, `/settings`.
- `/risk/var` rendered **VaR 95% $1.29K / 1.76%** and **CVaR 95% $1.69K / 2.31%** from the gRPC engine.
- `/risk-history` returned **200** and rendered the history table; `/risk-limits`
  returned **200** with both limits and breaches tables loading cleanly.
- `/simulation` completed a real run in Chrome in about **2 s**:
  **1,000 paths**, **252d** horizon, Expected Value **$81.08K**, Median **$79.8K**,
  VaR 95% **-$13.68K**, P5 **$59.69K**, P95 **$108.44K**, Probability of Loss **32.4%**;
  API trail `202` create → `200` status → `200` result; **0 HTTP/console errors**.

### Runtime fixes included in R3

1. **CORS preflight** — ASP.NET Core CORS now allows `Authorization` and `X-Client`.
   Preflight returned **204** with both headers present. Without this, the browser could
   not call the API with a bearer token / client header.
2. **Risk history scoping** — the VaR request previously omitted `portfolio_id`, so
   `risk_history` rows were written with `portfolio_id = NULL` and `/risk-history`
   appeared empty. `RiskRequest` / `riskApi.getMetrics` now forwards `portfolio_id`;
   new history rows are scoped and the page renders them. The backend already accepted
   and validated the field; no migration or analytics logic was changed.

No Python analytics, gRPC behavior, or existing migrations were changed.

### Remaining caveats

- The full `docker-compose.phase2.yml` stack was **not** re-run; verification used the
  native stack plus Docker only for Redis and RabbitMQ.
- The 30 Docker/Testcontainers tests now pass **51/51**. The full suite is **191/192**
  with default warm Redis; the one failure is the cache-sensitive integration test
  described in Section B, which passes 1/1 when the cache is unavailable.
- `backend/app/` and the untracked `backend/app_fastapi_archive/` still exist as described
  in Sections D–E.

---

## Residual Risk

Native runtime acceptance is verified. The remaining items are deployment/test coverage caveats, not observed runtime failures:

1. **Full `docker-compose.phase2.yml` stack was not re-run.** Verification used native PostgreSQL, native worker/API/frontend/gRPC, and Docker only for Redis and RabbitMQ. Compose remains a packaging path whose full-file execution is still unverified.
2. **The .NET suite is 191/192 with warm Redis.** All 30 previously Docker-blocked tests now pass (51/51 across the two projects). The one remaining failure is `Phase4b…Simulation_random_seed…`, which assumes a cold simulation cache; the second identical unseeded request is correctly served from Redis and the fake engine is not invoked. The same test passes 1/1 when Redis is pointed at an unused port. This is test isolation, not a runtime or analytics failure.
3. **FastAPI code remains on disk.** `backend/app/` is still present and tracked; `backend/app_fastapi_archive/` is an untracked copy. `backend/Dockerfile` still carries a FastAPI final stage used by the test Compose file. The verified running stack does not use any of it, but "FastAPI fully gone from the repository" is **not** an accurate claim.
4. **Recovery depends on git history of `backend/app/`**, because the archive copy is untracked.
5. **Docker desktop container state is local.** `risklens-redis` and `risklens-rabbitmq` were started for verification. The legacy `portfolio_db` container is stopped with restart policy `no`; its data volume is retained.

---

## Execution Gates — Observed Results

### Phase 4K-R2 gates

| Gate | Command | Observed result |
|---|---|---|
| Python gRPC | `cd python-risk-engine && ../backend/venv/Scripts/python.exe -m pytest tests -q` | **70 passed** |
| .NET build | `cd src && dotnet build PortfolioRisk.sln --no-restore -warnaserror` | **0 warnings, 0 errors** |
| .NET tests (full) | `cd tests && dotnet test PortfolioRisk.Tests.sln --no-restore` | **192 total, 162 passed, 30 failed (all Docker/Testcontainers), 0 non-Docker failures** |
| Architecture guards | `dotnet test tests/PortfolioRisk.ArchitectureTests --no-restore` | **21 passed / 21 total (3 Phase 4K guards passed)** |
| Frontend build | `cd frontend && npm run build` | **succeeds** |
| Frontend Phase4F | `npx jest __tests__/phase4f/Phase4f.test.tsx` | **12 passed / 12 total** |

### Phase 4K-R3 gates

| Gate | Observed result |
|---|---|
| Native health | `/health/ready-phase4e` **200 Healthy**; all six sub-checks Healthy |
| Async simulation | `POST …/simulations` **202** → `queued` → `processing` → **completed**; result returned |
| Event consumption | `SimulationCompletedEvent` published and consumed; observed receipt + audit row |
| Persistence | `simulation_jobs`, `simulation_results`, `risk_calculations`, `risk_history`, `audit_logs` rows created and linked |
| Idempotency | Duplicate key returned same `simulationId` with `idempotencyReplay=true`; **zero** row-count deltas |
| DLQ | `commands.dlq=0`, `events.dlq=0` after processing |
| .NET suite (R3) | **191/192** with warm Redis; all 30 formerly Docker-blocked tests now **51/51**; one cache-sensitive test passes 1/1 with cache unavailable |
| Redis latency | Cold risk call **0.471 s / 0.311 s** (was ~17–31 s without Redis) |
| Browser E2E | Login + all eight routes + `/simulation` run with **0 HTTP/console errors** |

---

## Constraints / Notes

- **No commits, pushes, or merges** were made in Phase 4K-Preflight, Clearance, R1, R2, or R3.
- **No Python analytics, risk formulas, gRPC calculation behavior, or database tables/migrations** were changed in R3.
- **No claim of "189 passed."** The R2 full suite ran (192 tests) with 162 passed and 30 Docker-blocked failures. In R3, with Docker available, the formerly blocked projects pass 51/51; the full suite is **191/192**, with one cache-sensitive integration test failing only when Redis is warm (Section B).
- R2 code/config changes: (1) pinned `Microsoft.Bcl.Cryptography` 10.0.16 in `tests/Directory.Packages.props`; (2) removed the stale `tests/NuGet.Config` workaround artifact; (3) corrected and repaired the 3 Phase 4K guards; (4) added pytest archive exclusion in `backend/pyproject.toml`.
- R3 runtime changes: (1) CORS allows `Authorization` and `X-Client`; (2) `RiskRequest` / `riskApi.getMetrics` forwards `portfolio_id` so new `risk_history` rows are portfolio-scoped; (3) minimal `/login`, token storage, Bearer injection, and 401 clear/redirect were added to the frontend.

---

## Related Documents

- `phase4j-conditional-closure-report.md` — CLOSE recommendation accepted
- `rollback-capability-matrix.md` — Updated to reflect FastAPI rollback elimination
- `phase4k-preflight-wiring-verification.md` — Preflight wiring verification
- `phase4k-preflight-r1-synthetic-fallback-fix.md` — R1 synthetic fallback fix (`BDay(0).rollback()`)
- `Phase4fFrontendCutoverTests.cs` — Pre-existing architecture guard (sync + async routes + Phase4E retained)
- `Phase4kFastAPIDecommissionTests.cs` — The 3 Phase 4K guards (executed in Section C)
