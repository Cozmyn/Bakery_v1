#!/usr/bin/env bash
set -euo pipefail

backend_url="${BACKEND_URL:-}"
frontend_url="${FRONTEND_URL:-}"
enforce="${ENFORCE_SMOKE:-false}"
report_dir="artifacts/release-evidence"
mkdir -p "$report_dir"
report="$report_dir/smoke-check.txt"
: > "$report"

fail() {
  echo "FAIL: $*" | tee -a "$report"
  exit 1
}

skip_or_fail() {
  local message="$1"
  if [ "$enforce" = "true" ]; then
    fail "$message"
  fi
  echo "SKIP: $message" | tee -a "$report"
}

if [ -z "$backend_url" ] && [ -z "$frontend_url" ]; then
  skip_or_fail "No BACKEND_URL or FRONTEND_URL provided."
  exit 0
fi

if [ -n "$backend_url" ]; then
  backend_url="${backend_url%/}"
  echo "Checking backend $backend_url/health/live" | tee -a "$report"
  curl --fail --silent --show-error --max-time 15 "$backend_url/health/live" >/tmp/backend_health_live.json
  echo "PASS: backend /health/live returned successfully" | tee -a "$report"

  echo "Checking backend $backend_url/health/ready" | tee -a "$report"
  curl --fail --silent --show-error --max-time 15 "$backend_url/health/ready" >/tmp/backend_health_ready.json
  echo "PASS: backend /health/ready returned successfully" | tee -a "$report"

  echo "Checking backend $backend_url/metrics" | tee -a "$report"
  curl --fail --silent --show-error --max-time 15 "$backend_url/metrics" >/tmp/backend_metrics.txt
  echo "PASS: backend /metrics returned successfully" | tee -a "$report"
fi

if [ -n "$frontend_url" ]; then
  frontend_url="${frontend_url%/}"
  echo "Checking frontend $frontend_url/healthz" | tee -a "$report"
  curl --fail --silent --show-error --max-time 15 "$frontend_url/healthz" >/tmp/frontend_health.txt
  echo "PASS: frontend /healthz returned successfully" | tee -a "$report"
fi
