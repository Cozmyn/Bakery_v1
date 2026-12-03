# Industrial Camera Acquisition - Phase 6 Delivery

Date: 2026-06-03  
Scope: SAT readiness, pilot release evidence, installation/runbook, alarm response and rollback package for Bakery.Acquisition.Edge + backend ingest + frontend operator UI.

## Implemented

- Added SAT/pilot evidence persistence.
  - Migration: `backend/Database/Migrations/20260603_000021_industrial_acquisition_sat_readiness.sql`
  - Rollback: `backend/Database/Rollbacks/20260603_000021_industrial_acquisition_sat_readiness.rollback.sql`
  - EF model: `IndustrialAcquisitionSatEvidence`
  - Evidence rows store validation metadata and external evidence references only. They must not contain raw point clouds or full images.
- Added backend pilot-readiness service and APIs.
  - `GET /acquisition/pilot-readiness?runId={runId}` evaluates evidence gates.
  - `POST /acquisition/pilot-readiness/evidence` records QA/SAT/HIL evidence. Admin-only.
  - The readiness API returns `BLOCKED`, `WARNING`, or `READY_FOR_INDUSTRIAL_PILOT` based on actual persisted evidence.
- Added Edge local readiness endpoint.
  - `GET /api/edge/pilot-readiness`
  - Reports Edge production mode, simulator rejection, real hardware verification count, blockers and alarms.
- Added final SAT/runbook documentation.
  - `docs/validation/INDUSTRIAL_CAMERA_ACQUISITION_PHASE6_SAT_PACKAGE.md`
  - `docs/INDUSTRIAL_CAMERA_ACQUISITION_PILOT_RUNBOOK.md`
  - `docs/INDUSTRIAL_CAMERA_ACQUISITION_DEPLOYMENT_ROLLBACK.md`
  - `docs/INDUSTRIAL_CAMERA_ACQUISITION_FINAL_RELEASE_EVIDENCE.md`
- Added Phase 6 static tests.
  - `backend.Tests/IndustrialAcquisitionPhase6SatReadinessTests.cs`

## Pilot readiness gates

The new readiness service intentionally does not declare pilot readiness from configuration alone. It requires evidence for:

1. Simulator-as-real rejection.
2. Industrial production mode enabled for the deployment environment.
3. All four enabled devices with recent connected/running health.
4. Ruler piece metrics with minimum profile fidelity at or above 98% for the selected run/window.
5. Zero dropped frames and zero missed triggers for accepted SAT scope.
6. PASS evidence for an 8-hour SAT run at approximately 3 m/s with all four devices active.
7. PASS hardware validation evidence for every acquisition point.
8. PASS HIL/failure scenario evidence for power cycle, Ruler unplug, encoder noise, DB backpressure, reflectance benchmark, simulator production guard, Edge restart, backend restart and VIS timeout.
9. No open blockers unless formally accepted outside the application evidence store.

## Evidence types

The backend service recognizes these evidence type constants:

- `SAT_8H_RUN`
- `HARDWARE_VALIDATION`
- `HIL_POWER_CYCLE`
- `HIL_RULER_UNPLUG`
- `HIL_ENCODER_NOISE`
- `HIL_DB_BACKPRESSURE`
- `HIL_REFLECTANCE_BENCHMARK`
- `HIL_SIMULATOR_PRODUCTION_GUARD`
- `HIL_EDGE_RESTART`
- `HIL_BACKEND_RESTART`
- `HIL_VIS_TIMEOUT`

## Explicit non-completion boundary

This package is pilot-readiness infrastructure and evidence workflow. It does not fake or claim hardware completion. The SICK 3D Stream SDK, physical Ruler cameras, physical Inspector83x protocol, NIC tuning, encoder wiring and HIL/SAT execution must still be completed on the industrial Edge PC. If those steps are missing, `/acquisition/pilot-readiness` must remain `BLOCKED`.

## Validation performed in this environment

- Static C# brace-balance check across backend and Edge code.
- Static inventory check for Phase 6 migration, rollback, controller, service, model, Edge endpoint and docs.
- JSON parsing for backend and Edge appsettings.
- Zip package creation verification.

`dotnet build` and `dotnet test` could not be run in this sandbox because the .NET SDK is not installed. Full build/test/HIL/SAT must be executed on the industrial development environment before deployment.
