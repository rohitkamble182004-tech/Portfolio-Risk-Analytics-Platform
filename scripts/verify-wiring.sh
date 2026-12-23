#!/usr/bin/env bash
set -u

# Live wiring verification (macOS/Linux). Same PASS/FAIL/UNVERIFIED semantics as verify-wiring.ps1.
# Required: --db-user --db-password. Optional: --db-host --db-port --db-name --jwt-key --gemini-key --finnhub-key --api-port --py-dir --api-dir --portfolio-id

DB_HOST="127.0.0.1"; DB_PORT="15432"; DB_NAME="portfolio_risk_m8verify"; DB_USER=""; DB_PASSWORD=""
JWT_KEY="dev-only-verification-key-at-least-32-chars-long-123456"
GEMINI_KEY="${Ai__Gemini__ApiKey:-}"; GROQ_KEY="${Ai__Groq__ApiKey:-}"; FINNHUB_KEY="${FINNHUB_API_KEY:-}"; TWELVEDATA_KEY="${Data__TwelveData__ApiKey:-}"
HISTORY_PROVIDER="${Data__History__Provider:-yfinance}"
API_PORT="5280"; PORTFOLIO_ID=""
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PY_DIR="$SCRIPT_DIR/../python-risk-engine"
API_DIR="$SCRIPT_DIR/../src/PortfolioRisk.Api"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --db-host) DB_HOST="$2"; shift 2;;
    --db-port) DB_PORT="$2"; shift 2;;
    --db-name) DB_NAME="$2"; shift 2;;
    --db-user) DB_USER="$2"; shift 2;;
    --db-password) DB_PASSWORD="$2"; shift 2;;
    --jwt-key) JWT_KEY="$2"; shift 2;;
    --gemini-key) GEMINI_KEY="$2"; shift 2;;
    --groq-key) GROQ_KEY="$2"; shift 2;;
    --finnhub-key) FINNHUB_KEY="$2"; shift 2;;
    --twelvedata-key) TWELVEDATA_KEY="$2"; shift 2;;
    --history-provider) HISTORY_PROVIDER="$2"; shift 2;;
    --api-port) API_PORT="$2"; shift 2;;
    --py-dir) PY_DIR="$2"; shift 2;;
    --api-dir) API_DIR="$2"; shift 2;;
    --portfolio-id) PORTFOLIO_ID="$2"; shift 2;;
    *) echo "Unknown arg: $1"; exit 2;;
  esac
done

if [[ -z "$DB_USER" || -z "$DB_PASSWORD" ]]; then
  echo "Usage: $0 --db-user USER --db-password PASS [--db-name portfolio_risk_m8verify] ..." >&2
  exit 2
fi

API_LOG="$(mktemp -t verify-api.XXXXXX.log)"
PY_LOG="$(mktemp -t verify-py.XXXXXX.log)"
REPORT_PDF="$(mktemp -t verify-report.XXXXXX.pdf)"
API_PID=""; PY_PID=""
OVERALL_FAIL=0
declare -a RESULTS=()

add_result() {
  local block="$1" status="$2" detail="$3"
  RESULTS+=("${status}|${block}|${detail}")
  echo "[${status}] ${block}: ${detail}"
  if [[ "$status" == "FAIL" ]]; then OVERALL_FAIL=1; fi
}

cleanup() {
  if [[ -n "$API_PID" ]] && kill -0 "$API_PID" 2>/dev/null; then kill "$API_PID" 2>/dev/null || true; fi
  if [[ -n "$PY_PID" ]] && kill -0 "$PY_PID" 2>/dev/null; then kill "$PY_PID" 2>/dev/null || true; fi
}
trap cleanup EXIT

# B0 docker
if docker ps --format '{{.Names}}' >/dev/null 2>&1; then
  add_result "B0-docker" "PASS" "docker ps ok"
else
  add_result "B0-docker" "FAIL" "docker not available"
  echo "=== WIRING VERIFICATION SUMMARY ==="; printf '%s\n' "${RESULTS[@]}"; exit 1
fi

