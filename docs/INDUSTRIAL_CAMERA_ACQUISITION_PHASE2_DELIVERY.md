# Industrial Camera Acquisition - Phase 2 Delivery

## Status

Phase 2 adds the `Bakery.Acquisition.Edge` service skeleton and explicit SDK/hardware blocker contracts. It does not mark industrial hardware adapters as complete because the SICK SDK and physical devices are not available in this environment.

## Implemented

- New Edge project:
  - `edge/Bakery.Acquisition.Edge/Bakery.Acquisition.Edge.csproj`
  - Windows-service-capable ASP.NET Core host named `Bakery.Acquisition.Edge`.
  - Appsettings for the four physical acquisition points: `P1_RULER`, `P2_RULER`, `P3_RULER`, and `VIS_INSPECTOR`.
- Edge health and operator endpoints:
  - `GET /health/live`
  - `GET /health/ready`
  - `GET /api/edge/health`
  - `GET /api/edge/devices`
  - `GET /api/edge/devices/{deviceKey}`
  - `GET /api/edge/blockers`
  - `POST /api/edge/acquisition/start`
  - `POST /api/edge/acquisition/stop`
- Control endpoint guard:
  - POST control endpoints require the configured control header and role value.
  - This is a Phase 2 local guard only; production must still use mTLS, secrets management, audited role-based access and firewall isolation.
- Ruler SDK seam:
  - `ISickGenIStreamApi`
  - `SickRulerCameraClient`
  - `MissingSickGenIStreamApi`
  - Explicit blocker code `SICK_GENISTREAM_SDK_MISSING`.
- Inspector83x seam:
  - `IInspector83xTransport`
  - `Inspector83xResultAdapter`
  - `MissingInspector83xTransport`
  - Explicit blocker code `INSPECTOR83X_PROTOCOL_MISSING`.
- Edge contracts:
  - `EdgeHealthSnapshot`
  - `EdgeDeviceHealthSnapshot`
  - `RulerFrameBufferEnvelope`
  - `PieceAcquisitionMetricEnvelope`
  - `InspectorResultEnvelope`
  - `RawCaptureReferenceEnvelope`
  - `EdgeBlocker`
  - `NicValidationSnapshot`
- Raw ring buffer skeleton:
  - `RawRingBufferStore` writes local NVMe/filesystem payloads and returns object keys, TTL and size metadata only.
  - It does not store continuous raw point clouds or full raw images in PostgreSQL.
- Backend publisher skeleton:
  - `BackendPublisher` uses a bounded queue and HTTP endpoint settings.
  - Publishing is disabled by default until Phase 3 backend ingest endpoints exist.
- NIC validation surface:
  - Discovers the configured NIC by name/description when running on the Edge host.
  - Emits explicit warnings when jumbo frame and receive-buffer settings cannot be proven by portable .NET APIs.
- Hardware blocker register:
  - `docs/INDUSTRIAL_CAMERA_ACQUISITION_PHASE2_HARDWARE_BLOCKERS.md` records missing SDK, hardware, NIC and HIL dependencies with expected interfaces, test plans and fallback simulation contracts.
- Automated static tests:
  - `backend.Tests/EdgeAcquisitionServiceSkeletonTests.cs` validates the Edge project, SDK blocker seams, four device configuration, raw ring buffer and absence of a raw GVSP decoder/fake hardware counts.

## Explicit blockers

The following remain blockers and are intentionally surfaced by Edge health instead of being faked:

1. **SICK 3D Stream SDK / GenIStream / GenTL runtime missing**
   - Expected interface: discover each Ruler by IP/MAC, open the GenICam device, apply configuration, start encoder-triggered acquisition and read SDK frame buffers with profile indices, encoder metadata and dropped/resend/missed-trigger counters.
   - Test plan: install SICK Stream Setup and 3D Stream SDK on the Edge PC, verify vendor tool discovery, run 30-minute single-camera 6000 profiles/s tests, then hardware-in-the-loop adapter tests.
   - Fallback: simulation may run only in non-production tests and must be labeled simulator.

2. **Physical Ruler3120/Ruler3000 cameras unavailable**
   - Expected interface: P1/P2/P3 must stream using GigE Vision/GenICam through SICK GenIStream with encoder-triggered 0.5 mm Y detail.
   - Test plan: verify isolated NIC/subnet per camera, persistent IP, no dropped frames, no missed triggers, profile rate and chunking at 600 to 1200 profiles per image.
   - Fallback: do not emit simulator measurements as real hardware.

3. **Inspector83x result protocol and physical device unavailable**
   - Expected interface: VIS result adapter must read inspection result messages with piece/cohort identity, encoder position, defect metadata, confidence, rule-set/model version, lighting profile, image token TTL and result timeout behavior.
   - Test plan: select TCP result output, REST/AppSpace, fieldbus bridge or vendor-supported protocol; validate VIS result timeout and image token TTL.
   - Fallback: do not emit synthetic defect/no-defect results in production.

4. **NIC tuning cannot be validated in this sandbox**
   - Expected interface: one isolated NIC/subnet per Ruler and VIS, persistent camera IPs, jumbo frames greater than 4200 bytes, receive buffers at least 512, no energy-saving NIC features and firewall isolation.
   - Test plan: perform NIC validation on the industrial Edge PC and attach evidence to SAT.
   - Fallback: publish blocked/degraded health until validated.

## Validation performed in this environment

- Parsed Edge `appsettings.json` successfully as JSON.
- Ran static C# brace-balance checks across backend and Edge C# files.
- Ran static tests by inspection where possible.
- Could not run `dotnet build` or `dotnet test` because this sandbox does not have the .NET SDK installed.

## Phase 3 handoff

Phase 3 should add backend ingest endpoints, idempotent persistence, device/health read APIs, Edge client/readiness integration and audited role-protected backend control stubs. Real hardware adapter internals remain blocked until the SDK and cameras are available.
