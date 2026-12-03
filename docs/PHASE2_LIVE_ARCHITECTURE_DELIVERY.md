# Phase 2 Delivery - Live Architecture Refactor Foundation

Date: 2026-06-02

## Scope completed

Phase 2 introduced a live snapshot/replay layer while preserving all legacy endpoints as fallback. The goal was to reduce normal Live page dependence on repeated browser-driven database polling for operational data without changing analytics, reports, buckets, AI Advisor, or TimescaleDB.

## Backend changes

Added:

- `backend/Services/LiveRealtimeService.cs`
- `backend/Hubs/LiveHub.cs`

Updated:

- `backend/Program.cs`
- `backend/Controllers/LiveController.cs`
- `backend/Controllers/RunsController.cs`
- `backend/Controllers/PromptsController.cs`
- `backend/Controllers/AlertsController.cs`
- `backend/Services/SimulatorManager.cs`
- `backend/Services/LineMonitoringService.cs`
- `backend/Services/AlertingService.cs`

### New live APIs

- `GET /live/realtime/snapshot`
- `GET /live/realtime/replay?afterEventId=...&count=...`
- `GET /live/realtime/stream?lastEventId=...`
- `/live/hub` SignalR hub endpoint

### Live state storage

- Redis snapshot key: `bakery:live:v1:snapshot`
- Redis stream key: `bakery:live:v1:events`
- Approximate Redis Stream max length: 2,000 events
- Snapshot TTL: 8 hours
- In-memory fallback exists only for the current API process if Redis commands fail.

### Live publishers wired in this phase

- Run start/stop/draining and batch changes.
- Simulator P1 immediate measurements.
- Simulator due P2/P3 measurements.
- Simulator due VIS events and defect counters.
- Simulator telemetry and packaging samples.
- Manual live telemetry and packaging input endpoints.
- Line monitoring prompts.
- Prompt resolution/changeover/end-production updates.
- Alert worker output and alert ack/snooze/close actions.

## Frontend changes

Added:

- `frontend/src/pages/liveRealtime.ts`
- `frontend/src/pages/liveRealtime.test.mjs`

Updated:

- `frontend/src/pages/live.tsx`

Behavior:

- The Live page connects to `/live/realtime/stream`.
- It sends the last stored event id when available.
- It applies snapshot updates to current run, P1/P2/P3, telemetry, VIS, prompts, and alerts.
- It stores the latest event id in local storage for refresh/reconnect.
- Legacy current-run, point, and telemetry polling is disabled while realtime is connected.
- If realtime fails, the page shows `Live realtime degraded` and re-enables legacy REST polling.

## Reliability impact

Positive:

- Refresh has a live snapshot source that does not require immediate database polling for core operational data.
- Reconnect can replay missed bounded events from Redis Stream by last event id.
- Browser count no longer multiplies the old one-second database SSE loop when realtime is healthy.
- Operators see a degraded-state warning if realtime is unavailable.
- SignalR server endpoint exists for future clients without changing event contracts.

Remaining risk:

- Existing EF persistence is still synchronous on ingestion paths. The async DB writer pattern remains future work.
- Redis fallback to memory is not safe across multiple API replicas.
- P3 trend chart still polls analytics every 15 seconds while running.
- This phase does not implement TimescaleDB.
- This phase does not add real industrial hardware acquisition adapters.

## Test results in this environment

Executed:

```bash
cd frontend && npm test
```

Result: 38 tests passed, 0 failed. This includes the new live realtime helper tests and the updated degradation/fallback source-level tests.

Not executed here:

- Backend build/tests, because the container does not provide the .NET SDK.
- Full frontend typecheck/build, because `frontend/node_modules` is not present in the unpacked project. `npm run typecheck` was attempted and failed only because `node_modules/typescript/bin/tsc` is missing.

## Manual test plan

1. Start the stack with Redis and PostgreSQL.
2. Login as operator/admin.
3. Open Live page.
4. Start simulator.
5. Verify `/live/realtime/stream` is connected in browser network tools.
6. Verify current run, telemetry, P1, VIS, and packaging update without the legacy polling loop staying active.
7. Refresh the browser and confirm the page restores the live snapshot.
8. Stop the API briefly, restart, and verify the page shows degraded/reconnecting behavior then reconnects.
9. Stop Redis and verify the warning/fallback behavior is visible; restore Redis and reconnect.
10. Use alert ack/snooze/close and prompt resolution and verify Live attention zone updates.

## Rollback

No database changes were made. Rollback is source-only by reverting the files listed in this document.