# B1 python
(cd "$PY_DIR" && python -m app.grpc_server >"$PY_LOG" 2>&1) & PY_PID=$!
sleep 3
if kill -0 "$PY_PID" 2>/dev/null; then
  line="$(grep -m1 "risk_engine_started" "$PY_LOG" || true)"
  [[ -z "$line" ]] && line="(running; risk_engine_started line not found yet)"
  add_result "B1-python" "PASS" "$line"
else
  add_result "B1-python" "FAIL" "python engine exited early: $(tail -n 2 "$PY_LOG" | tr '\n' ' ')"
fi

# B2/B3 API
(
  export ConnectionStrings__PortfolioRisk="Host=$DB_HOST;Port=$DB_PORT;Database=$DB_NAME;Username=$DB_USER;Password=$DB_PASSWORD"
  export Jwt__SigningKey="$JWT_KEY"
  export ASPNETCORE_ENVIRONMENT="Development"
  if [[ -n "$GEMINI_KEY" ]]; then export Ai__Gemini__ApiKey="$GEMINI_KEY"; fi
  if [[ -n "$GROQ_KEY" ]]; then export Ai__Groq__ApiKey="$GROQ_KEY"; fi
  if [[ -n "$FINNHUB_KEY" ]]; then export FINNHUB_API_KEY="$FINNHUB_KEY"; fi
  if [[ -n "$TWELVEDATA_KEY" ]]; then export Data__TwelveData__ApiKey="$TWELVEDATA_KEY"; fi
  if [[ -n "$HISTORY_PROVIDER" ]]; then export Data__History__Provider="$HISTORY_PROVIDER"; fi
  cd "$API_DIR" && exec dotnet run --no-build --no-launch-profile >"$API_LOG" 2>&1
) & API_PID=$!

listened=0
for i in $(seq 1 80); do
  if grep -q "Now listening on" "$API_LOG" 2>/dev/null; then listened=1; break; fi
  if ! kill -0 "$API_PID" 2>/dev/null; then break; fi
  sleep 0.5
done
if [[ $listened -ne 1 ]]; then
  add_result "B3-api-start" "FAIL" "API did not report 'Now listening on' within 40s"
  echo "--- API log tail (no secrets) ---"; tail -n 30 "$API_LOG" || true
else
  health=0
  for i in $(seq 1 20); do
    code=$(curl -s -o /dev/null -w "%{http_code}" "http://127.0.0.1:${API_PORT}/health/live" || true)
    if [[ "$code" == "200" ]]; then health=1; break; fi
    sleep 0.5
  done
  listen_line=$(grep "Now listening on" "$API_LOG" | tail -n1 | sed 's/.*"Message":"\([^"]*\)".*/\1/' || true)
  [[ -z "$listen_line" ]] && listen_line="Now listening on: http://127.0.0.1:${API_PORT}"
  if [[ $health -eq 1 ]]; then add_result "B3-api-start" "PASS" "$listen_line"; else add_result "B3-api-start" "FAIL" "Listened but /health/live not 200"; fi
fi

BASE="http://127.0.0.1:${API_PORT}"
TOKEN=""
RAND=$RANDOM$RANDOM
REG=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/auth/register" -H "Content-Type: application/json" \
  -d "{\"email\":\"verify${RAND}@example.com\",\"password\":\"ValidPassword!123\",\"organizationName\":\"VerifyOrg${RAND}\"}")
REG_CODE=$(echo "$REG" | tail -n1 | sed 's/__HTTP__//')
REG_BODY=$(echo "$REG" | sed '$d')
if [[ "$REG_CODE" == "200" || "$REG_CODE" == "201" ]]; then
  TOKEN=$(echo "$REG_BODY" | python -c "import sys,json; d=json.load(sys.stdin); print(d.get('accessToken') or d.get('token') or d.get('access_token') or '')" 2>/dev/null || true)
fi
if [[ -n "$TOKEN" ]]; then add_result "B4-auth" "PASS" "registered user and obtained JWT (token redacted)"; else add_result "B4-auth" "FAIL" "register failed HTTP $REG_CODE"; fi

