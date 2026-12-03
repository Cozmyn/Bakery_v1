# Industrial Camera Acquisition Pilot Runbook

## Purpose

Operate Bakery.Acquisition.Edge, backend ingest and the `/acquisition` operator UI for the industrial camera pilot. The system uses evidence-bound camera data only; simulator data must never be represented as production hardware.

## Installation overview

1. Prepare an industrial Windows Edge PC near the cameras.
2. Install SICK 3D Stream SDK, Stream Setup, required GenTL/GigE Vision transport components, official NIC drivers and Inspector83x/SICK AppSpace tools required by the approved VIS protocol.
3. Configure isolated networks:
   - P1_RULER: `192.168.10.0/24`
   - P2_RULER: `192.168.20.0/24`
   - P3_RULER: `192.168.30.0/24`
   - VIS_INSPECTOR: `192.168.40.0/24`
   - Plant/API uplink: separate NIC, not bridged to camera networks.
4. Configure persistent camera IP addresses.
5. Configure jumbo frames > 4200 bytes, receive buffers >= 512 and disable energy-saving NIC features.
6. Configure Windows firewall so only the Edge host can reach the camera subnets; backend/frontend never connect to GigE Vision cameras.
7. Configure Edge `appsettings.json` for device IPs, NIC names, raw ring buffer root path, backend endpoint and control header.
8. Configure backend `IndustrialAcquisition` options with `ProductionMode=true`, `AllowSimulatorInProduction=false` and the approved Edge endpoint.
9. Apply migrations through the existing migration process.
10. Start backend, Edge and frontend. Verify `/health/ready`, `/api/edge/pilot-readiness` and `/acquisition/pilot-readiness`.

## Normal startup

1. Confirm camera power, encoder wiring and network link lights.
2. Open SICK vendor tools and confirm device discovery.
3. Start backend API.
4. Start Bakery.Acquisition.Edge Windows service.
5. Open `/acquisition` and confirm all four devices are configured.
6. Start acquisition through an admin/engineering control endpoint.
7. Confirm devices become RUNNING with real hardware identity.
8. Start product run.
9. Monitor alarms, profile fidelity, profile counts, missed triggers and dropped frames.

## Normal shutdown

1. Stop the production run.
2. Stop acquisition through admin/engineering endpoint.
3. Wait for Edge backlog to drain.
4. Export SAT/HIL evidence if applicable.
5. Stop Edge service only after acquisition stops.

## Alarm response

| Alarm | Immediate action |
| --- | --- |
| `CAMERA_DISCONNECTED` / `CAMERA_FAULTED` | Stop relying on that device. Check cable, power, NIC link, camera IP and SICK vendor tool discovery. |
| `HARDWARE_BLOCKED` | Missing SDK/protocol/hardware dependency. Do not run pilot until resolved. |
| `DROPPED_FRAMES` | Check NIC saturation, jumbo frames, receive buffers, ProfilesPerImage, ROI, CPU and disk pressure. Treat repeated drops as critical. |
| `MISSED_TRIGGERS` | Check encoder wiring, trigger source, frequency limits, PLC/divider and grounding/noise. |
| `NO_PROFILES_WHILE_ENCODER_MOVING` | Stop line or isolate device. Check encoder-to-camera trigger path and SDK acquisition state. |
| `LOW_PROFILE_FIDELITY` | Review valid/expected profile count, product length, ROI, exposure/laser settings, missing profiles and dropped/missed counters. |
| `VIS_RESULT_MISSING` | Check Inspector83x app/rule set, result protocol, network, trigger timing and timeout configuration. |
| `EDGE_BACKLOG_HIGH` | Check backend health, DB latency, network, bounded queue fill and dead letters. |
| `RAW_RING_BUFFER_HIGH` | Check NVMe free space, TTL sweeper and capture trigger rate. Do not move raw captures into PostgreSQL. |

## Evidence capture

Use `/acquisition/pilot-readiness/evidence` to record SAT and HIL evidence references. Store screenshots, vendor logs, Edge logs, backend logs, Grafana exports and signed SAT forms outside PostgreSQL. Put only metadata, evidence URI and hash in the database.

## AI/operator guardrails

- The AI may reason only from persisted evidence.
- Unknown hardware values must remain unknown.
- If fidelity is low, conclusions must be lower confidence.
- Missing VIS evidence must not be treated as defect/no-defect evidence.
- Simulator source in production blocks production analysis.

## Go/no-go

Before pilot deployment:

```http
GET /acquisition/pilot-readiness?runId={runId}
```

Proceed only when the status is `READY_FOR_INDUSTRIAL_PILOT` and required engineering, QA, operations, security and production signoffs are complete.
