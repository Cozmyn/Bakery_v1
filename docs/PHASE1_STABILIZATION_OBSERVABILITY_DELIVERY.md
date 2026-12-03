# Phase 1 Delivery: Stabilization and Observability Foundation

Project: Bakery AI Advisor / industrial live platform modernization
Date: 2026-06-02
Scope: Phase 1 only

## Summary

Phase 1 was completed as a low-risk stabilization and observability foundation. It does not implement the Phase 2 live architecture, does not migrate the database, and does not introduce TimescaleDB yet.

The main code change is that legacy Live stream degradation is now visible and logged instead of being silently ignored. The current polling behavior is also centralized and documented so the Phase 2 refactor has a clear baseline.

## Changed files

| File | Change |
|---|---|
| `backend/Controllers/LiveController.cs` | Added structured lifecycle/error logging around the legacy SSE `/live/stream` endpoint and emits a bounded SSE `error` event when possible. |
| `frontend/src/pages/live.tsx` | Added explicit legacy stream status state; shows `Live stream degraded` warning if `/live/stream` fails; switched hardcoded polling intervals to named constants. |
| `frontend/src/pages/liveRuntime.ts` | New constants documenting current legacy Live polling cadences and transport description. |
| `frontend/src/pages/liveRuntime.test.mjs` | New source-level tests for explicit polling cadences, visible stream degradation, and backend stream lifecycle logging. |
| `docs/RUNTIME_OBSERVABILITY_GUIDE.md` | New runtime/observability guide covering modes, health, metrics, key config, and operational checks. |
| `docs/LIVE_PAGE_DATA_SOURCE_MAP.md` | New explicit map of current Live page data sources, refresh intervals, risks, and Phase 2 replacement checklist. |
| `docs/PHASE1_STABILIZATION_OBSERVABILITY_DELIVERY.md` | This delivery note. |

## What changed and why

### 1. Live stream failure is visible

Previously, the frontend called `startStream(...).catch(() => { /* ignore */ })`, which hid stream failures from the operator. Phase 1 changes this to:

- keep legacy REST polling active,
- log a browser warning for diagnostics,
- show a visible `Live stream degraded` warning in the Live page,
- clearly state that Phase 2 is still required for replay-safe live behavior.

This improves reliability perception and operational truthfulness without claiming the legacy stream is production-grade.

### 2. Backend stream lifecycle is logged

The legacy `/live/stream` endpoint now logs:

- stream connected,
- client disconnected,
- stream failure,
- stream closed.

When the server can still write to the SSE response after an exception, it emits a safe `error` event containing a trace id. This helps correlate frontend degradation with backend logs.

### 3. Polling cadences are explicit

Live page intervals are now centralized in `LEGACY_LIVE_POLLING_INTERVALS_MS`:

- current run: 3 seconds,
- telemetry: 3 seconds,
- point snapshots: 60 seconds,
- P3 volume trend: 15 seconds,
- stream UI throttling: 300 ms.

This does not reduce database load yet. It makes the current load model auditable and easier to replace safely in Phase 2.

### 4. Documentation added

The runtime/observability guide and Live data source map document the current behavior, risks, health endpoints, runtime modes, and rollback expectations.

## Affected pages, APIs, services, and tables

### Pages

- `LivePage` only.

### APIs

- `GET /live/stream` only.

### Backend services

- No service logic was changed.
- No hosted worker was changed.

### Database tables

- No database table was changed.
- No migration was added.
- No data was modified.

### Frontend components

- `frontend/src/pages/live.tsx`
- new `frontend/src/pages/liveRuntime.ts`

## Reliability impact

Positive:

- Operators can now see when legacy live stream data is degraded.
- Backend logs can be correlated using the request trace id.
- Current polling behavior is explicit rather than hidden in magic numbers.
- Source-level tests guard the Phase 1 observability behavior.

Limits:

- The Live page still uses database polling and DB-backed SSE.
- Refresh/reconnect is still not replay-safe.
- There is still no SignalR hub, no Redis Stream replay, and no live event sequence model.
- Phase 2 remains required to reduce database load from live screens.

## Refresh, reconnect, data availability, and performance impact

| Area | Effect |
|---|---|
| Refresh behavior | No architectural change. Refresh still reloads through current REST endpoints and reconnects to legacy SSE. |
| Reconnect behavior | Stream failure is visible, but automatic replay-safe reconnect is not implemented. |
| Data availability | REST polling remains available if SSE fails; stream-specific VIS/prompt/alert freshness is marked degraded. |
| Performance | No meaningful database load reduction yet. Named constants make current load easier to review. |
| Risk | Low; no schema or persistence changes. UI adds a warning only on stream failure. |

## Test results

Executed in this container:

```bash
cd frontend && npm test
```

Result:

- 34 tests passed.
- 0 tests failed.

Additional checks attempted:

```bash
cd frontend && tsc --noEmit --pretty false
```

Result: not usable in this container because `frontend/node_modules` is not present. The errors are missing React/type dependencies and existing project-wide type-resolution failures from the absent dependency install, not a successful typecheck.

Backend build/tests were not executed because the container does not have the .NET SDK installed.

## Manual test plan

1. Start the stack in a development environment with dependencies installed.
2. Log in as an operator/admin.
3. Open `/live` with no run active; verify no stream degradation warning appears during normal operation.
4. Start the simulator or a production run.
5. Verify current run, telemetry, points, and P3 trend continue updating.
6. Interrupt `/live/stream` in a non-production environment.
7. Verify the Live page shows `Live stream degraded`.
8. Verify backend logs contain `Legacy live SSE stream failed` or disconnect/closed lifecycle messages with trace id.
9. Verify no database migration is pending because Phase 1 adds none.

## Rollback

Rollback is source-only:

1. Revert `backend/Controllers/LiveController.cs`.
2. Revert `frontend/src/pages/live.tsx`.
3. Delete `frontend/src/pages/liveRuntime.ts`.
4. Delete `frontend/src/pages/liveRuntime.test.mjs`.
5. Delete Phase 1 docs if desired.

No database restore is required because no schema or data change was made.

## Known limitations after Phase 1

- Live page still uses DB-backed polling/SSE.
- The SSE endpoint still performs database queries every second per connected browser.
- No replay of missed live events exists.
- No TimescaleDB migration exists yet.
- 20-minute buckets are not moved to a dedicated rollup worker yet.
- No real hardware abstraction was added yet.

## Next proposed phase

Phase 2 - Live architecture refactor.

Proposed Phase 2 focus:

- Introduce live event contracts and sequence IDs.
- Add `LiveStateService`.
- Add Redis snapshot / Redis Stream replay.
- Add SignalR/WebSocket live push.
- Update Live page to bootstrap from snapshot and subscribe/replay.
- Keep legacy polling/SSE as a temporary fallback under a feature flag.
- Add reconnect, stale, degraded, and offline states.
- Add tests for refresh/reconnect/fallback behavior.

Phase 2 must not begin without written approval.
