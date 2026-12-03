# Industrial Camera Acquisition - Phase 6 SAT Package

This SAT package is mandatory before industrial pilot deployment. It covers P1_RULER, P2_RULER, P3_RULER and VIS_INSPECTOR.

## SAT entry criteria

- SICK 3D Stream SDK, Stream Setup and GenTL/GigE Vision transport components are installed on the Edge PC.
- Each Ruler camera is discovered by vendor tooling and by Bakery.Acquisition.Edge.
- Inspector83x result protocol is selected, documented and validated.
- One isolated NIC/subnet is configured for each Ruler, plus isolated VIS and plant/API uplink.
- Jumbo frames > 4200 bytes and NIC receive buffers >= 512 are configured and documented with screenshots/exported adapter settings.
- Camera networks are private and not bridged to corporate LAN.
- Reflectance is disabled by default.
- ProfilesPerImage is configured between 600 and 1200.
- Encoder-triggered profile acquisition is verified at target 0.5 mm Y spacing.
- Raw captures are written only to the Edge NVMe ring buffer with TTL/object references persisted to backend.

## 8-hour SAT run

Run the line at 3 m/s with all four devices active for at least 8 continuous hours.

Acceptance target:

- P1_RULER, P2_RULER and P3_RULER sustain profile acquisition at the required rate for accepted pieces.
- Minimum profile fidelity for accepted pieces is >= 98% unless a product-specific deviation is approved.
- DroppedFrameCount is 0 for accepted SAT scope.
- MissedTriggerCount is 0 for accepted SAT scope.
- VIS_INSPECTOR returns expected result records or explicit timeout flags for every expected piece.
- Edge backlog remains inside configured bounds; no critical metadata is lost.
- Backend ingest remains idempotent; restarts do not duplicate piece metrics.
- Frontend shows real device identity and does not label simulator data as real hardware.

Record evidence with:

```http
POST /acquisition/pilot-readiness/evidence
```

Example SAT evidence payload:

```json
{
  "runId": "00000000-0000-0000-0000-000000000000",
  "evidenceType": "SAT_8H_RUN",
  "status": "PASS",
  "durationHours": 8.25,
  "beltSpeedMps": 3.0,
  "allDevicesActive": true,
  "minimumProfileFidelityPct": 98.42,
  "acceptedPieceCount": 12000,
  "rejectedPieceCount": 0,
  "droppedFrameCount": 0,
  "missedTriggerCount": 0,
  "edgeBacklogMaxCount": 150,
  "rawRingBufferMaxFillPct": 23.5,
  "evidenceUri": "sat://bakery-line-1/2026-06-03/sat-8h-run",
  "evidenceHash": "sha256:<external-evidence-hash>",
  "notes": "Attach vendor logs, Edge logs, backend ingest stats, Grafana export and operator signoff outside PostgreSQL."
}
```

## Required HIL/failure tests

Each test must create `PASS`, `FAIL` or `BLOCKED` evidence. `PASS` evidence is required for pilot readiness.

| Evidence type | Required result |
| --- | --- |
| `HIL_POWER_CYCLE` | Camera power cycle during idle reconnects or reports fault cleanly; no crash. |
| `HIL_RULER_UNPLUG` | Device state becomes FAULTED/BLOCKED; backend records gap; UI alerts; AI does not hide missing data. |
| `HIL_ENCODER_NOISE` | MissedTriggerCount increases, fidelity decreases and alert is emitted. |
| `HIL_DB_BACKPRESSURE` | Edge buffers within limits, dead-letters failed publishes and fails safe if backlog exceeds policy. |
| `HIL_REFLECTANCE_BENCHMARK` | Bandwidth/CPU effects measured; reflectance remains disabled unless approved. |
| `HIL_SIMULATOR_PRODUCTION_GUARD` | Production mode refuses simulator-as-real. |
| `HIL_EDGE_RESTART` | Edge restarts without duplicating idempotent piece metrics. |
| `HIL_BACKEND_RESTART` | Backend restarts without losing normalized events beyond bounded Edge retry/dead-letter policy. |
| `HIL_VIS_TIMEOUT` | Missing Inspector83x result creates VIS timeout/missing quality flag and UI alarm. |

## Hardware validation evidence

Create one `HARDWARE_VALIDATION` evidence row per device key:

- `P1_RULER`
- `P2_RULER`
- `P3_RULER`
- `VIS_INSPECTOR`

Ruler evidence must include SICK SDK discovery, firmware/serial/MAC evidence, GenIStream/GenTL streaming, encoder trigger validation, 30-minute single-camera no-drop run, and NIC/subnet validation.

VIS evidence must include Inspector83x IP/MAC/serial evidence, selected result protocol, rule set/SensorApp version, lighting profile, encoder trigger/position evidence and result timeout behavior.

## SAT exit criteria

`GET /acquisition/pilot-readiness?runId={runId}` must return `READY_FOR_INDUSTRIAL_PILOT` before pilot deployment. If it returns `BLOCKED`, do not deploy to production. If it returns `WARNING`, QA and engineering must explicitly sign off the warning with an external approval record.
