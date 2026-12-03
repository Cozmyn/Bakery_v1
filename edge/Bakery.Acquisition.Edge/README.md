# Bakery.Acquisition.Edge

Phase 2 Edge Acquisition Service skeleton for the Bakery AI Advisor industrial acquisition upgrade.

## Purpose

This process is intended to run on the industrial Edge PC close to the cameras. It owns hardware discovery, camera connection, SDK frame/result access, encoder synchronization, raw ring buffer references and health publication. The browser/frontend must never connect directly to cameras.

## Phase 2 status

This project is a production-oriented skeleton with fail-closed SDK/hardware blocker seams. It does **not** claim real camera integration is complete in this environment.

Implemented in Phase 2:

- Windows-service-capable ASP.NET Core host named `Bakery.Acquisition.Edge`.
- `/health/live`, `/health/ready`, `/api/edge/health`, `/api/edge/devices`, `/api/edge/blockers` endpoints.
- Control endpoint guard for `/api/edge/acquisition/start` and `/api/edge/acquisition/stop`.
- SICK Ruler adapter boundary through `ISickGenIStreamApi`.
- Inspector83x adapter boundary through `IInspector83xTransport`.
- Explicit `MissingSickGenIStreamApi` and `MissingInspector83xTransport` implementations that return blockers instead of fake data.
- Edge health contracts carrying device state, frame/profile counters, missed triggers, dropped frames, resend packets, encoder values, config/calibration identity and blockers.
- NVMe/local filesystem raw ring buffer reference store that returns object keys and TTL metadata only.
- Backend publisher queue skeleton with bounded backlog; publishing is disabled by default until backend ingest endpoints are implemented.
- NIC validation surface for link presence/speed plus explicit warnings for jumbo frame and receive-buffer evidence that must be validated on the Edge PC.

## Required production dependencies before enabling hardware mode

1. SICK 3D Stream SDK and Stream Setup installed on the Edge PC.
2. GenIStream / GenTL runtime accessible to the adapter binding.
3. Three physical SICK Ruler3120/Ruler3000 devices on isolated NICs/subnets:
   - `P1_RULER` on `192.168.10.0/24`
   - `P2_RULER` on `192.168.20.0/24`
   - `P3_RULER` on `192.168.30.0/24`
4. Physical SICK Inspector83x on `192.168.40.0/24` with selected result protocol.
5. Encoder wiring and validation for `ENC_P1`, `ENC_P2`, `ENC_P3`, `ENC_VIS`.
6. NIC tuning evidence: jumbo frames greater than 4200 bytes, receive buffers at least 512, no energy saving, private networks only, firewall allow-list to Edge host.
7. Hardware-in-the-loop validation proving 6000 profiles/s per Ruler at the target ROI with zero dropped frames in the accepted validation window.

## Fail-closed behavior

When the SICK SDK or physical hardware is unavailable, Phase 2 publishes `BLOCKED` device health with explicit blockers. In production mode it must not emit simulator measurements, fake serial numbers, fake firmware versions, fake encoder values, fake config hashes or fake frame/profile counts.

## Next phase

Phase 3 adds backend ingest endpoints, idempotent persistence, read APIs and Edge client/readiness integration. Hardware adapter internals remain blocked until the SICK SDK and cameras are available for validation.

## Phase 5 stability hardening

Phase 5 adds the production stability shell around the Edge service:

- `EdgeDeviceStreamSupervisor` owns start/reconnect loops for Ruler and Inspector devices.
- Backend publication uses a bounded queue, retry, backoff and local dead-letter JSONL files.
- Raw captures remain in the local NVMe ring buffer and are evicted by TTL and byte quota.
- `/api/edge/alarms`, `/api/edge/deadletters` and `/api/edge/raw-ring-buffer` expose operator/engineering evidence.
- Prometheus metrics expose camera state, profile/frame counters, trigger/drop counters, encoder values and Edge backlog.

The service still fails closed when SICK SDK or physical hardware is missing. Do not replace the missing SDK adapters with simulator data in production mode.