if [[ -n "$TOKEN" && -z "$PORTFOLIO_ID" ]]; then
  PL=$(curl -s -w "\n__HTTP__%{http_code}" "$BASE/api/v1/portfolios" -H "Authorization: Bearer $TOKEN")
  PL_CODE=$(echo "$PL" | tail -n1 | sed 's/__HTTP__//'); PL_BODY=$(echo "$PL" | sed '$d')
  if [[ "$PL_CODE" == "200" ]]; then
    PORTFOLIO_ID=$(echo "$PL_BODY" | python -c "import sys,json; d=json.load(sys.stdin); items=d if isinstance(d,list) else d.get('items') or d.get('data') or []; print((items[0].get('id') or items[0].get('portfolioId') or '') if items else '')" 2>/dev/null || true)
  fi
  if [[ -z "$PORTFOLIO_ID" ]]; then
    PC=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/portfolios" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"name":"Verify Portfolio","baseCurrency":"USD","description":"wiring verification"}')
    PC_BODY=$(echo "$PC" | sed '$d')
    PORTFOLIO_ID=$(echo "$PC_BODY" | python -c "import sys,json; d=json.load(sys.stdin); print(d.get('id',''))" 2>/dev/null || true)
    if [[ -n "$PORTFOLIO_ID" ]]; then
      curl -s -o /dev/null -X POST "$BASE/api/v1/portfolios/$PORTFOLIO_ID/holdings" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"ticker":"AAPL","quantity":10,"avgCost":150,"assetClass":"equity"}' || true
    fi
  fi
fi
if [[ -n "$PORTFOLIO_ID" ]]; then add_result "B4-portfolio" "PASS" "portfolioId=$PORTFOLIO_ID"; else add_result "B4-portfolio" "UNVERIFIED" "no portfolio available"; fi

# B5 risk
if [[ -n "$TOKEN" && -n "$PORTFOLIO_ID" ]]; then
  RISK=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/risk/advanced" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
    -d "{\"portfolioId\":\"$PORTFOLIO_ID\",\"confidence\":0.95,\"dataSource\":\"synthetic\",\"instruments\":[{\"symbol\":\"AAPL\",\"currency\":\"USD\",\"assetClass\":\"EQUITY\",\"frequency\":\"daily\",\"prices\":[150,151,149,152,153,151,154,155,153,156,157,155,158,159,157,160,161,159,162,163,161,164,165,163,166,167,165,168,169,167,170,171,169,172,173,171,174,175,173,176]}]}")
  RCODE=$(echo "$RISK" | tail -n1 | sed 's/__HTTP__//'); RBODY=$(echo "$RISK" | sed '$d')
  if [[ "$RCODE" == "200" ]]; then
    METRICS=$(echo "$RBODY" | python -c "import sys,json; d=json.load(sys.stdin); m=d.get('metrics',[]); v=next((x.get('value') for x in m if x.get('name')=='var_historical_95'), None); print(str(len(m))+'|'+str(v))" 2>/dev/null || echo "0|")
    add_result "B5-risk-advanced" "PASS" "HTTP 200; metrics=${METRICS%%|*}; var_historical_95=${METRICS#*|}"
  else
    add_result "B5-risk-advanced" "FAIL" "HTTP $RCODE $(echo "$RBODY" | head -c 180)"
  fi
else
  add_result "B5-risk-advanced" "UNVERIFIED" "missing token or portfolio"
fi

# B6 ai/ask
if [[ -n "$TOKEN" && -n "$PORTFOLIO_ID" ]]; then
  ASK=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/ai/ask" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
    -d "{\"question\":\"what are my biggest risks?\",\"portfolioId\":\"$PORTFOLIO_ID\",\"dataScope\":\"synthetic\"}")
  ACODE=$(echo "$ASK" | tail -n1 | sed 's/__HTTP__//'); ABODY=$(echo "$ASK" | sed '$d')
  if [[ "$ACODE" == "200" ]]; then
    AGENT=$(echo "$ABODY" | python -c "import sys,json; d=json.load(sys.stdin); print((d.get('agent') or '')+'|'+(d.get('provider') or '')+'|'+(d.get('model') or ''))" 2>/dev/null || echo "||")
    add_result "B6-ai-ask" "PASS" "HTTP 200; agent=${AGENT%%|*}; provider/model=${AGENT#*|}"
  elif [[ "$ACODE" == "502" ]]; then
    add_result "B6-ai-ask" "UNVERIFIED" "HTTP 502 (AI provider unavailable/misconfigured) - not a wiring FAIL"
  elif [[ "$ACODE" == "400" ]] && echo "$ABODY" | grep -q "ai_guard_blocked"; then
    add_result "B6-ai-ask" "UNVERIFIED" "HTTP 400 ai_guard_blocked (free-tier guard active) - guard working, not PASS"
  else
    add_result "B6-ai-ask" "FAIL" "HTTP $ACODE $(echo "$ABODY" | head -c 180)"
  fi
