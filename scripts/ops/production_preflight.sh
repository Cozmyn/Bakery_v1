#!/usr/bin/env bash
set -euo pipefail

# Production preflight for Bakery AI Advisor.
# This script is intentionally read-only. It validates configuration files,
# renders Docker Compose, and optionally checks live runtime endpoints.
#
# Common usage:
#   ENV_FILE=.env.production bash scripts/ops/production_preflight.sh
#   BACKEND_URL=https://bakery.example.com FRONTEND_URL=https://bakery.example.com bash scripts/ops/production_preflight.sh
#
# Optional variables:
#   ENV_FILE              Defaults to .env.production
#   COMPOSE_FILES         Defaults to "-f docker-compose.yml -f docker-compose.prod.yml"
#   SKIP_DOCKER_CONFIG    Set true to skip docker compose config rendering
#   BACKEND_URL           Optional backend public URL for runtime checks
#   FRONTEND_URL          Optional frontend public URL for runtime checks
#   REQUIRE_RUNTIME       Set true to fail if BACKEND_URL/FRONTEND_URL are missing

ENV_FILE="${ENV_FILE:-.env.production}"
COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml -f docker-compose.prod.yml}"
SKIP_DOCKER_CONFIG="${SKIP_DOCKER_CONFIG:-false}"
REQUIRE_RUNTIME="${REQUIRE_RUNTIME:-false}"
BACKEND_URL="${BACKEND_URL:-}"
FRONTEND_URL="${FRONTEND_URL:-}"
REPORT_DIR="${REPORT_DIR:-artifacts/release-evidence}"
REPORT="$REPORT_DIR/production-preflight.txt"

mkdir -p "$REPORT_DIR"
: > "$REPORT"

failures=0

log() {
  printf '%s\n' "$*" | tee -a "$REPORT"
}

fail() {
  log "FAIL: $*"
  failures=$((failures + 1))
}

pass() {
  log "PASS: $*"
}

warn() {
  log "WARN: $*"
}

require_command() {
  if command -v "$1" >/dev/null 2>&1; then
    pass "command available: $1"
  else
    fail "required command missing: $1"
  fi
}

get_env_value() {
  local key="$1"
  awk -F= -v k="$key" '
    $0 ~ /^[[:space:]]*#/ { next }
    $1 == k {
      value=$0
      sub("^[^=]*=", "", value)
      gsub(/^[[:space:]]+|[[:space:]]+$/, "", value)
      gsub(/^\"|\"$/, "", value)
      print value
    }
  ' "$ENV_FILE" | tail -n 1
}

require_env_value() {
  local key="$1"
  local value
  value="$(get_env_value "$key" || true)"
  if [ -z "$value" ]; then
    fail "$ENV_FILE must set $key"
    return
  fi

  case "$value" in
    *CHANGE_ME*|*changeme*|*example.invalid*|*localhost*|app|bakery|admin|password|secret)
      fail "$key appears to use a placeholder or local-only value"
      ;;
    *)
      pass "$key is set"
      ;;
  esac
}

log "Bakery AI Advisor production preflight"
log "UTC: $(date -u +%Y-%m-%dT%H:%M:%SZ)"
log "ENV_FILE: $ENV_FILE"

require_command awk
require_command curl

if [ ! -f "$ENV_FILE" ]; then
  fail "environment file not found: $ENV_FILE"
else
  pass "environment file exists: $ENV_FILE"
  require_env_value APP_PUBLIC_BASE_URL
  require_env_value APP_ALLOWED_HOSTS
  require_env_value ALLOWED_ORIGINS
  require_env_value POSTGRES_DB
  require_env_value POSTGRES_USER
  require_env_value POSTGRES_PASSWORD
  require_env_value REDIS_PASSWORD
  require_env_value JWT_ISSUER
  require_env_value JWT_AUDIENCE
  require_env_value JWT_SECRET

  jwt_secret="$(get_env_value JWT_SECRET || true)"
  if [ -n "$jwt_secret" ] && [ "${#jwt_secret}" -lt 32 ]; then
    fail "JWT_SECRET must be at least 32 characters"
  elif [ -n "$jwt_secret" ]; then
    pass "JWT_SECRET length is acceptable"
  fi
fi

if [ "$SKIP_DOCKER_CONFIG" = "true" ]; then
  warn "docker compose config rendering skipped by SKIP_DOCKER_CONFIG=true"
else
  require_command docker
  if command -v docker >/dev/null 2>&1; then
    # shellcheck disable=SC2086
    if docker compose --env-file "$ENV_FILE" $COMPOSE_FILES config >/tmp/bakery-production-compose.rendered.yml; then
      pass "docker compose production configuration renders successfully"
    else
      fail "docker compose production configuration failed to render"
    fi
  fi
fi

check_url() {
  local description="$1"
  local url="$2"
  if curl --fail --silent --show-error --max-time 15 "$url" >/tmp/bakery-preflight-response.txt; then
    pass "$description returned successfully"
  else
    fail "$description failed: $url"
  fi
}

if [ -z "$BACKEND_URL" ] && [ -z "$FRONTEND_URL" ]; then
  if [ "$REQUIRE_RUNTIME" = "true" ]; then
    fail "runtime checks required but BACKEND_URL and FRONTEND_URL are not set"
  else
    warn "runtime checks skipped because BACKEND_URL and FRONTEND_URL are not set"
  fi
fi

if [ -n "$BACKEND_URL" ]; then
  BACKEND_URL="${BACKEND_URL%/}"
  check_url "backend liveness" "$BACKEND_URL/health/live"
  check_url "backend readiness" "$BACKEND_URL/health/ready"
  check_url "backend metrics" "$BACKEND_URL/metrics"
fi

if [ -n "$FRONTEND_URL" ]; then
  FRONTEND_URL="${FRONTEND_URL%/}"
  check_url "frontend health" "$FRONTEND_URL/healthz"
fi

if [ "$failures" -gt 0 ]; then
  log "Production preflight failed with $failures issue(s)."
  exit 1
fi

log "Production preflight passed."
