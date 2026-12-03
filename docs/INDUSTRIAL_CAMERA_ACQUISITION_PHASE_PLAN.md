# Industrial Camera Acquisition Upgrade - Phase Plan

Authoritative reference: `Industrial Camera Acquisition - Implementation Specification`, version 1.0, generated 2026-06-03.

This plan implements the SICK Ruler3120/Ruler3000 + Inspector83x acquisition upgrade in six confirmation-gated phases. Each phase produces an updated zip and waits for explicit approval before the next phase starts.

## Phase 1 - Data foundation, contracts, and production simulator guard

Exit criteria:
- Add database migration `20260603_000019_industrial_camera_acquisition.sql` and rollback.
- Add EF models for industrial devices, encoders, camera configuration snapshots, camera health events, piece acquisition metrics, raw capture references, and line camera offsets.
- Extend MeasurementEvent, VisualDefectEvent, and EncoderEvent with the required industrial fields.
- Add industrial acquisition options, source descriptors, source health fields, and a production guard that rejects simulator-as-real operation.
- Add deterministic fidelity calculation tests using the required 0.5 mm formula.

Scope boundary:
- No hardware adapter is marked implemented in this phase.
- No SDK calls are faked.
- Simulator support remains available for development and automated tests.

## Phase 2 - Edge service skeleton and SDK/hardware blocker contracts

Status: Implemented in `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE2_DELIVERY.md`.

Exit criteria:
- Add `Bakery.Acquisition.Edge` worker service project.
- Add typed interfaces for `SickRulerCameraClient`, `RulerFrameReader`, `PieceSegmenter`, `FidelityCalculator`, `InspectorClient`, `RawRingBufferStore`, `BackendPublisher`, and `HealthPublisher`.
- Add SICK SDK binding seam that fails closed when the vendor SDK is missing.
- Add hardware validation checklist and explicit blocker files for missing SDK/cameras.
- Add simulator parity fixtures that cannot be enabled in production mode.

## Phase 3 - Backend ingest pipeline and read APIs

Status: Implemented in `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE3_DELIVERY.md`.

Exit criteria:
- Add Edge HTTP/gRPC ingest contracts and authenticated ingest controller.
- Add bounded channel writer, batch persistence, idempotency keys, retry/dead-letter handling, and metrics.
- Add read-only APIs for devices, encoders, configs, health, per-piece acquisition metrics, and run fidelity summaries.
- Add role-protected/audited control endpoint stubs that remain disabled until Edge hardware validation passes.

## Phase 4 - Frontend operator acquisition UI

Status: Implemented in `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE4_DELIVERY.md`.

Exit criteria:
- Add `/acquisition` page with four device cards: P1_RULER, P2_RULER, P3_RULER, VIS_INSPECTOR.
- Show real source identity, state, IP/MAC/serial, protocol, last event age, profile rate/fps, encoder position/speed, dropped frames, missed triggers, config hash, and fidelity status.
- Add live-page hardware source indicators and per-piece acquisition metric drawer.
- Add visible alarms for low fidelity, missed triggers, dropped frames, disconnected cameras, VIS result missing, and Edge backlog high.

## Phase 5 - Edge hardware adapters and ring buffer

Status: Stability hardening implemented in `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE5_DELIVERY.md`; real SDK/hardware binding remains blocked until vendor SDK and physical cameras are available.

Exit criteria:
- Integrate SICK 3D Stream SDK / GenIStream / GenTL for Ruler cameras when SDK and hardware are supplied.
- Implement Inspector83x result adapter using the selected approved protocol.
- Implement NVMe raw ring buffer with TTL/object references only.
- Implement reconnect, backpressure, dead-letter, structured logs, and hardware health publication.
- Stop with explicit blockers rather than fake completion if SDK/cameras are unavailable.

## Phase 6 - Industrial validation, SAT, runbooks, and release evidence

Status: Pilot-readiness evidence workflow, SAT package, runbook and rollback package implemented in `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE6_DELIVERY.md`. Real SAT execution remains a hardware-site activity.

Exit criteria:
- Execute reconnect, unplug, power-cycle, encoder-noise, VIS-timeout, DB-slowdown, Edge-restart, backend-restart, and load tests.
- Validate 8-hour run target at 3 m/s with all four devices active.
- Produce SAT evidence, installation/runbook, rollback, alarms, cybersecurity/network isolation checklist, and pilot release notes.
- Require engineering/production/QA/safety/IT-security signoff before industrial pilot deployment.
