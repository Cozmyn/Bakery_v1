# Industrial Camera Acquisition - Phase 4 Delivery

Date: 2026-06-03  
Scope: Frontend operator UI for industrial acquisition evidence.

## Implemented

- Added a routed `/acquisition` page in the React frontend.
- Added four industrial device cards for:
  - `P1_RULER`
  - `P2_RULER`
  - `P3_RULER`
  - `VIS_INSPECTOR`
- Each card displays persisted/backend evidence only:
  - device state
  - IP address
  - MAC or serial number
  - protocol
  - last event age
  - link speed
  - profile rate or frame rate
  - encoder identity, position and frequency
  - frame buffer/profile counts
  - dropped frame and missed trigger counts
  - last piece fidelity and grade
  - configuration hash
- Added acquisition alarms panel for:
  - `LOW_PROFILE_FIDELITY`
  - `MISSED_TRIGGERS`
  - `CAMERA_DISCONNECTED`
  - `VIS_RESULT_MISSING`
  - `EDGE_BACKLOG_HIGH`
  - unverified real-hardware source state
- Added typed frontend API methods for the Phase 3 backend endpoints:
  - `GET /acquisition/devices`
  - `GET /acquisition/devices/{deviceKey}`
  - `GET /acquisition/devices/{deviceKey}/health`
  - `GET /acquisition/devices/{deviceKey}/config`
  - `GET /acquisition/encoders`
  - `GET /acquisition/encoders/{encoderKey}/health`
  - `GET /pieces/{pieceUid}/acquisition-metrics`
  - `GET /runs/{runId}/acquisition-fidelity-summary`
- Added admin-only UI command path that calls backend protected control endpoints with an audit reason. Operators remain read-only.
- Added `/live` hardware source indicators for P1/P2/P3/VIS:
  - Real vs simulator/unknown
  - CameraId
  - EncoderId
  - ProfileFidelityPct
  - ReadProfileCount / ExpectedProfileCount when available from persisted piece metrics
  - DetailFidelityGrade
- Added per-piece acquisition detail drawer with:
  - per-device metrics
  - aggregate average/minimum fidelity
  - valid/invalid/missing profile counts
  - effective Y step
  - dropped frames, missed triggers and quality flags
- Added frontend guard test: `frontend/src/pages/acquisition.guard.test.mjs`.

## Safety and anti-demo behavior

The frontend does not connect directly to cameras, GigE Vision, GenICam, raw GVSP, WebRTC or local camera APIs. It only calls authenticated backend APIs and displays persisted evidence. Unknown values remain shown as `unknown`; simulator or unverified sources are explicitly labeled and are not presented as real industrial hardware.

## Validation performed in this environment

- Ran static guard test:
  - `cd frontend && node --test src/pages/acquisition.guard.test.mjs`
- Performed TypeScript parser check with the globally installed `tsc`; this environment has no local `node_modules`, so React type/module resolution errors are expected and unrelated to Phase 4 syntax. No TypeScript syntax errors were reported in the Phase 4 files.

## Remaining blockers for pilot use

- Real hardware evidence still depends on Phase 5 SICK SDK/Inspector integration and hardware-in-the-loop validation.
- Device state, frame/profile counts, firmware, config hashes and encoder values will remain `unknown` until Edge/backend ingest receives validated hardware data.
- Browser/UI cannot and must not validate NIC jumbo frames, isolated subnets or SICK SDK streaming. Those remain Edge/Operations validation tasks.
