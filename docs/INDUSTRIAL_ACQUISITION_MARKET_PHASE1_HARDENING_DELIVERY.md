# Industrial Acquisition Market Phase 1 Hardening Delivery

Date: 2026-06-03
Package: `bakery_ai_advisor_industrial_acquisition_market_phase1_hardening.zip`

## Scope

This phase upgrades the Phase 8 package from pilot-style readiness toward a market-deployable foundation. It addresses the Romanian expert review findings that are product-blocking at enterprise quality level: frontend live transport consistency, dependency correctness, Edge ingest security, 3D calibration command safety, Phase 8 quality metric tests, deployment modes, and CI gates.

## Implemented changes

### 1. Frontend dependency and live transport correctness

- Removed the invalid direct `lodash@4.18.1` dependency and upgraded chart dependencies so `npm audit --omit=dev` has no lodash finding.
- Added `@microsoft/signalr@8.0.7`.
- Added `frontend/src/pages/liveSignalR.ts`.
- Updated `frontend/src/pages/live.tsx` so SignalR `/live/hub` is the primary live path.
- Kept legacy REST polling only as degraded fallback if SignalR is disconnected.
- Updated hub documentation to state that SignalR is now the market-ready frontend live transport.

### 2. Dedicated Edge ingest authentication

- Added `EdgeApiKeyAuthenticationHandler`.
- Added `EdgeIngest` authorization policy scoped by `scope=edge.ingest`.
- Changed `POST /acquisition/ingest/batch` from human `AdminOnly` to machine `EdgeIngest`.
- Kept `GET /acquisition/ingest/status` for `OperatorOrAdmin`.
- Added production validation for `EdgeIngest__ApiKey`.
- Added `EdgeIngest` configuration to appsettings and compose files.

### 3. Replay protection and idempotency hardening

- Rejects `Guid.Empty` batch IDs.
- Rejects ingest batches with stale `PublishedAtUtc` outside the replay window.
- Rejects duplicate/replayed batch IDs from the recent in-memory replay window.
- Existing entity-level idempotency remains unchanged.

### 4. 3D calibration command safety

- Added `CalibrationCommands` rate limiter.
- Applied rate limiting to enable/disable/pause/resume/request-next-line.
- Requires a clear audit reason of at least eight characters for every command.
- `Enable()` now clears stale disabled snapshots and resets Ruler previews to `WAITING_FOR_FULL_LINE`.

### 5. Phase 8 quality metric maintainability and tests

- Extracted `RulerPieceSegmentationService` from `Calibration3DPreviewStore.cs`.
- Added `RulerDetailQualityCalculator.cs`.
- Added numeric tests for:
  - single-profile null detail
  - exact 0.5 mm target score
  - above-target score degradation
  - frame-buffer overlap count
  - long profile index gap splitting
  - worst detail / lowest score summary behavior

### 6. Edge deployment modes

- Added `edge/Bakery.Acquisition.Edge/Dockerfile` for simulator/non-hardware Edge mode.
- Added `docker-compose.edge-sim.yml` under `edge-sim` profile.
- Added Windows service install/uninstall scripts:
  - `scripts/windows/install_edge_service.ps1`
  - `scripts/windows/uninstall_edge_service.ps1`

Production hardware Edge remains a Windows service/host-level deployment path because real SICK SDK, GenTL producer and isolated NIC access must be validated on the industrial Edge PC.

### 7. CI and release gates

- Frontend CI now uses `npm ci` and package-lock cache.
- Backend CI builds the Edge project.
- Docker build proof now builds the Edge simulator image.
- Compose validation includes `docker-compose.edge-sim.yml`.
- `check_no_production_defaults.sh` now checks Edge ingest configuration and environment placeholders.

## Explicit non-goals in this phase

- No fake SICK SDK integration was added.
- No production claim is made for real camera acquisition until SDK/hardware/HIL validation is completed.
- Full belt-plane calibrated segmentation is reserved for Market Phase 2.
- Full localization and Grafana/Timescale scale hardening are reserved for Market Phase 3.

## Deployment notes

### Production hardware Edge

1. Install SICK 3D Stream SDK / GenIStream / GenTL producer on the Edge PC.
2. Publish Edge:
   ```powershell
   dotnet publish edge/Bakery.Acquisition.Edge/Bakery.Acquisition.Edge.csproj -c Release -o C:\Bakery\Edge
   ```
3. Install service:
   ```powershell
   scripts\windows\install_edge_service.ps1 -PublishDirectory C:\Bakery\Edge
   ```
4. Configure `EdgeAcquisition__Backend__ApiKey` to match backend `EdgeIngest__ApiKey`.

### Simulator/non-hardware Edge

```bash
docker compose -f docker-compose.yml -f docker-compose.edge-sim.yml --profile edge-sim up -d --build
```

This mode is for contract/dev validation only. It is not hardware proof.

## Remaining market-hardening phases

- Phase 2: calibrated piece/empty-belt segmentation, belt baseline, connected components, camera offset matching, recorded SDK fixtures.
- Phase 3: enterprise observability, TimescaleDB compression, localization, installer evidence, 24-hour endurance and release acceptance.
