#!/usr/bin/env bash
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT_DIR"

echo "[demo] Resetting isolated demo stack and deleting demo-only volumes..."
docker compose --env-file .env.demo -f docker-compose.demo.yml down -v --remove-orphans
"$ROOT_DIR/scripts/demo/demo_up.sh"
