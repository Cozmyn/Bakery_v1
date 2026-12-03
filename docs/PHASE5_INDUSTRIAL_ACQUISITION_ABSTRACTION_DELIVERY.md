# Phase 5 Delivery - Industrial acquisition abstraction

Date: 2026-06-03  
Project: Bakery AI Advisor / industrial live platform modernization

## Scope

Phase 5 adds a clean acquisition-source abstraction and registers the existing simulator through that abstraction. It does not implement a real SICK Ruler3120, GenICam, PLC, camera, scale, or other hardware driver.

This phase is intentionally additive and low-risk. Existing simulator start/stop endpoints, Phase 2 realtime live state, Phase 3 bucket rollup worker behavior, and Phase 4 TimescaleDB migration behavior are preserved.

## Changed files

Backend additions:

- `backend/Services/Acquisition/AcquisitionContracts.cs`
- `backend/Services/Acquisition/AcquisitionSourceCatalog.cs`
- `backend/Services/Acquisition/SimulatorAcquisitionSource.cs`
- `backend/Services/Acquisition/FutureIndustrialAcquisitionDescriptors.cs`
- `backend/Controllers/AcquisitionController.cs`

Backend updates:

- `backend/Program.cs`
- `backend/Services/SimulatorManager.cs`
- `backend/Services/HealthChecks.cs`
- `backend/appsettings.json`
- `.env.example`

Documentation/tests:

- `docs/RUNTIME_OBSERVABILITY_GUIDE.md`
- `docs/LIVE_PAGE_DATA_SOURCE_MAP.md`
- `docs/PHASE5_INDUSTRIAL_ACQUISITION_ABSTRACTION_DELIVERY.md`
- `frontend/src/pages/phase5.acquisition.guard.test.mjs`

## New backend model

### `IAcquisitionSource`

The new acquisition source interface defines a stable boundary for sources that generate operational events. It includes:

- source descriptor
- source health
- start operation
- stop operation

The interface is intentionally minimal. It does not expose vendor SDK details to controllers, the Live page, analytics, or AI Advisor code.

### `SimulatorAcquisitionSource`

The existing simulator remains the only implemented acquisition source. It is now registered as:

```text
IAcquisitionSource -> SimulatorAcquisitionSource
```

The adapter delegates start/stop to `SimulatorManager` and exposes simulator health. It is still the existing simulator, not a hardware driver.

### Future industrial adapter descriptors

`FutureIndustrialAcquisitionDescriptors` documents planned but non-implemented adapter targets:

- `sick-ruler3120`
- `generic-genicam`

These descriptors are deliberately marked `IsImplemented = false`. They are not registered as live sources and must not be presented as production hardware support.

## New API endpoints

All endpoints require authentication.

| Endpoint | Purpose |
|---|---|
| `GET /acquisition/sources` | Returns implemented sources plus planned non-implemented adapter descriptors. |
| `GET /acquisition/health` | Returns health snapshots for implemented sources. |
| `GET /acquisition/sources/{sourceId}/health` | Returns health for a single implemented source. |

## Health/readiness

Readiness now includes:

```text
acquisition
```

Default behavior:

- If the configured active source is registered and not faulted, readiness can be healthy even when the simulator is stopped.
- This is intentional because an intentionally stopped acquisition source should not necessarily remove an API replica from service.
- If `Acquisition:RequireRunningForReadiness=true`, readiness degrades unless the active source is running.

New config:

```json
"Acquisition": {
  "ActiveSourceId": "simulator",
  "RequireRunningForReadiness": false,
  "StaleAfterSeconds": 30,
  "SimulatorBufferCapacity": 1000
}
```

## Simulator health fields

`SimulatorManager` now tracks acquisition health metadata:

- running/stopped state
- current run id
- last event timestamp
- monotonically increasing simulator event sequence
- pending measurement count
- pending visual defect count
- documented buffer capacity
- dropped-frame counter field, currently zero for simulator
- status message

The simulator still keeps delayed P2/VIS/P3 pending events in memory. Phase 5 makes that visible through acquisition health, but it does not yet replace the simulator pending-event model with a durable queue.

## Reliability impact

Positive:

- Industrial acquisition has a formal boundary instead of being only a simulator-specific service.
- Health/status can be queried without knowing simulator internals.
- Future camera/SDK work has a clear contract for health, capabilities, sequence tracking, buffering, and dropped-frame counters.
- The project no longer has to pretend hardware support exists before real validation.
- Phase 2 Live UI remains decoupled from hardware adapters because it still consumes `ILiveRealtimeService`.

Remaining limitations:

- No real SICK Ruler3120 SDK integration is implemented.
- No GenICam SDK integration is implemented.
- No PLC/scale/camera driver is implemented.
- Simulator delayed downstream events remain in memory until due.
- No durable acquisition queue/backpressure implementation is added yet.
- No site acceptance test or hardware validation has been performed.

## Real hardware requirements before implementation can be claimed

A real SICK/GenICam adapter must be implemented and validated with:

1. Vendor SDK/runtime installation.
2. Camera discovery and connection lifecycle tests.
3. Calibration and coordinate mapping.
4. Trigger/timestamp synchronization with the production line.
5. Sequence number handling.
6. Dropped-frame detection.
7. Bounded buffers and backpressure handling.
8. Error recovery after disconnect/reconnect.
9. Device health reporting.
10. End-to-end simulator/hardware parity checks.
11. Production safety review and site acceptance testing.

Until those are complete, only simulator acquisition is implemented.

## Rollback

No database changes were made in Phase 5.

Rollback is source-only:

1. Remove `backend/Services/Acquisition/*`.
2. Remove `backend/Controllers/AcquisitionController.cs`.
3. Revert `backend/Program.cs` acquisition registrations and readiness check.
4. Revert `backend/Services/SimulatorManager.cs` health metadata additions.
5. Revert `backend/Services/HealthChecks.cs` acquisition readiness check.
6. Remove `Acquisition` config from `backend/appsettings.json` and `.env.example`.
7. Remove Phase 5 docs and guard test.

No database restore is required.

## Test notes

The Phase 5 guard test checks that:

- `IAcquisitionSource` exists.
- `SimulatorAcquisitionSource` implements the acquisition source contract.
- future SICK/GenICam descriptors are explicitly not implemented.
- `/acquisition` endpoints are present and authenticated.
- readiness includes the acquisition check.
- real hardware integration is not falsely claimed.

Backend build/tests still require a .NET SDK and should be run in the normal CI/developer environment.
