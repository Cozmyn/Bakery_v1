#!/usr/bin/env bash
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT_DIR"

docker compose --env-file .env.demo -f docker-compose.demo.yml ps
printf '\nHealth checks:\n'
curl -k -fsS https://localhost:6443/health/live || true
printf '\n'
curl -k -fsS https://localhost:6443/health/ready || true
printf '\n'
