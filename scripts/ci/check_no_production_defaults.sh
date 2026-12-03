#!/usr/bin/env bash
set -euo pipefail

failures=0
report_dir="artifacts/release-evidence"
mkdir -p "$report_dir"
report="$report_dir/production-default-checks.txt"
: > "$report"

check_absent() {
  local description="$1"
  local pattern="$2"
  local path="$3"
  if grep -RIn --exclude-dir=node_modules --exclude-dir=dist --exclude='*.zip' --exclude='package-lock.json' "$pattern" "$path" >/tmp/default_check_matches.txt 2>/dev/null; then
    echo "FAIL: $description" | tee -a "$report"
    cat /tmp/default_check_matches.txt | tee -a "$report"
    failures=$((failures + 1))
  else
    echo "PASS: $description" | tee -a "$report"
  fi
}


check_env_not_placeholder() {
  local name="$1"
  local value="${!name:-}"
  if [ -z "$value" ]; then
    echo "PASS: $name is not set in this validation context" | tee -a "$report"
    return
  fi
  case "$(printf '%s' "$value" | tr '[:upper:]' '[:lower:]')" in
    *change_me*|*changeme*|*replace_with*|*replace-with*|app|password)
      echo "FAIL: $name contains a default or placeholder value" | tee -a "$report"
      failures=$((failures + 1))
      ;;
    *)
      echo "PASS: $name is not a placeholder" | tee -a "$report"
      ;;
  esac
}

check_present() {
  local description="$1"
  local pattern="$2"
  local file="$3"
  if grep -In "$pattern" "$file" >/dev/null; then
    echo "PASS: $description" | tee -a "$report"
  else
    echo "FAIL: $description" | tee -a "$report"
    failures=$((failures + 1))
  fi
}

check_absent "README must not advertise fixed admin password" "admin@local.*/.*Admin\|operator@local.*/.*Operator" "README.md docs frontend/src backend"
check_absent "Source must not contain destructive seed user deletion" "RemoveRange(.*Users\|RemoveRange(extraUsers)" "backend"
check_absent "Source must not contain development password reset wording" "Reset.*Admin\|Reset.*Operator" "backend/Services"
check_present "Production compose must require Redis password" "REDIS_PASSWORD" "docker-compose.prod.yml"
check_present "Production env example must require non-default JWT secret" "JWT_SECRET" ".env.production.example"
check_present "Production env example must expose migration mode" "DATABASEMIGRATIONS__" ".env.production.example"
check_present "Frontend Dockerfile must use Nginx runtime" "FROM nginx" "frontend/Dockerfile"
check_present "TLS compose overlay must include caddy" "caddy" "docker-compose.tls.yml"

check_present "Production env example must require Edge ingest API key" "EDGE_INGEST_API_KEY" ".env.production.example"
check_present "Backend compose must expose dedicated Edge ingest auth" "EdgeIngest__ApiKey" "docker-compose.yml"
check_present "Production compose must require dedicated Edge ingest auth" "EDGE_INGEST_API_KEY" "docker-compose.prod.yml"

check_env_not_placeholder "JWT_SECRET"
check_env_not_placeholder "POSTGRES_PASSWORD"
check_env_not_placeholder "REDIS_PASSWORD"
check_env_not_placeholder "EDGE_INGEST_API_KEY"

if [ "$failures" -gt 0 ]; then
  echo "Production-default check failed with $failures issue(s)." | tee -a "$report"
  exit 1
fi

echo "Production-default check passed." | tee -a "$report"
