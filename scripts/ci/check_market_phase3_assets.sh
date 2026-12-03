#!/usr/bin/env bash
set -euo pipefail
required=(
  backend/Database/Migrations/20260605_000023_market_acquisition_timeseries_observability.sql
  backend/Database/Rollbacks/20260605_000023_market_acquisition_timeseries_observability.rollback.sql
  backend/Controllers/IndustrialAcquisitionMarketReadinessController.cs
  backend/Services/Acquisition/IndustrialAcquisitionMarketReadinessService.cs
  edge/Bakery.Acquisition.Edge/Services/EdgeMarketReadinessService.cs
  infra/grafana/dashboards/bakery-acquisition-market-dashboard.json
  infra/prometheus/rules/bakery-acquisition-market-alerts.yml
  scripts/windows/validate_edge_hardware.ps1
  scripts/windows/configure_edge_host.ps1
  scripts/load/acquisition_ingest_load_test.py
  scripts/ops/acquisition_market_preflight.sh
  scripts/ops/acquisition_endurance_24h.sh
  docs/INDUSTRIAL_ACQUISITION_MARKET_PHASE3_DELIVERY.md
  docs/INDUSTRIAL_ACQUISITION_MARKET_DEPLOYMENT_ACCEPTANCE.md
)
missing=0
for f in "${required[@]}"; do
  if [ -f "$f" ]; then echo "PASS: $f"; else echo "FAIL: missing $f"; missing=$((missing+1)); fi
done
if ! grep -q "IndustrialCameraHealthFacts" backend/Services/HealthChecks.cs; then
  echo "FAIL: Timescale readiness does not include market fact hypertables"; missing=$((missing+1))
fi
if ! grep -q "getIndustrialMarketReadiness" frontend/src/components/api.ts; then
  echo "FAIL: frontend API lacks market readiness client"; missing=$((missing+1))
fi
if [ "$missing" -gt 0 ]; then exit 1; fi