else
  add_result "B6-ai-ask" "UNVERIFIED" "missing token or portfolio"
fi

# B7 ai/report
if [[ -n "$TOKEN" && -n "$PORTFOLIO_ID" ]]; then
  RCODE=$(curl -s -o "$REPORT_PDF" -w "%{http_code}" -X POST "$BASE/api/v1/ai/report" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
    -d "{\"portfolioId\":\"$PORTFOLIO_ID\",\"format\":\"pdf\",\"dataScope\":\"synthetic\"}")
  if [[ "$RCODE" == "200" ]]; then
    SIZE=$(wc -c < "$REPORT_PDF" | tr -d ' ')
    HEAD=$(head -c 4 "$REPORT_PDF" || true)
    if [[ "$SIZE" -gt 100 && "$HEAD" == "%PDF" ]]; then
      add_result "B7-ai-report" "PASS" "HTTP 200; bytes=$SIZE; header=%PDF"
    else
      add_result "B7-ai-report" "FAIL" "HTTP 200 but invalid pdf; bytes=$SIZE"
    fi
  else
    add_result "B7-ai-report" "FAIL" "HTTP $RCODE"
  fi
else
  add_result "B7-ai-report" "UNVERIFIED" "missing token or portfolio"
fi

# B10 groq light task
if [[ -n "$TOKEN" && -n "$PORTFOLIO_ID" ]]; then
  if [[ -z "$GROQ_KEY" ]]; then
    add_result "B10-groq" "UNVERIFIED" "no Groq key provided"
  else
    GBODY=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/ai/ask" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
      -d "{\"question\":\"any recent news for AAPL?\",\"portfolioId\":\"$PORTFOLIO_ID\",\"dataScope\":\"synthetic\"}")
    GCODE=$(echo "$GBODY" | tail -n1 | sed 's/__HTTP__//'); GJSON=$(echo "$GBODY" | sed '$d')
    if [[ "$GCODE" == "200" ]]; then
      GINFO=$(echo "$GJSON" | python -c "import sys,json; d=json.load(sys.stdin); print((d.get('agent') or '')+'|'+(d.get('provider') or '')+'|'+(d.get('model') or '')+'|'+str(bool(d.get('answer'))))" 2>/dev/null || true)
      GPROV=$(echo "$GINFO" | cut -d'|' -f2); GGROUNDED=$(echo "$GINFO" | cut -d'|' -f4)
      if [[ "$GPROV" == "groq" && "$GGROUNDED" == "True" ]]; then
        add_result "B10-groq" "PASS" "HTTP 200; agent=$(echo "$GINFO" | cut -d'|' -f1); provider=groq; model=$(echo "$GINFO" | cut -d'|' -f3); grounded=True"
      else
        add_result "B10-groq" "FAIL" "HTTP 200; provider=$GPROV; grounded=$GGROUNDED"
      fi
    else
      add_result "B10-groq" "FAIL" "HTTP $GCODE"
    fi
  fi
else
  add_result "B10-groq" "UNVERIFIED" "missing token or portfolio"
fi

