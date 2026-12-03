# Industrial Camera Acquisition - Phase 5 Delivery

Date: 2026-06-03  
Scope: Stability hardening for Edge acquisition: reconnect, backpressure, dead-letter, raw ring buffer, metrics and alarms.

## Implemented

- Added `EdgeDeviceStreamSupervisor` hosted service.
  - Starts Ruler and Inspector sessions only after an operator/engineering start request.
  - Uses bounded reconnect backoff.
  - Marks devices `BLOCKED`, `DEGRADED`, or `FAULTED` instead of pretending hardware is present.
  - Keeps production mode fail-closed behavior when SICK SDK or physical hardware is unavailable.
- Hardened backend publishing.
  - Converted health publication into normalized Edge ingest batches for `POST /acquisition/ingest/batch`.
  - Added bounded queue capacity, retry with exponential backoff, backlog visibility and local dead-letter JSONL files.
  - Added raw capture reference publishing support without storing raw captures in PostgreSQL.
- Hardened raw ring buffer.
  - Added TTL sweep plus byte-quota eviction.
  - Added fill percentage/status snapshot and `/api/edge/raw-ring-buffer` endpoint.
  - Kept storage as local Edge NVMe references only.
- Added alarm evaluation.
  - `HARDWARE_BLOCKED`
  - `CAMERA_FAULTED`
  - `STALE_DEVICE_HEALTH`
  - `DROPPED_FRAMES`
  - `MISSED_TRIGGERS`
  - `NO_PROFILES_WHILE_ENCODER_MOVING`
  - `LOW_PROFILE_FIDELITY`
  - `VIS_RESULT_MISSING`
  - `EDGE_BACKLOG_HIGH`
  - `RAW_RING_BUFFER_HIGH` / `RAW_RING_BUFFER_CRITICAL`
- Added observability metrics surface.
  - `camera_connected{deviceKey}`
  - `camera_state{deviceKey}`
  - `camera_profile_rate_hz{deviceKey}`
  - `camera_read_frame_buffers_total{deviceKey}`
  - `camera_read_profiles_total{deviceKey}`
  - `camera_valid_profiles_total{deviceKey}`
  - `camera_dropped_frames_total{deviceKey}`
  - `camera_missed_triggers_total{deviceKey}`
  - `camera_resend_packets_total{deviceKey}`
  - `camera_last_event_age_seconds{deviceKey}`
  - `encoder_position_mm{encoderKey}`
  - `encoder_speed_mps{encoderKey}`
  - `acquisition_edge_backlog_count`
  - `acquisition_edge_deadletter_count`
  - `acquisition_raw_ring_buffer_fill_pct`
- Added Edge endpoints.
  - `GET /api/edge/alarms`
  - `GET /api/edge/deadletters`
  - `GET /api/edge/raw-ring-buffer`
- Added Phase 5 static tests.
  - `backend.Tests/IndustrialAcquisitionPhase5StabilityTests.cs`
- Added hardware validation checklist.
  - `docs/validation/INDUSTRIAL_CAMERA_ACQUISITION_PHASE5_HIL_CHECKLIST.md`

## Safety and anti-demo behavior

Phase 5 still does not mark SICK Ruler or Inspector83x adapters as complete. The sandbox has no SICK 3D Stream SDK runtime and no physical cameras. Missing SDK, missing VIS protocol, camera unplug, and backend publish failure paths now produce explicit blockers, alarms, fault/degraded states, backoff and dead-letter evidence. Simulator data remains allowed only for tests and is not emitted as real production hardware.

## Validation performed in this environment

- JSON parsing for Edge appsettings.
- Static C# brace-balance check for all Edge and backend test files.
- Static test inventory check for Phase 5 markers.

`dotnet build` and `dotnet test` could not be run in this sandbox because the .NET SDK is not installed.

## Remaining blockers for pilot use

- Install SICK 3D Stream SDK / Stream Setup / GenTL producer on the industrial Edge PC.
- Bind a real `ISickGenIStreamApi` implementation to vendor SDK calls.
- Select and validate the Inspector83x result protocol and bind a real `IInspector83xTransport` implementation.
- Run 30-minute single-camera Ruler 6 kHz tests and multi-device load tests.
- Validate NIC jumbo frames, receive buffers, private subnets and firewall isolation on the actual Edge host.
- Complete Phase 6 SAT: 8-hour run at 3 m/s with all four devices active and accepted-piece fidelity evidence.
