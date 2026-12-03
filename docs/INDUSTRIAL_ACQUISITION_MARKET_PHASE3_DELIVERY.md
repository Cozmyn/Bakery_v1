# Industrial Acquisition Market Phase 3 Delivery

## Purpose
Market Phase 3 productizes the industrial acquisition work for enterprise deployment. It adds deployability, observability, storage lifecycle, market-readiness gates, endurance/load-test tooling, Edge host validation and release evidence generation.

## Implemented deliverables

### Runtime readiness and acceptance gates
- Backend endpoint: `GET /acquisition/market-readiness`
- Edge endpoint: `GET /api/edge/market-readiness`
- Frontend acquisition page now displays market-readiness gates before pilot/SAT readiness.
- Market status remains `BLOCKED` until real hardware evidence, active baselines, time-series storage, zero dropped/missed counts and 24-hour evidence are present.

### Storage lifecycle for market scale
- Migration `20260605_000023_market_acquisition_timeseries_observability.sql`
- Rollback `20260605_000023_market_acquisition_timeseries_observability.rollback.sql`
- New TimescaleDB fact hypertables:
  - `IndustrialCameraHealthFacts`
  - `IndustrialPieceAcquisitionMetricFacts`
- Trigger-fed from operational EF tables so existing idempotency constraints are not broken.
- Compression and conservative 400-day retention policies are installed where supported.
- Continuous aggregate: `IndustrialAcquisitionFidelityMinute`.

### Observability
- Grafana dashboard: `infra/grafana/dashboards/bakery-acquisition-market-dashboard.json`
- Prometheus rules: `infra/prometheus/rules/bakery-acquisition-market-alerts.yml`
- Prometheus now scrapes the Edge service in addition to backend.
- Alerts cover non-running cameras, dropped frames, missed triggers, backlog, raw ring pressure and low profile rate.

### Edge host validation and configuration
- `scripts/windows/configure_edge_host.ps1` creates a production Edge configuration fragment.
- `scripts/windows/validate_edge_hardware.ps1` validates .NET runtime, SICK SDK path hints, NICs, camera reachability and Edge readiness.
- The script writes JSON evidence suitable for customer release records.

### Load, endurance and failure evidence
- `scripts/load/acquisition_ingest_load_test.py` posts normalized ingest batches at a target rate without raw point clouds.
- `scripts/ops/acquisition_endurance_24h.sh` samples backend/Edge readiness during a 24-hour market endurance run.
- `scripts/ops/acquisition_failure_matrix.sh` writes the required HIL/failure evidence checklist.
- `scripts/ops/acquisition_market_preflight.sh` performs runtime market preflight checks.
- `scripts/release/generate_market_release_manifest.sh` produces a release manifest with SHA-256 evidence.

### CI evidence
- `scripts/ci/check_market_phase3_assets.sh` validates that all market Phase 3 assets are present.
- CI compose validation now invokes the market Phase 3 asset check.

## What still must be proven on the target hardware
This implementation is feature-complete for Phase 3, but market approval still requires evidence produced on the real industrial environment:
- SICK Ruler SDK/GenIStream hardware streaming at 6 kHz per Ruler.
- Inspector83x result adapter validation.
- Isolated NICs, jumbo frames and receive buffers validated on the Edge PC.
- Active empty-belt baselines for P1/P2/P3.
- 24-hour run at 3 m/s with all devices active, minimum fidelity >=98%, zero dropped frames and zero missed triggers.
- Failure matrix PASS evidence.
- Backup/restore and install/rollback evidence.

The readiness endpoints intentionally remain blocked until that evidence exists. They must not be bypassed for market release.
