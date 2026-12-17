#!/usr/bin/env bash
# =============================================================================
# Phase 4K-R2 full-stack acceptance (run on a Docker-capable host)
# =============================================================================
# Purpose
#   Start the real Compose stack (docker-compose.phase2.yml), apply the committed
#   EF migration SQL, then exercise the live ASP.NET Core + Python gRPC + Worker
#   path end to end:
#     register/login -> create portfolio -> async simulation (202) ->
#     status poll -> completed -> result -> idempotency replay/conflict ->
#     risk-history / risk-limits reads -> persistence rows -> DLQ emptiness.
#
# What this script CANNOT prove
#   It uses HTTP calls, not a browser. There is no Playwright/Cypress in this
#   repo, so "browser end-to-end" is an HTTP smoke only (frontend served + API
#   reachable). A human still needs to click through login -> simulate -> history.
#
# This script never edits source, never commits, and never drops data volumes.
# `docker compose down` (when CLEANUP=1) removes containers/network but keeps
# the named volumes.
#
# Existing volume caveat:
#   POSTGRES_PASSWORD / RABBITMQ_USER / RABBITMQ_PASSWORD only initialize a
#   fresh postgres/rabbitmq volume. If the named volumes already exist from an
#   earlier run, the API/Worker will fail PostgreSQL auth with SQLSTATE 28P01.
#   This script detects that and tells you to either pass the original
#   POSTGRES_PASSWORD or reset the stack with `docker compose ... down -v`.
#
# Required environment (no insecure defaults in the compose file):
#   POSTGRES_PASSWORD   local-only DB password
#   RABBITMQ_USER       local-only RabbitMQ user
#   RABBITMQ_PASSWORD   local-only RabbitMQ password
#
# Optional environment:
#   POSTGRES_USER        default: portfolio_risk
#   POSTGRES_DB          default: portfolio_risk
#   POSTGRES_HOST_PORT   default: 15432
#   PORTFOLIO_RISK_API_PORT default: 5280
#   ACCEPTANCE_EMAIL     use an existing user (skip first-user registration)
#   ACCEPTANCE_PASSWORD  password for ACCEPTANCE_EMAIL (default below)
#   SIM_TICKERS          default: AAPL,MSFT
#   SIM_WEIGHTS          default: 0.6,0.4
#   SIM_NUM              default: 1000  (Monte Carlo simulations)
#   API_WAIT_SECONDS     default: 240
#   SIM_WAIT_SECONDS     default: 240
#   WITH_FRONTEND        default: 1  (HTTP smoke of `next start`)
#   FRONTEND_PORT        default: 3000
#   SKIP_FRONTEND_BUILD  default: 0  (reuse frontend/.next if set to 1)
#   CLEANUP              default: 0  (1 = docker compose down on exit)
#
# Usage:
#   POSTGRES_PASSWORD=... RABBITMQ_USER=... RABBITMQ_PASSWORD=... \
#     bash scripts/phase4k-fullstack-acceptance.sh
# =============================================================================
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
COMPOSE_FILE="${COMPOSE_FILE:-$ROOT/docker-compose.phase2.yml}"
TMP="$(mktemp -d "${TMPDIR:-/tmp}/phase4k-accept.XXXXXX")"

POSTGRES_USER="${POSTGRES_USER:-portfolio_risk}"
POSTGRES_DB="${POSTGRES_DB:-portfolio_risk}"
POSTGRES_HOST_PORT="${POSTGRES_HOST_PORT:-15432}"
API_PORT="${PORTFOLIO_RISK_API_PORT:-5280}"
API="http://127.0.0.1:${API_PORT}/api/v1"
HC="http://127.0.0.1:${API_PORT}"

