# Industrial Camera Acquisition - Phase 2 Hardware Blockers

This file is intentionally machine-reviewable and human-readable. It documents blockers that must remain visible until the industrial Edge PC, SICK SDK and physical devices are available.

## Blocker: SICK_GENISTREAM_SDK_MISSING

- Missing dependency: SICK 3D Stream SDK, GenIStream, GenTL runtime and vendor transport components on the Edge PC.
- Expected interface: `ISickGenIStreamApi` must discover each Ruler by IP/MAC, open the GenICam device, apply the approved Ruler baseline, start encoder-triggered acquisition and stream SDK frame buffers with profile count, profile indices, encoder metadata, dropped-frame, missed-trigger and resend counters.
- Test plan: install SICK Stream Setup and 3D Stream SDK; discover each Ruler on its isolated NIC; apply persistent IP; run single-camera 6000 profiles/s validation for 30 minutes at target ROI; verify zero dropped frames and validated encoder-triggered 0.5 mm Y step.
- Fallback simulation contract: only non-production simulator tests may emit synthetic data and those events must be labeled simulator. Production mode must publish `BLOCKED`, `DEGRADED` or `FAULTED` and must not emit simulator measurements as real hardware.

## Blocker: INSPECTOR83X_PROTOCOL_MISSING

- Missing dependency: selected Inspector83x result protocol, configured device and physical VIS camera.
- Expected interface: `IInspector83xTransport` must deliver inspection sequence, piece/cohort identity, encoder ticks/position, defect metadata, confidence, rule set/model version, lighting profile, image token TTL, raw result code and result timeout behavior.
- Test plan: choose TCP result output, REST/AppSpace, fieldbus bridge or another vendor-supported integration; configure Inspector83x; validate result messages and `VIS_RESULT_MISSING` timeout behavior with encoder-triggered pieces.
- Fallback simulation contract: only non-production tests may simulate VIS results; production mode must not infer defect/no-defect from synthetic or absent evidence.

## Blocker: ISOLATED_NIC_VALIDATION_MISSING

- Missing dependency: industrial Edge PC NIC configuration evidence.
- Expected interface: each camera has a private isolated subnet/NIC or port, persistent camera IP, firewall isolation, jumbo frames greater than 4200 bytes and receive buffers at least 512 after validation.
- Test plan: record PowerShell/vendor driver evidence for link speed, MTU/jumbo packet test, receive-buffer value, firewall rules, no bridging to corporate LAN and no power-saving features.
- Fallback simulation contract: NIC validation cannot be simulated as real camera transport evidence.

## Blocker: HARDWARE_IN_THE_LOOP_TESTS_NOT_RUN

- Missing dependency: physical Ruler and Inspector devices connected to the Edge PC under production-like line conditions.
- Expected interface: Edge health must report real serial/MAC/firmware/config evidence, profile/frame counts, dropped/missed trigger counters and encoder position from hardware.
- Test plan: unplug, power-cycle, encoder-noise, missed-trigger, DB-slowdown, Edge-restart, backend-restart and VIS-timeout tests must pass and be attached to SAT evidence.
- Fallback simulation contract: simulator parity remains useful for regression tests but is never accepted as pilot hardware validation.
