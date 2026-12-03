# Industrial Camera Acquisition - Phase 1 Delivery

## Status

Phase 1 implemented the schema, model, contract, and safety foundation for industrial acquisition. It does not claim that hardware adapters are complete.

## Implemented

- New migration and rollback:
  - `backend/Database/Migrations/20260603_000019_industrial_camera_acquisition.sql`
  - `backend/Database/Rollbacks/20260603_000019_industrial_camera_acquisition.rollback.sql`
- New EF models:
  - `IndustrialDevice`
  - `EncoderDevice`
  - `CameraConfigurationSnapshot`
  - `CameraHealthEvent`
  - `PieceAcquisitionMetric`
  - `RawCaptureReference`
  - `LineCameraOffset`
- Existing event model extensions:
  - `MeasurementEvent`: camera/device/encoder identity, profile/frame counts, fidelity, config/calibration references and quality flags.
  - `VisualDefectEvent`: VIS device/encoder identity, inspection sequence, frame fidelity, rule set, raw result and quality flags.
  - `EncoderEvent`: encoder identity, raw ticks, delta, position, direction, frequency, quality and Edge sequence.
- Acquisition contracts/options:
  - Industrial device keys for `P1_RULER`, `P2_RULER`, `P3_RULER`, and `VIS_INSPECTOR`.
  - Extended health contract with hardware identity, frame/profile counts, missed trigger count, profile rate, encoder position/speed and last-piece fidelity.
  - Industrial acquisition options for Edge endpoint, production mode, ingest limits, fidelity thresholds and raw capture TTL.
  - Planned descriptors for Edge, Ruler and Inspector adapters remain `IsImplemented=false` until SDK/hardware validation is complete.
- Production safety guard:
  - Simulator start is rejected when `IndustrialAcquisition:ProductionMode=true` and `AllowSimulatorInProduction=false`.
  - Readiness reports unhealthy if simulator is configured as the active source in industrial production mode.
  - Production configuration validator blocks simulator-as-real when industrial production mode is enabled.
- Fidelity calculator:
  - Implements the required expected profile count, profile fidelity, actual-over-expected, effective Y step and grade calculation.
- Tests added:
  - Migration/schema inventory tests.
  - Fidelity formula tests.
  - Production configuration guard test.

## Explicit blockers for later phases

The following are intentionally not marked complete in Phase 1:

1. SICK 3D Stream SDK / GenIStream / GenTL headers, runtime and license are not available in this sandbox.
2. Physical SICK Ruler3120/Ruler3000 cameras are not available for discovery, stream setup, encoder triggering, 6 kHz profile-rate validation or dropped-frame validation.
3. Physical Inspector83x and the selected VIS result protocol are not available for result output, image token TTL, encoder synchronization or timeout validation.
4. NIC tuning cannot be validated here: jumbo frames, receive buffers, one isolated NIC/subnet per camera and firewall rules require the industrial Edge PC.
5. No real camera state, firmware, serial number, MAC address, encoder values, config hashes or calibration versions were invented.

## Validation performed in this environment

- `backend/appsettings.json` was parsed successfully as JSON.
- Static brace-balance check was run across C# files.
- .NET build/tests could not be executed because the sandbox does not include the `dotnet` SDK.

## Next phase requires confirmation

Phase 2 will add the `Bakery.Acquisition.Edge` service skeleton and explicit SDK/hardware blocker seams. It will not fake real SDK calls.