ACCEPTANCE_PASSWORD="${ACCEPTANCE_PASSWORD:-Acceptance!Passw0rd123}"
ACCEPTANCE_EMAIL="${ACCEPTANCE_EMAIL:-acceptance+$(date +%Y%m%d%H%M%S)@example.com}"
SIM_TICKERS="${SIM_TICKERS:-AAPL,MSFT}"
SIM_WEIGHTS="${SIM_WEIGHTS:-0.6,0.4}"
SIM_NUM="${SIM_NUM:-1000}"

API_WAIT_SECONDS="${API_WAIT_SECONDS:-240}"
SIM_WAIT_SECONDS="${SIM_WAIT_SECONDS:-240}"
WITH_FRONTEND="${WITH_FRONTEND:-1}"
FRONTEND_PORT="${FRONTEND_PORT:-3000}"
SKIP_FRONTEND_BUILD="${SKIP_FRONTEND_BUILD:-0}"
CLEANUP="${CLEANUP:-0}"

CSRF_HEADER="X-CSRF-Token"
CSRF_COOKIE="portfolio_risk_csrf"
CSRF_SENTINEL="phase4k-acceptance-$$"

PASS=0
FRONTEND_PID=""

say()  { printf '%s\n' "$*"; }
info() { printf '\n\033[1;36m== %s\033[0m\n' "$*"; }
ok()   { PASS=$((PASS+1)); printf '\033[1;32mPASS\033[0m  %s\n' "$*"; }
warn() { printf '\033[1;33mWARN\033[0m  %s\n' "$*"; }
fail() { printf '\n\033[1;31mFAIL\033[0m  %s\n' "$*" >&2; exit 1; }

on_exit() {
  local code=$?
  if [[ $code -ne 0 ]]; then
    say ""
    say "--- diagnostics (compose ps) ---"
    docker compose -f "$COMPOSE_FILE" ps 2>&1 || true
    say ""
    say "--- portfolio-risk-api logs (tail 60) ---"
    docker compose -f "$COMPOSE_FILE" logs --tail=60 portfolio-risk-api 2>&1 || true
    say ""
    say "--- portfolio-risk-worker logs (tail 60) ---"
    docker compose -f "$COMPOSE_FILE" logs --tail=60 portfolio-risk-worker 2>&1 || true
  fi
  [[ -n "$FRONTEND_PID" ]] && kill "$FRONTEND_PID" 2>/dev/null || true
  if [[ "$CLEANUP" == "1" ]]; then
    docker compose -f "$COMPOSE_FILE" down 2>&1 || true
  fi
  rm -rf "$TMP" 2>/dev/null || true
}
trap on_exit EXIT

# ---------------------------------------------------------------- prerequisites
info "Prerequisites"
command -v docker >/dev/null 2>&1 || fail "docker not found"
docker compose version >/dev/null 2>&1 || fail "docker compose plugin not found"
command -v curl >/dev/null 2>&1 || fail "curl not found"

JSON_TOOL=""
if command -v jq >/dev/null 2>&1; then JSON_TOOL="jq"
elif command -v python3 >/dev/null 2>&1; then JSON_TOOL="python"
elif command -v node >/dev/null 2>&1; then JSON_TOOL="node"
else fail "Need jq, python3, or node for JSON parsing"
fi

[[ -n "${POSTGRES_PASSWORD:-}" ]] || fail "POSTGRES_PASSWORD is required"
[[ -n "${RABBITMQ_USER:-}" ]] || fail "RABBITMQ_USER is required"
[[ -n "${RABBITMQ_PASSWORD:-}" ]] || fail "RABBITMQ_PASSWORD is required"
[[ -f "$COMPOSE_FILE" ]] || fail "compose file not found: $COMPOSE_FILE"

if command -v timeout >/dev/null 2>&1; then
  timeout 30 docker info >/dev/null 2>&1 || fail "Docker daemon is not reachable (start Docker, then rerun)"
else
  docker info >/dev/null 2>&1 || fail "Docker daemon is not reachable (start Docker, then rerun)"
fi

jsonq() { # jsonq <dotted.path> ; reads JSON on stdin
  local path="$1"
  case "$JSON_TOOL" in
    jq)     jq -r ".$path" ;;
    python) python3 -c 'import sys,json
