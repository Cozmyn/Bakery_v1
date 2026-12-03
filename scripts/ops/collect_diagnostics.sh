#!/usr/bin/env bash
set -euo pipefail

# Collects operational diagnostics without modifying the system.
# The output may contain sensitive operational metadata and should be handled as restricted evidence.
#
# Usage:
#   BACKEND_URL=https://bakery.example.com FRONTEND_URL=https://bakery.example.com bash scripts/ops/collect_diagnostics.sh
#
# Optional variables:
#   OUTPUT_DIR       Defaults to artifacts/diagnostics/<timestamp>
#   COMPOSE_PROJECT  Defaults to bakery_ai_advisor
#   COMPOSE_FILES    Defaults to "-f docker-compose.yml -f docker-compose.prod.yml"
#   LOG_LINES        Defaults to 500
#   BACKEND_URL      Optional public backend URL
#   FRONTEND_URL     Optional public frontend URL

TS="$(date -u +%Y%m%dT%H%M%SZ)"
OUTPUT_DIR="${OUTPUT_DIR:-artifacts/diagnostics/$TS}"
COMPOSE_PROJECT="${COMPOSE_PROJECT:-bakery_ai_advisor}"
COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml -f docker-compose.prod.yml}"
LOG_LINES="${LOG_LINES:-500}"
BACKEND_URL="${BACKEND_URL:-}"
FRONTEND_URL="${FRONTEND_URL:-}"

mkdir -p "$OUTPUT_DIR"

run_capture() {
  local name="$1"
  shift
  {
    echo "# $name"
    echo "# UTC: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
    "$@"
  } > "$OUTPUT_DIR/$name.txt" 2>&1 || true
}

run_compose_capture() {
  local name="$1"
  shift
  if command -v docker >/dev/null 2>&1; then
    # shellcheck disable=SC2086
    run_capture "$name" docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES "$@"
  else
    echo "docker command not available" > "$OUTPUT_DIR/$name.txt"
  fi
}

cat > "$OUTPUT_DIR/README.txt" <<README
Bakery AI Advisor diagnostics bundle
Created UTC: $TS

Handle this directory as restricted operational evidence.
It can include service names, hostnames, runtime status, logs, and health responses.
It should not be attached to customer tickets without review for secrets or personal data.
README

run_capture uname uname -a
run_capture disk df -h
run_capture memory sh -c 'free -m 2>/dev/null || vm_stat 2>/dev/null || true'
run_compose_capture compose-ps ps
run_compose_capture compose-config config

for service in backend backend-worker frontend db redis db-migrator; do
  run_compose_capture "logs-$service" logs --no-color --tail "$LOG_LINES" "$service"
done

if [ -n "$BACKEND_URL" ]; then
  BACKEND_URL="${BACKEND_URL%/}"
  run_capture backend-health-live curl --fail --silent --show-error --max-time 15 "$BACKEND_URL/health/live"
  run_capture backend-health-ready curl --fail --silent --show-error --max-time 15 "$BACKEND_URL/health/ready"
  run_capture backend-metrics sh -c "curl --fail --silent --show-error --max-time 15 '$BACKEND_URL/metrics' | head -300"
fi

if [ -n "$FRONTEND_URL" ]; then
  FRONTEND_URL="${FRONTEND_URL%/}"
  run_capture frontend-health curl --fail --silent --show-error --max-time 15 "$FRONTEND_URL/healthz"
fi

if command -v docker >/dev/null 2>&1; then
  # shellcheck disable=SC2086
  run_capture db-timescale-status docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T db psql -U "${POSTGRES_USER:-app}" -d "${POSTGRES_DB:-bakery}" -c "SELECT extname, extversion FROM pg_extension WHERE extname = 'timescaledb'; SELECT hypertable_schema, hypertable_name FROM timescaledb_information.hypertables ORDER BY hypertable_name;"
  # shellcheck disable=SC2086
  run_capture db-table-sizes docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T db psql -U "${POSTGRES_USER:-app}" -d "${POSTGRES_DB:-bakery}" -c "SELECT relname, pg_size_pretty(pg_total_relation_size(relid)) AS total_size FROM pg_catalog.pg_statio_user_tables ORDER BY pg_total_relation_size(relid) DESC LIMIT 30;"
  # shellcheck disable=SC2086
  run_capture redis-info docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T redis sh -c 'redis-cli -a "$REDIS_PASSWORD" INFO server memory clients stats persistence 2>/dev/null'
fi

find "$OUTPUT_DIR" -type f -maxdepth 1 -print | sort > "$OUTPUT_DIR/manifest.txt"

echo "Diagnostics written to $OUTPUT_DIR"
