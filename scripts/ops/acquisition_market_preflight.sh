#!/usr/bin/env bash
set -euo pipefail

# Market deployment preflight for industrial acquisition. Read-only; writes release evidence.
BACKEND_URL="${BACKEND_URL:-}"
EDGE_URL="${EDGE_URL:-}"
REPORT_DIR="${REPORT_DIR:-artifacts/release-evidence/market-acquisition}"
REPORT="$REPORT_DIR/market-preflight.txt"
mkdir -p "$REPORT_DIR"
: > "$REPORT"
failures=0
log(){ printf '%s\n' "$*" | tee -a "$REPORT"; }
fail(){ log "FAIL: $*"; failures=$((failures+1)); }
pass(){ log "PASS: $*"; }
warn(){ log "WARN: $*"; }
check_url(){ local name="$1"; local url="$2"; if curl -fsS --max-time 20 "$url" >"$REPORT_DIR/${name}.json"; then pass "$name returned successfully"; else fail "$name failed: $url"; fi }

log "Bakery industrial acquisition MARKET preflight"
log "UTC: $(date -u +%Y-%m-%dT%H:%M:%SZ)"

for cmd in curl jq; do if command -v "$cmd" >/dev/null 2>&1; then pass "command available: $cmd"; else fail "missing command: $cmd"; fi; done

if [ -z "$BACKEND_URL" ]; then warn "BACKEND_URL not set; backend runtime market checks skipped"; else
  BACKEND_URL="${BACKEND_URL%/}"
  check_url backend-health-ready "$BACKEND_URL/health/ready"
  check_url backend-market-readiness "$BACKEND_URL/acquisition/market-readiness"
  check_url backend-metrics "$BACKEND_URL/metrics"
  if command -v jq >/dev/null 2>&1 && [ -s "$REPORT_DIR/backend-market-readiness.json" ]; then
    status=$(jq -r '.status // "UNKNOWN"' "$REPORT_DIR/backend-market-readiness.json")
    [ "$status" = "MARKET_DEPLOYABLE" ] && pass "backend market readiness is MARKET_DEPLOYABLE" || fail "backend market readiness is $status"
  fi
fi

if [ -z "$EDGE_URL" ]; then warn "EDGE_URL not set; Edge runtime market checks skipped"; else
  EDGE_URL="${EDGE_URL%/}"
  check_url edge-health-ready "$EDGE_URL/health/ready"
  check_url edge-market-readiness "$EDGE_URL/api/edge/market-readiness"
  check_url edge-metrics "$EDGE_URL/metrics"
  if command -v jq >/dev/null 2>&1 && [ -s "$REPORT_DIR/edge-market-readiness.json" ]; then
    status=$(jq -r '.status // "UNKNOWN"' "$REPORT_DIR/edge-market-readiness.json")
    [ "$status" = "MARKET_EDGE_READY" ] && pass "edge market readiness is MARKET_EDGE_READY" || fail "edge market readiness is $status"
  fi
fi

if [ "$failures" -gt 0 ]; then log "Market preflight failed with $failures issue(s)."; exit 1; fi
log "Market preflight passed."