d=json.load(sys.stdin)
for k in sys.argv[1].split("."):
    d=d[k] if isinstance(d,dict) else d[int(k)]
if d is None:
    print("")
elif d is True:
    print("true")
elif d is False:
    print("false")
else:
    print(d)' "$path" ;;
    node)   node -e 'let s="";process.stdin.on("data",d=>s+=d).on("end",()=>{let o=JSON.parse(s);for(const k of process.argv[1].split(".")){o=(o==null?o:o[k]);}process.stdout.write(o==null?"":String(o))})' "$path" ;;
  esac
}

HTTP_CODE=""
BODY=""
api_call() { # api_call METHOD PATH [JSON_BODY] [BEARER] [EXTRA_HEADER...]
  local method="$1" path="$2" data="${3-}" bearer="${4-}"
  shift $(( $# > 4 ? 4 : $# ))
  local -a args=(-sS -X "$method" -H "Accept: application/json"
                 -H "$CSRF_HEADER: $CSRF_SENTINEL" -b "$CSRF_COOKIE=$CSRF_SENTINEL")
  [[ -n "$bearer" ]] && args+=(-H "Authorization: Bearer $bearer")
  if [[ -n "$data" ]]; then
    args+=(-H "Content-Type: application/json" --data-binary "$data")
  fi
  local h
  for h in "$@"; do args+=(-H "$h"); done
  HTTP_CODE="$(curl "${args[@]}" -o "$TMP/body.json" -w '%{http_code}' "$API$path")" \
    || fail "curl failed: $method $path"
  BODY="$(cat "$TMP/body.json")"
}

expect_code() { # expect_code EXPECTED LABEL
  [[ "$HTTP_CODE" == "$1" ]] || fail "$2: expected HTTP $1, got $HTTP_CODE; body: $BODY"
  ok "$2 (HTTP $HTTP_CODE)"
}

psql_q() { # psql_q "SQL" -> trimmed output
  docker compose -f "$COMPOSE_FILE" exec -T postgres \
    psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "$1" 2>/dev/null | tr -d '\r' | xargs
}

queue_messages() { # queue_messages QUEUE_NAME -> integer
  docker compose -f "$COMPOSE_FILE" exec -T rabbitmq \
    rabbitmqctl list_queues name messages 2>/dev/null | tr -d '\r' \
    | awk -v q="$1" '$1==q {print $2; found=1} END {if(!found) exit 3}'
}

# ------------------------------------------------------------------ start stack
info "Starting stack: docker compose -f docker-compose.phase2.yml up -d --build"
(cd "$ROOT" && docker compose -f "$COMPOSE_FILE" up -d --build) || fail "compose up failed"

info "Waiting for PostgreSQL"
pg_deadline=$((SECONDS + 120))
until docker compose -f "$COMPOSE_FILE" exec -T postgres \
        pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null 2>&1; do
  (( SECONDS < pg_deadline )) || fail "PostgreSQL did not become ready"
  sleep 2
done
ok "PostgreSQL ready"

info "Checking PostgreSQL TCP authentication (volume password match)"
if ! docker compose -f "$COMPOSE_FILE" exec -T -e PGPASSWORD="$POSTGRES_PASSWORD" postgres \
      psql -h 127.0.0.1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" -tAc "SELECT 1" >/dev/null 2>&1; then
  fail "PostgreSQL TCP auth failed for user '$POSTGRES_USER' (SQLSTATE 28P01). An existing postgres volume was likely initialized with a different POSTGRES_PASSWORD. Either pass the original password, or reset the stack with: docker compose -f $COMPOSE_FILE down -v  (this deletes the phase2 data volume)."
fi
ok "PostgreSQL TCP auth ok"

# --------------------------------------------------------------- apply migrations
info "Applying committed EF migration SQL (only if not already applied)"
LAST_MIGRATION="20261209120248_AddPhase4eRiskHistoryLimitsMonitoring"
HAS_HISTORY="$(psql_q "SELECT CASE WHEN to_regclass('public.\"__EFMigrationsHistory\"') IS NULL THEN 0 ELSE 1 END")"
if [[ "$HAS_HISTORY" == "1" ]]; then
  LAST_APPLIED="$(psql_q "SELECT COALESCE((SELECT 1 FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\"='$LAST_MIGRATION'),0)")"
else
  LAST_APPLIED="0"
fi

if [[ "$LAST_APPLIED" == "1" ]]; then
  ok "Schema already at $LAST_MIGRATION (skipping SQL apply)"
elif [[ "$HAS_HISTORY" == "1" ]]; then
  fail "Database is partially migrated (history exists, $LAST_MIGRATION missing). Refusing to apply on top. Reset with: docker compose -f docker-compose.phase2.yml down -v"
else
  MIGRATIONS=(
    "phase3/ExistingSchemaBaseline.sql"
    "phase3/AddEnterpriseIdentity.sql"
    "phase4a/AddPortfolioTenantOwnership.sql"
    "phase4b/AddRiskCalculationTraceability.up.sql"
    "phase4d/AddPhase4dAsyncProcessing.sql"
    "phase4e/AddPhase4eRiskHistoryLimitsMonitoring.sql"
  )
  for rel in "${MIGRATIONS[@]}"; do
    file="$ROOT/docs/database/$rel"
    [[ -f "$file" ]] || fail "missing migration script: $file"
    say "  applying $rel"
    sed '1s/^\xEF\xBB\xBF//' "$file" \
      | docker compose -f "$COMPOSE_FILE" exec -T postgres \
          psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null \
      || fail "migration failed: $rel"
  done
  LAST_APPLIED="$(psql_q "SELECT COALESCE((SELECT 1 FROM \"__EFMigrationsHistory\" WHERE \"MigrationId\"='$LAST_MIGRATION'),0)")"
  [[ "$LAST_APPLIED" == "1" ]] || fail "schema did not reach $LAST_MIGRATION"
  ok "Schema migrated through $LAST_MIGRATION"
fi

# ------------------------------------------------------------------ wait for API
info "Waiting for ASP.NET Core API health (${API_WAIT_SECONDS}s max)"
api_deadline=$((SECONDS + API_WAIT_SECONDS))
live=000
while (( SECONDS < api_deadline )); do
  live="$(curl -s -o /dev/null -w '%{http_code}' --max-time 3 "$HC/health/live" 2>/dev/null || true)"
  [[ "$live" == "200" ]] && break
  sleep 3
done
[[ "$live" == "200" ]] || fail "/health/live never returned 200 (last=$live)"
ok "/health/live = 200"

hc_body="$(curl -s --max-time 15 "$HC/health/ready-phase4e" || true)"
hc_status="$(printf '%s' "$hc_body" | jsonq status 2>/dev/null || true)"
[[ "$hc_status" == "Healthy" ]] || fail "/health/ready-phase4e is not Healthy; status=$hc_status body=$hc_body"
ok "/health/ready-phase4e = Healthy (PostgreSQL, Redis, RabbitMQ, gRPC engine)"

# ----------------------------------------------------------------------- auth
info "Authentication"
register_body="{\"email\":\"$ACCEPTANCE_EMAIL\",\"password\":\"$ACCEPTANCE_PASSWORD\",\"organizationName\":\"Phase4K Acceptance\"}"
login_body="{\"email\":\"$ACCEPTANCE_EMAIL\",\"password\":\"$ACCEPTANCE_PASSWORD\"}"

TOKEN=""
api_call POST "/auth/login" "$login_body" ""
if [[ "$HTTP_CODE" == "200" ]]; then
  TOKEN="$(printf '%s' "$BODY" | jsonq accessToken)"
  ok "Login existing user ($ACCEPTANCE_EMAIL)"
else
  say "  login returned $HTTP_CODE; attempting first-user registration"
  api_call POST "/auth/register" "$register_body" ""
  if [[ "$HTTP_CODE" == "200" ]]; then
    TOKEN="$(printf '%s' "$BODY" | jsonq accessToken)"
    ok "Registered first user ($ACCEPTANCE_EMAIL)"
  else
    fail "Auth failed: login=$HTTP_CODE register=$HTTP_CODE. If this is not a fresh DB, set ACCEPTANCE_EMAIL/ACCEPTANCE_PASSWORD to an existing user. Body: $BODY"
  fi
fi
[[ -n "$TOKEN" && "$TOKEN" != "null" ]] || fail "No accessToken in auth response"

api_call GET "/auth/me" "" "$TOKEN"
expect_code 200 "GET /auth/me"

# --------------------------------------------------------------- create portfolio
info "Create portfolio"
portfolio_body='{"name":"Phase4K Acceptance","description":"phase4k-r2 acceptance run","currency":"USD","benchmark":"SPY"}'
api_call POST "/portfolios" "$portfolio_body" "$TOKEN"
expect_code 201 "POST /portfolios"
PORTFOLIO_ID="$(printf '%s' "$BODY" | jsonq id)"
[[ -n "$PORTFOLIO_ID" && "$PORTFOLIO_ID" != "null" ]] || fail "No portfolio id in response"
ok "portfolioId = $PORTFOLIO_ID"

# -------------------------------------------------------- async simulation (202)
info "Async simulation lifecycle"
IDEMPOTENCY_KEY="phase4k-accept-$(date +%s)-$(printf '%04x' $RANDOM)"
sim_payload="{\"tickers\":[\"$(echo "$SIM_TICKERS" | sed 's/,/","/g')\"],\"weights\":[$(echo "$SIM_WEIGHTS" | sed 's/,/,/g')],\"portfolioValue\":100000,\"numSimulations\":$SIM_NUM,\"timeHorizon\":252,\"lookbackDays\":252,\"confidenceLevel\":0.95,\"randomSeed\":42,\"riskFreeRate\":0.05,\"minimumAcceptableReturn\":0.05}"

api_call POST "/portfolios/$PORTFOLIO_ID/simulations" "$sim_payload" "$TOKEN" "Idempotency-Key: $IDEMPOTENCY_KEY"
expect_code 202 "POST /portfolios/{id}/simulations (async)"
SIM_ID="$(printf '%s' "$BODY" | jsonq simulationId)"
STATUS_URL="$(printf '%s' "$BODY" | jsonq statusUrl)"
REPLAY="$(printf '%s' "$BODY" | jsonq idempotencyReplay)"
[[ -n "$SIM_ID" && "$SIM_ID" != "null" ]] || fail "No simulationId in 202 response"
ok "SIM_ID = $SIM_ID (statusUrl=$STATUS_URL, idempotencyReplay=$REPLAY)"

info "Polling simulation status (${SIM_WAIT_SECONDS}s max)"
sim_deadline=$((SECONDS + SIM_WAIT_SECONDS))
final_status=""
while (( SECONDS < sim_deadline )); do
  api_call GET "/simulations/$SIM_ID/status" "" "$TOKEN"
  [[ "$HTTP_CODE" == "200" ]] || fail "GET status returned $HTTP_CODE: $BODY"
  final_status="$(printf '%s' "$BODY" | jsonq status | tr '[:upper:]' '[:lower:]')"
  say "  status=$final_status"
  case "$final_status" in
    completed) break ;;
    failed)    fail "Simulation job failed: $(printf '%s' "$BODY" | jsonq safeError)" ;;
  esac
  sleep 3
done
[[ "$final_status" == "completed" ]] || fail "Simulation did not complete within ${SIM_WAIT_SECONDS}s (last=$final_status)"
ok "Simulation job reached 'completed'"

api_call GET "/simulations/$SIM_ID" "" "$TOKEN"
expect_code 200 "GET /simulations/{id} (result)"
printf '%s' "$BODY" | grep -q '"result"[[:space:]]*:[[:space:]]*{' \
  || fail "Result body has no non-null result object: $BODY"
ok "Completed result payload present"

# ------------------------------------------------------------- idempotency proof
info "Idempotency"
api_call POST "/portfolios/$PORTFOLIO_ID/simulations" "$sim_payload" "$TOKEN" "Idempotency-Key: $IDEMPOTENCY_KEY"
expect_code 202 "Replay same Idempotency-Key"
REPLAY2="$(printf '%s' "$BODY" | jsonq idempotencyReplay)"
SIM_ID2="$(printf '%s' "$BODY" | jsonq simulationId)"
[[ "$REPLAY2" == "true" ]] || fail "Expected idempotencyReplay=true, got '$REPLAY2'"
[[ "$SIM_ID2" == "$SIM_ID" ]] || fail "Replay returned a different simulationId ($SIM_ID2 vs $SIM_ID)"
ok "Replay is idempotent (same simulationId, idempotencyReplay=true)"

conflict_payload="{\"tickers\":[\"$(echo "$SIM_TICKERS" | sed 's/,/","/g')\"],\"weights\":[$(echo "$SIM_WEIGHTS" | sed 's/,/,/g')],\"portfolioValue\":250000,\"numSimulations\":$SIM_NUM,\"timeHorizon\":252,\"lookbackDays\":252,\"confidenceLevel\":0.95,\"randomSeed\":42,\"riskFreeRate\":0.05,\"minimumAcceptableReturn\":0.05}"
api_call POST "/portfolios/$PORTFOLIO_ID/simulations" "$conflict_payload" "$TOKEN" "Idempotency-Key: $IDEMPOTENCY_KEY"
expect_code 409 "Same key + different body -> conflict"
ok "Idempotency conflict is rejected"

# ---------------------------------------------------------------- read surfaces
info "Risk read surfaces"
api_call GET "/portfolios/$PORTFOLIO_ID/risk-history" "" "$TOKEN"
expect_code 200 "GET /portfolios/{id}/risk-history"
HISTORY_TOTAL="$(printf '%s' "$BODY" | jsonq totalCount 2>/dev/null || echo '?')"
say "  risk-history totalCount=$HISTORY_TOTAL"

api_call GET "/portfolios/$PORTFOLIO_ID/risk-limits" "" "$TOKEN"
expect_code 200 "GET /portfolios/{id}/risk-limits"

api_call GET "/portfolios/$PORTFOLIO_ID/risk-limit-breaches" "" "$TOKEN"
expect_code 200 "GET /portfolios/{id}/risk-limit-breaches"

# --------------------------------------------------------------- persistence rows
info "Persistence rows (direct DB)"
JOB_ROWS="$(psql_q "SELECT count(*) FROM simulation_jobs WHERE id='$SIM_ID'")"
[[ "$JOB_ROWS" == "1" ]] || fail "Expected 1 simulation_jobs row for $SIM_ID, got $JOB_ROWS"
ok "simulation_jobs row persisted"

AUDIT_ROWS="$(psql_q "SELECT count(*) FROM audit_logs WHERE \"Action\"='simulation.completed.observed' AND \"EntityId\"='$SIM_ID'")"
[[ "${AUDIT_ROWS:-0}" -ge 1 ]] || fail "No 'simulation.completed.observed' audit row for $SIM_ID (got ${AUDIT_ROWS:-0})"
ok "completion audit row persisted ($AUDIT_ROWS)"

IDEM_ROWS="$(psql_q "SELECT count(*) FROM idempotency_records WHERE \"Key\" LIKE 'simulation.completed.observed:%'")"
[[ "${IDEM_ROWS:-0}" -ge 1 ]] || fail "No consumer idempotency row (got ${IDEM_ROWS:-0})"
ok "consumer idempotency row persisted ($IDEM_ROWS)"

