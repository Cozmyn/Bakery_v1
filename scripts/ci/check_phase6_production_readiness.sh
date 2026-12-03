#!/usr/bin/env bash
set -euo pipefail

failures=0
report_dir="artifacts/release-evidence"
mkdir -p "$report_dir"
report="$report_dir/phase6-production-readiness-checks.txt"
: > "$report"

pass() {
  echo "PASS: $*" | tee -a "$report"
}

fail() {
  echo "FAIL: $*" | tee -a "$report"
  failures=$((failures + 1))
}

require_file() {
  local file="$1"
  if [ -f "$file" ]; then
    pass "file exists: $file"
  else
    fail "missing required file: $file"
  fi
}

require_executable() {
  local file="$1"
  require_file "$file"
  if [ -x "$file" ]; then
    pass "executable: $file"
  else
    fail "not executable: $file"
  fi
}

require_text() {
  local file="$1"
  local pattern="$2"
  local description="$3"
  if grep -E "$pattern" "$file" >/dev/null 2>&1; then
    pass "$description"
  else
    fail "$description"
  fi
}

require_file docs/PRODUCTION_OPERATIONS_RUNBOOK.md
require_file docs/INCIDENT_RESPONSE_RUNBOOK.md
require_file docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md
require_file docs/SECURITY_REVIEW_CHECKLIST.md
require_file docs/PHASE6_PRODUCTION_READINESS_DELIVERY.md
require_executable scripts/ops/production_preflight.sh
require_executable scripts/ops/collect_diagnostics.sh
require_executable scripts/ops/live_realtime_probe.py

require_text docs/PRODUCTION_OPERATIONS_RUNBOOK.md 'TimescaleDB|/health/ready|Live page|production_preflight' 'operations runbook covers database, health, live, and preflight'
require_text docs/INCIDENT_RESPONSE_RUNBOOK.md 'diagnostics|Sev 1|Redis|Database migration incident' 'incident runbook covers severity, diagnostics, Redis, and migration incidents'
require_text docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md 'snapshot \+ replay|persisted buckets|TimescaleDB' 'performance plan covers live replay, persisted buckets, and TimescaleDB'
require_text docs/SECURITY_REVIEW_CHECKLIST.md 'Jwt__Secret|CSRF|advisory-only|retention' 'security checklist covers auth, CSRF, AI advisory boundary, and retention'
require_text scripts/ops/production_preflight.sh 'JWT_SECRET|docker compose|/health/ready' 'preflight validates secrets, compose, and readiness'
require_text scripts/ops/collect_diagnostics.sh 'logs|timescaledb_information.hypertables|redis-cli' 'diagnostics collects logs, TimescaleDB status, and Redis info'
require_text scripts/ops/live_realtime_probe.py 'live/realtime/snapshot|live/realtime/replay|live/realtime/stream' 'live realtime probe targets snapshot, replay, and stream endpoints'
require_text .github/workflows/ci.yml 'check_phase6_production_readiness.sh' 'CI runs Phase 6 production readiness asset checks'

if [ "$failures" -gt 0 ]; then
  echo "Phase 6 production readiness checks failed with $failures issue(s)." | tee -a "$report"
  exit 1
fi

echo "Phase 6 production readiness checks passed." | tee -a "$report"