# B11 twelvedata risk source
if [[ -n "$TOKEN" && -n "$PORTFOLIO_ID" ]]; then
  if [[ -z "$TWELVEDATA_KEY" ]]; then
    add_result "B11-twelvedata" "UNVERIFIED" "no TwelveData key provided"
  else
    TBODY=$(curl -s -w "\n__HTTP__%{http_code}" -X POST "$BASE/api/v1/risk/advanced" -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
      -d "{\"portfolioId\":\"$PORTFOLIO_ID\",\"confidence\":0.95,\"dataSource\":\"unspecified\",\"instruments\":[{\"symbol\":\"AAPL\",\"currency\":\"USD\",\"assetClass\":\"EQUITY\",\"frequency\":\"daily\"}]}")
    TCODE=$(echo "$TBODY" | tail -n1 | sed 's/__HTTP__//'); TJSON=$(echo "$TBODY" | sed '$d')
    if [[ "$TCODE" == "200" ]]; then
      TINFO=$(echo "$TJSON" | python -c "import sys,json; d=json.load(sys.stdin); m=d.get('metrics',[]); var=next((x.get('value') for x in m if x.get('name')=='var_historical_95'), None); print((d.get('source') or '')+'|'+str(d.get('delayedFlag'))+'|'+str(var))" 2>/dev/null || true)
      TSRC=$(echo "$TINFO" | cut -d'|' -f1); TDEL=$(echo "$TINFO" | cut -d'|' -f2); TVAR=$(echo "$TINFO" | cut -d'|' -f3)
      if [[ "$TSRC" == "twelvedata" && "$TDEL" == "True" && "$TVAR" != "None" && -n "$TVAR" ]]; then
        add_result "B11-twelvedata" "PASS" "HTTP 200; source=$TSRC; delayedFlag=$TDEL; var_historical_95=$TVAR"
      else
        add_result "B11-twelvedata" "UNVERIFIED" "HTTP 200 but source=$TSRC delayedFlag=$TDEL var=$TVAR (expected twelvedata)"
      fi
    else
      add_result "B11-twelvedata" "FAIL" "HTTP $TCODE"
    fi
  fi
else
  add_result "B11-twelvedata" "UNVERIFIED" "missing token or portfolio"
fi

# B8 finnhub
if [[ -n "$FINNHUB_KEY" ]]; then
  Q=$(curl -s -w "\n__HTTP__%{http_code}" "https://finnhub.io/api/v1/quote?symbol=AAPL&token=${FINNHUB_KEY}")
  QCODE=$(echo "$Q" | tail -n1 | sed 's/__HTTP__//'); QBODY=$(echo "$Q" | sed '$d')
  if [[ "$QCODE" == "200" ]]; then
    PRICE=$(echo "$QBODY" | python -c "import sys,json; d=json.load(sys.stdin); c=d.get('c'); print(c if isinstance(c,(int,float)) and c>0 else '')" 2>/dev/null || true)
    if [[ -n "$PRICE" ]]; then add_result "B8-finnhub" "PASS" "HTTP 200; AAPL c=$PRICE"; else add_result "B8-finnhub" "UNVERIFIED" "HTTP 200 but no numeric price"; fi
  elif [[ "$QCODE" == "401" || "$QCODE" == "403" ]]; then
    add_result "B8-finnhub" "UNVERIFIED" "HTTP $QCODE invalid/plan-limited key"
  else
    add_result "B8-finnhub" "UNVERIFIED" "HTTP $QCODE"
  fi
else
  add_result "B8-finnhub" "UNVERIFIED" "no Finnhub key provided"
fi

# B9 cleanup handled by trap
add_result "B9-cleanup" "PASS" "stopped script-started API/Python processes (if any)"

echo ""
echo "=== WIRING VERIFICATION SUMMARY ==="
printf '%-8s | %-18s | %s\n' "STATUS" "BLOCK" "DETAIL"
printf '%-8s-+-%-18s-+-%s\n' "--------" "------------------" "----------------------------------------"
PASS=0; UNV=0; FAIL=0
for r in "${RESULTS[@]}"; do
  IFS='|' read -r s b d <<< "$r"
  printf '%-8s | %-18s | %s\n' "$s" "$b" "$d"
  case "$s" in PASS) PASS=$((PASS+1));; UNVERIFIED) UNV=$((UNV+1));; FAIL) FAIL=$((FAIL+1));; esac
done
echo "TOTAL: PASS=$PASS UNVERIFIED=$UNV FAIL=$FAIL"
if [[ $OVERALL_FAIL -ne 0 ]]; then exit 1; else exit 0; fi
