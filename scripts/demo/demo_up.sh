#!/usr/bin/env bash
set -euo pipefail
ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$ROOT_DIR"

read_demo_env() {
  local key="$1"
  if [ -f .env.demo ]; then
    grep -E "^${key}=" .env.demo | tail -n 1 | cut -d= -f2- || true
  fi
}

echo "[demo] Starting isolated Bakery AI Advisor demo stack..."
docker compose --env-file .env.demo -f docker-compose.demo.yml up -d --build

echo "[demo] Waiting for API readiness..."
for i in $(seq 1 60); do
  if curl -k -fsS https://localhost:6443/health/ready >/dev/null 2>&1; then
    echo "[demo] Ready."
    echo "[demo] UI:  https://localhost:6443"
    echo "[demo] API: https://localhost:6443/health/ready"
    echo "[demo] Direct UI fallback: http://localhost:6173"
    echo "[demo] Direct API fallback: http://localhost:6181"
    echo "[demo] Admin login: admin@local / Admin"
    echo "[demo] Operator login: operator@local / Operator"
    auto_start="${DEMO_AUTO_START_SIMULATOR:-$(read_demo_env DEMO_AUTO_START_SIMULATOR)}"
    auto_start="${auto_start:-true}"
    sim_product="${DEMO_SIM_PRODUCT_CODE:-$(read_demo_env DEMO_SIM_PRODUCT_CODE)}"
    sim_product="${sim_product:-BRD-WHT-500}"
    if [ "$auto_start" = "true" ]; then
      echo "[demo] Auto-starting live simulator for $sim_product..."
      DEMO_SIM_PRODUCT_CODE="$sim_product" ./scripts/demo/start_demo_simulator.sh || echo "[demo] Simulator auto-start failed; run ./scripts/demo/start_demo_simulator.sh manually after login."
    else
      echo "[demo] Simulator auto-start disabled. Run ./scripts/demo/start_demo_simulator.sh when ready."
    fi
    exit 0
  fi
  sleep 2
done

echo "[demo] Stack started, but readiness did not pass within the wait window."
echo "[demo] Run: docker compose --env-file .env.demo -f docker-compose.demo.yml ps"
exit 1
