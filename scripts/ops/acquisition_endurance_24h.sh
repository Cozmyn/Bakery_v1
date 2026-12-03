#!/usr/bin/env bash
set -euo pipefail

# 24-hour market acceptance monitor. It samples backend/Edge readiness and metrics while hardware runs at production speed.
BACKEND_URL="${BACKEND_URL:?Set BACKEND_URL}"
EDGE_URL="${EDGE_URL:?Set EDGE_URL}"
DURATION_HOURS="${DURATION_HOURS:-24}"
SAMPLE_SECONDS="${SAMPLE_SECONDS:-60}"
REPORT_DIR="${REPORT_DIR:-artifacts/release-evidence/endurance-24h}"
mkdir -p "$REPORT_DIR/samples"
REPORT="$REPORT_DIR/endurance-summary.jsonl"
: > "$REPORT"
end_epoch=$(( $(date +%s) + DURATION_HOURS * 3600 ))
failures=0
sample=0
while [ "$(date +%s)" -lt "$end_epoch" ]; do
  ts=$(date -u +%Y-%m-%dT%H:%M:%SZ)
  sample=$((sample+1))
  backend_file="$REPORT_DIR/samples/backend-market-$sample.json"
  edge_file="$REPORT_DIR/samples/edge-market-$sample.json"
  if ! curl -fsS --max-time 20 "${BACKEND_URL%/}/acquisition/market-readiness" > "$backend_file"; then failures=$((failures+1)); fi
  if ! curl -fsS --max-time 20 "${EDGE_URL%/}/api/edge/market-readiness" > "$edge_file"; then failures=$((failures+1)); fi
  printf '{"tsUtc":"%s","sample":%s,"backendFile":"%s","edgeFile":"%s"}\n' "$ts" "$sample" "$backend_file" "$edge_file" >> "$REPORT"
  sleep "$SAMPLE_SECONDS"
done
printf '{"completedAtUtc":"%s","durationHours":%s,"samples":%s,"failures":%s}\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)" "$DURATION_HOURS" "$sample" "$failures" > "$REPORT_DIR/endurance-result.json"
[ "$failures" -eq 0 ] || exit 1
