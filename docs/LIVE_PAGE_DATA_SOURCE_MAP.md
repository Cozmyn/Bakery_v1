# Live Page Data Source and Polling Map

Project: Bakery AI Advisor / industrial live platform modernization  
Phase: 5 - Industrial acquisition abstraction  
Date: 2026-06-03

## Phase 5 note

Phase 5 does not change the Live page realtime architecture from Phase 2 or the TimescaleDB storage model from Phase 4. It adds a formal acquisition-source abstraction so simulator and future industrial device adapters have clear health, sequence, and capability contracts.

## Purpose

This file records the Live page data sources after Phase 2. The Phase 2 change is intentionally additive and rollback-safe: the legacy REST endpoints remain available, but the browser now prefers a live snapshot/replay stream backed by `ILiveRealtimeService`.

## Phase 2 live path

```text
Acquisition source (currently SimulatorAcquisitionSource) / manual live input / prompt worker / alert worker / run actions
  -> existing simulator loop publishes DB + live events
  -> ILiveRealtimeService
  -> Redis snapshot key: bakery:live:v1:snapshot
  -> Redis stream key: bakery:live:v1:events
  -> authenticated /live/realtime/stream SSE-over-fetch
  -> optional /live/hub SignalR endpoint for future clients
  -> Live page applies snapshot, point, telemetry, VIS, prompt, alert, and run updates
```

The React client stays on authenticated SSE-over-fetch because the project does not currently include the JavaScript SignalR client dependency. A backend SignalR hub is still exposed at `/live/hub` for future frontend or industrial clients using the same live event contract.

## Current Live page calls

| UI data | Phase 2 primary source | Fallback source | Browser polling after realtime connects | Notes |
|---|---|---|---:|---|
| Current run, batches, status | `/live/realtime/stream` snapshot | `GET /live/current-run` | Disabled while realtime is connected | Start/stop/batch operations publish run snapshots. |
| P1 snapshot | `/live/realtime/stream` snapshot `points.P1` | `GET /live/points/P1` | Disabled while realtime is connected | Simulator and manual future publishers update live state. |
| P2 snapshot | `/live/realtime/stream` snapshot `points.P2` | `GET /live/points/P2` | Disabled while realtime is connected | Scheduled simulator P2 events publish when they become due. |
| P3 snapshot | `/live/realtime/stream` snapshot `points.P3` | `GET /live/points/P3` | Disabled while realtime is connected | Scheduled simulator P3 events publish when they become due. |
| Process/packaging telemetry | `/live/realtime/stream` snapshot `telemetrySnapshot` | `GET /live/telemetry` | Disabled while realtime is connected | Manual telemetry and simulator telemetry publish live updates. |
| VIS counters and last defects | `/live/realtime/stream` snapshot `vis` and `defects` | Legacy `/live/stream` no longer used by the page | No repeated DB polling | Simulator VIS events publish when they become due. |
| Active prompts | Worker-published live snapshot | Legacy prompt APIs remain available | No repeated DB polling from the Live page | Line monitoring publishes prompt snapshots after new prompts and prompt resolution republishes state. |
| Active alerts | Worker/controller-published live snapshot | `GET /alerts/active` remains available for Alerts page | No repeated DB polling from the Live page | Alert worker and alert actions publish active-alert snapshots. |
| P3 trend chart | `GET /analytics/p3-volume` | None | Still 15 seconds while running | This remains a known DB-backed query. Phase 4 improves physical time-series storage but does not yet replace this endpoint with live trend state or a continuous aggregate. |
| Masterdata | `/products`, `/ingredients`, `/downtime-reasons`, `/defect-types` | None | Page load only | Correct database/masterdata source. |

## Refresh/reconnect behavior

1. Browser opens `GET /live/realtime/stream` with the last stored event id when available.
2. If `lastEventId` was supplied, backend first replays bounded Redis Stream events newer than that id.
3. Backend then sends the latest live snapshot so the browser finishes bootstrap on the freshest known state.
4. Browser stores the latest event id in `localStorage` under both default and line-specific keys.
5. If realtime connection fails, the page shows `Live realtime degraded` and re-enables legacy REST polling for current run, telemetry, and point snapshots.

## Remaining Phase 4 limitations

- The React client uses authenticated SSE-over-fetch rather than the new SignalR hub because no JavaScript SignalR dependency is present in the project.
- The durable database writer is still the existing synchronous EF write path. The Phase 2 event stream is live-state/replay infrastructure, not yet a bounded async DB writer.
- The P3 trend chart still calls `/analytics/p3-volume` every 15 seconds while running. TimescaleDB should make historical/range queries safer, but the preferred future optimization is still live trend state or an approved rollup/continuous aggregate.
- Redis Stream replay is bounded to approximately the latest 2,000 live events.
- If Redis is unavailable, the live service falls back to in-memory snapshot/replay for the current API instance only. That fallback is not multi-replica safe.
- TimescaleDB compression/columnstore and retention policies are not enabled in this phase.
- Real industrial hardware adapters are not implemented in this phase.

## Rollback

Live architecture rollback remains source-only, but Phase 4 database rollback requires a tested database backup/restore or blue/green cutover. For only the Live page code path:

1. Revert `backend/Services/LiveRealtimeService.cs`.
2. Revert `backend/Hubs/LiveHub.cs`.
3. Revert registrations in `backend/Program.cs`.
4. Revert live publishing changes in controllers/services.
5. Revert `frontend/src/pages/live.tsx` and remove `frontend/src/pages/liveRealtime.ts` plus its test.
6. Restart the API and frontend; the legacy REST/SSE behavior from Phase 1 resumes.

## Phase 5 acquisition status

The implemented acquisition source is `simulator`. It is exposed through `IAcquisitionSource` and visible through `/acquisition/sources` and `/acquisition/health`. The Live page itself continues to consume `ILiveRealtimeService`; it does not directly bind to a camera or simulator. This keeps the Live UI independent of the eventual hardware adapter.

Future SICK Ruler3120 and generic GenICam descriptors are documented as not implemented. They are not live data sources until real SDK/hardware validation is completed and a source is registered.
