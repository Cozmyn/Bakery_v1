# Industrial Acquisition Market Deployment Acceptance

## Market acceptance definition
The acquisition system can be marked market-deployable only when both readiness endpoints pass:

- Backend: `GET /acquisition/market-readiness` returns `MARKET_DEPLOYABLE`.
- Edge: `GET /api/edge/market-readiness` returns `MARKET_EDGE_READY`.

## Required release evidence records
Record the following as `IndustrialAcquisitionSatEvidence` with status `PASS`:

- `MARKET_24H_ENDURANCE_RUN`
- `MARKET_INSTALL_UPGRADE_ROLLBACK`
- `MARKET_BACKUP_RESTORE_REHEARSAL`
- `MARKET_LOAD_TEST`
- `MARKET_GRAFANA_ALERTS_VALIDATED`
- `MARKET_EDGE_HOST_VALIDATION`
- `MARKET_SECURITY_REVIEW`
- `MARKET_LOCALIZATION_REVIEW`
- `HARDWARE_VALIDATION` for each device
- `HIL_POWER_CYCLE`
- `HIL_RULER_UNPLUG`
- `HIL_ENCODER_NOISE`
- `HIL_DB_BACKPRESSURE`
- `HIL_EDGE_RESTART`
- `HIL_BACKEND_RESTART`
- `HIL_VIS_TIMEOUT`

## 24-hour endurance acceptance
The 24-hour evidence row must include:

- `DurationHours >= 24`
- `BeltSpeedMps >= 2.950`
- `AllDevicesActive = true`
- `MinimumProfileFidelityPct >= 98.00`
- `DroppedFrameCount = 0`
- `MissedTriggerCount = 0`
- `RawRingBufferMaxFillPct <= 85.00`

## Storage acceptance
The market storage lifecycle gate requires TimescaleDB fact hypertables:

- `IndustrialCameraHealthFacts`
- `IndustrialPieceAcquisitionMetricFacts`

Operational EF tables keep their idempotency constraints. Fact tables are trigger-fed and optimized for retention/compression/observability.

## Operator acceptance
The `/acquisition` page must show:

- Market readiness gates
- Pilot/SAT readiness gates
- Camera state and real/simulator source indication
- 3D calibration baseline status
- Piece candidate quality and rejected-blob reasons
- Device alarms and live health evidence

## Deployment modes
- Production hardware Edge: Windows service with SICK SDK and isolated NICs.
- Simulator/dev Edge: Docker compose profile only. Simulator must not be accepted as real production hardware.

## Release packaging
Before customer delivery run:

```bash
bash scripts/ci/check_market_phase3_assets.sh
bash scripts/ops/acquisition_market_preflight.sh
bash scripts/release/generate_market_release_manifest.sh
```

On the Edge PC run:

```powershell
.\scripts\windows\configure_edge_host.ps1
.\scripts\windows\install_edge_service.ps1
.\scripts\windows\validate_edge_hardware.ps1
```