say "  outbox_messages by status: $(psql_q "SELECT string_agg(status || '=' || cnt, ' ') FROM (SELECT status, count(*) AS cnt FROM outbox_messages GROUP BY status) s")"

# ------------------------------------------------------------- DLQ / queue drain
info "RabbitMQ queues"
for q in "portfolio-risk.commands.dlq" "portfolio-risk.events.dlq"; do
  n="$(queue_messages "$q")" || fail "queue not found: $q"
  [[ "$n" == "0" ]] || fail "DLQ not empty: $q has $n message(s)"
  ok "DLQ empty: $q"
done

sim_q="$(queue_messages "portfolio-risk.simulation")" || fail "queue not found: portfolio-risk.simulation"
completed_q="$(queue_messages "portfolio-risk.simulation-completed")" || fail "queue not found: portfolio-risk.simulation-completed"
[[ "$sim_q" == "0" ]] || fail "portfolio-risk.simulation not drained ($sim_q)"
[[ "$completed_q" == "0" ]] || fail "portfolio-risk.simulation-completed not drained ($completed_q)"
ok "Primary queues drained (simulation=0, simulation-completed=0)"

# --------------------------------------------------------------- frontend smoke
if [[ "$WITH_FRONTEND" == "1" ]]; then
  info "Frontend HTTP smoke (not browser E2E)"
  if [[ ! -d "$ROOT/frontend/node_modules" ]]; then
    say "  installing frontend dependencies (node_modules missing)"
    (cd "$ROOT/frontend" && npm ci) || fail "npm ci failed"
  fi
  if [[ "$SKIP_FRONTEND_BUILD" != "1" ]]; then
    say "  building frontend with NEXT_PUBLIC_API_URL=$API"
    (cd "$ROOT/frontend" && NEXT_PUBLIC_API_URL="$API" npm run build >/dev/null) || fail "frontend build failed"
  fi
  (cd "$ROOT/frontend" && NEXT_PUBLIC_API_URL="$API" npx next start -p "$FRONTEND_PORT" >"$TMP/next.log" 2>&1) &
  FRONTEND_PID=$!

  fe_deadline=$((SECONDS + 90))
  fe_code=000
  while (( SECONDS < fe_deadline )); do
    fe_code="$(curl -s -o "$TMP/home.html" -w '%{http_code}' --max-time 3 "http://127.0.0.1:$FRONTEND_PORT/" 2>/dev/null || true)"
    [[ "$fe_code" == "200" ]] && break
    sleep 2
  done
  [[ "$fe_code" == "200" ]] || { tail -20 "$TMP/next.log" || true; fail "frontend / did not return 200 (last=$fe_code)"; }
  ok "Frontend / = 200"
  grep -qiE "RiskLens|Dashboard" "$TMP/home.html" || fail "Frontend HTML does not look like the app"
  ok "Frontend served app HTML"

  for path in /portfolio /simulation /risk-history /risk-limits; do
    c="$(curl -s -o /dev/null -w '%{http_code}' --max-time 5 "http://127.0.0.1:$FRONTEND_PORT$path" 2>/dev/null || true)"
    [[ "$c" == "200" ]] || fail "frontend $path returned $c"
    ok "Frontend $path = 200"
  done

  kill "$FRONTEND_PID" 2>/dev/null || true
  wait "$FRONTEND_PID" 2>/dev/null || true
  FRONTEND_PID=""
  warn "Browser E2E (click login -> simulate -> history) is still MANUAL; no Playwright/Cypress in this repo."
fi

# ---------------------------------------------------------------------- summary
info "ACCEPTANCE PASSED ($PASS checks)"
say "Stack: docker-compose.phase2.yml"
say "API:        $API"
say "Portfolio:  $PORTFOLIO_ID"
say "Simulation: $SIM_ID ($final_status)"
say ""
say "Teardown (keeps data volumes): docker compose -f docker-compose.phase2.yml down"
say "Full reset (destroys data):     docker compose -f docker-compose.phase2.yml down -v"
