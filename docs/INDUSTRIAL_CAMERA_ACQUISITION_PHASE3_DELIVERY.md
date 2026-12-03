# Industrial Camera Acquisition - Phase 3 Delivery

Date: 2026-06-03

## Scope

Phase 3 implements the backend ingest and read API layer for normalized industrial acquisition evidence from `Bakery.Acquisition.Edge`. It does not load SICK SDKs in the backend and does not connect directly to cameras. The Edge service remains the owner of SICK Ruler/Inspector hardware communication.

## Implemented

### Ingest contracts and bounded writer

Added backend contracts for normalized Edge payloads:

- `IndustrialAcquisitionIngestRequest`
- `IndustrialDeviceIngestDto`
- `IndustrialEncoderIngestDto`
- `CameraConfigurationSnapshotIngestDto`
- `CameraHealthIngestDto`
- `PieceAcquisitionMetricIngestDto`
- `MeasurementEventIngestDto`
- `VisualDefectEventIngestDto`
- `EncoderEventIngestDto`
- `RawCaptureReferenceIngestDto`

Added `AcquisitionIngestWriter` with a bounded channel sized by `IndustrialAcquisition:IngestQueueCapacity`. It rejects simulator ingest when `IndustrialAcquisition:ProductionMode=true` unless explicitly overridden for non-production test environments. It also validates the four allowed industrial device keys and key fidelity ranges.

Added `AcquisitionIngestBackgroundService` and `AcquisitionIngestRepository` for batched persistence with idempotent write behavior.

### Database migration

Added migration:

- `backend/Database/Migrations/20260603_000020_industrial_acquisition_ingest_pipeline.sql`
- rollback: `backend/Database/Rollbacks/20260603_000020_industrial_acquisition_ingest_pipeline.rollback.sql`

The migration adds:

- `AcquisitionIngestDeadLetters`
- Unique idempotency indexes for:
  - `MeasurementEvents(RunId, DeviceKey, AcquisitionSequence)` when sequence is present
  - `VisualDefectEvents(RunId, DeviceKey, InspectionSequence)` when sequence is present
  - `EncoderEvents(RunId, EncoderId, Sequence)` when sequence is present
  - `CameraHealthEvents(DeviceKey, TsUtc)`
  - `RawCaptureReferences(RunId, PieceUid, DeviceKey, ObjectKey)`

No raw 3D streams, full point clouds, or continuous images are stored in PostgreSQL. Raw capture handling remains TTL/object-reference only.

### Backend APIs

Added ingest and read APIs using the existing route style:

- `POST /acquisition/ingest/batch`
- `GET /acquisition/ingest/status`
- `GET /acquisition/devices`
- `GET /acquisition/devices/{deviceKey}`
- `GET /acquisition/devices/{deviceKey}/health`
- `GET /acquisition/devices/{deviceKey}/config`
- `GET /acquisition/encoders`
- `GET /acquisition/encoders/{encoderKey}/health`
- `GET /pieces/{pieceUid}/acquisition-metrics`
- `GET /runs/{runId}/acquisition-fidelity-summary`

Added guarded admin-only device control endpoints:

- `POST /acquisition/devices/{deviceKey}/connect`
- `POST /acquisition/devices/{deviceKey}/disconnect`
- `POST /acquisition/devices/{deviceKey}/start`
- `POST /acquisition/devices/{deviceKey}/stop`
- `POST /acquisition/devices/{deviceKey}/apply-config`

Normal operators have read-only telemetry access. Device control is `AdminOnly` and passes through `EdgeAcquisitionClient`. Phase 2 Edge only supports global start/stop control, so unsupported device-scoped operations return a fail-closed rejection instead of pretending to control hardware.

### Read model

Added `IndustrialAcquisitionQueryService` to assemble operator/AI evidence from persisted tables:

- Device snapshots with latest health, config hash and last piece fidelity
- Encoder snapshots and latest encoder health
- Per-piece acquisition metrics
- Run-level acquisition fidelity summary

Configured device IP/NIC information is surfaced as configuration, while serial/MAC/firmware remain null until real Edge/hardware evidence ingests those values.

### Readiness and observability

Added `AcquisitionIngestReadinessHealthCheck` to report ingest queue depth, capacity, accepted/written/dead-lettered batches and the last ingest error. It degrades on backlog/dead letters and fails above 90% queue capacity.

## Explicit blockers carried forward

Phase 3 does not complete real hardware acquisition. The following remain blocked until SDK/hardware are available on the industrial Edge PC:

- SICK 3D Stream SDK / GenIStream producer and headers
- Three physical Ruler3120/Ruler3000 cameras
- Physical Inspector83x device and selected result-output protocol
- Hardware encoder validation and missed-trigger tests
- Isolated NIC/subnet validation, jumbo frame validation and receive-buffer evidence
- Hardware-in-the-loop ingest validation at 6 kHz/profile stream rates

## Validation in this sandbox

Performed static checks only because the sandbox does not provide the .NET SDK:

- C# brace-balance checks
- Static route/contract checks through `IndustrialAcquisitionIngestPipelineTests`
- JSON parsing for backend configuration
- Migration/rollback inventory check

`dotnet build` and `dotnet test` must be run on a developer machine or CI runner with .NET 8 installed.

## Phase 3 exit criteria status

- New tables/columns created: complete for Phase 3 migration.
- Idempotent ingest: implemented for measurement, visual defect, encoder event, camera health, raw reference and piece metric keys.
- Simulator and real source modes explicit: implemented in request contract and production rejection guard.
- Per-piece fidelity query works: implemented as `/pieces/{pieceUid}/acquisition-metrics` and `/runs/{runId}/acquisition-fidelity-summary`.
