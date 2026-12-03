# Industrial Camera Acquisition Deployment and Rollback

## Deployment sequence

1. Back up PostgreSQL and verify restore rehearsal status.
2. Export current Edge and backend configuration.
3. Apply database migrations in order:
   - `20260603_000019_industrial_camera_acquisition.sql`
   - `20260603_000020_industrial_acquisition_ingest_pipeline.sql`
   - `20260603_000021_industrial_acquisition_sat_readiness.sql`
4. Deploy backend API.
5. Deploy frontend.
6. Deploy `Bakery.Acquisition.Edge` to the industrial Edge PC.
7. Validate health endpoints:
   - Backend `/health/ready`
   - Edge `/health/ready`
   - Edge `/api/edge/pilot-readiness`
   - Backend `/acquisition/pilot-readiness`
8. Run hardware validation and HIL tests.
9. Record evidence rows.
10. Run SAT and record `SAT_8H_RUN` evidence.
11. Approve pilot only when readiness status is `READY_FOR_INDUSTRIAL_PILOT`.

## Rollback principles

- Roll back application traffic before destructive DB rollback.
- Export SAT/HIL evidence before dropping evidence tables.
- Stop Edge acquisition before rolling back backend ingest.
- Preserve raw ring buffer contents until QA confirms whether they are needed for incident investigation.
- Do not switch production to simulator as a fallback.

## Application rollback

1. Stop acquisition from admin control endpoint.
2. Wait for Edge backlog to drain or dead-letter the remaining normalized metadata.
3. Stop Edge Windows service.
4. Roll backend and frontend to the previous artifact.
5. Restore prior backend configuration.
6. Keep camera subnets isolated; do not expose cameras to corporate LAN.

## Database rollback

Rollback scripts are available in `backend/Database/Rollbacks`.

Order for the industrial acquisition additions:

1. `20260603_000021_industrial_acquisition_sat_readiness.rollback.sql`
2. `20260603_000020_industrial_acquisition_ingest_pipeline.rollback.sql`
3. `20260603_000019_industrial_camera_acquisition.rollback.sql`

Before executing rollback:

- Export `IndustrialAcquisitionSatEvidences`.
- Export `AcquisitionIngestDeadLetters`.
- Export `PieceAcquisitionMetrics`, `CameraHealthEvents`, `RawCaptureReferences` and related configuration snapshots for the incident period.
- Confirm no active Edge retry depends on the rows being removed.

## Rollback validation

After rollback:

- Backend `/health/ready` is healthy.
- Frontend loads without acquisition dashboard errors.
- Edge service remains stopped unless redeployed with compatible backend contracts.
- Production mode still rejects simulator-as-real behavior.
- Incident report records what was rolled back, who approved it and whether raw ring buffer data must be retained.
