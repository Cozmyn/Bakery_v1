# Industrial Camera Acquisition Phase 5 Hardware-in-the-Loop Checklist

Use this checklist on the industrial Edge PC. Do not mark a real adapter complete from simulator evidence.

## Pre-flight

- Confirm the Edge host has separate private NICs for P1, P2, P3, VIS and plant/API uplink.
- Confirm camera subnets are isolated and not bridged to corporate LAN.
- Confirm jumbo frames greater than 4200 bytes are validated end-to-end for each Ruler NIC.
- Confirm receive buffers are at least 512 and NIC energy-saving features are disabled.
- Confirm SICK Stream Setup discovers each Ruler by IP/MAC on its own NIC.
- Confirm Inspector83x discovery and the selected result protocol are documented.
- Confirm the raw ring buffer path is on local NVMe with enough free space.

## Tests that must pass

| Test | Expected result | Evidence to capture |
| --- | --- | --- |
| Power cycle camera during idle | Device reconnects or reports clean `FAULTED`/`BLOCKED`; Edge does not crash. | Edge logs, `/api/edge/health`, `/api/edge/alarms`. |
| Unplug Ruler during run | Device becomes `FAULTED`; backend records health gap; UI alerts. | CameraHealthEvent rows, alarm JSON, UI screenshot. |
| Encoder noise / missed trigger | `MissedTriggerCount` increases; fidelity decreases; alert emitted. | Edge metrics and piece acquisition metrics. |
| DB slow / backend unavailable | Edge queue remains bounded; retry occurs; dead-letter file created if retries fail. | `/api/edge/deadletters`, dead-letter JSONL, backlog metric. |
| Edge restart | Service restarts cleanly, devices reconnect or publish blockers; no simulator fallback in production. | Windows service log and health endpoint. |
| Backend restart | Edge retries and drains queue or dead-letters after configured policy. | Ingest status and Edge publisher logs. |
| VIS result timeout | `VIS_RESULT_MISSING` quality flag and alarm are emitted; no defect/no-defect is inferred. | Visual defect/health rows and UI alert. |
| Reflectance benchmark | Reflectance disabled by default; enabling it records CPU/bandwidth effect. | Stream Setup capture, NIC counters, Edge metrics. |
| 30-minute single Ruler 6 kHz | No dropped frames; missed triggers are zero unless deliberately injected. | SICK SDK logs, Edge metrics export. |
| Multi-device soak | All four devices active with bounded backlog and no silent data loss. | Edge metrics, backend ingest status, UI dashboard. |

## Pilot acceptance gate

Phase 5 is accepted only when backpressure, reconnect, raw ring buffer, dead-letter, metrics and alarms have physical evidence. If SDK or hardware is missing, keep the matching blocker open and do not present simulator results as production acquisition.
