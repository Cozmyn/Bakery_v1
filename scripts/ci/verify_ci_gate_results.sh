#!/usr/bin/env bash
set -euo pipefail

failed=0
check_result() {
  local name="$1"
  local value="${2:-}"
  case "$value" in
    success)
      echo "PASS: $name"
      ;;
    *)
      echo "FAIL: $name result is '${value:-missing}'"
      failed=1
      ;;
  esac
}

check_result "backend" "${BACKEND_JOB_RESULT:-}"
check_result "frontend" "${FRONTEND_JOB_RESULT:-}"
check_result "compose-validation" "${COMPOSE_JOB_RESULT:-}"
check_result "docker-build" "${DOCKER_JOB_RESULT:-}"

exit "$failed"
