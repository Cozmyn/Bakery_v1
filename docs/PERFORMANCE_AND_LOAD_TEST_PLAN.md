# Performance and load test plan

This plan defines safe production-readiness tests. It does not replace real plant validation or hardware qualification.

## Goals

- Verify that Live page refresh/reconnect uses snapshot + replay instead of multiplying database polling.
- Verify that Analytics and Reports read persisted rollups and do not recompute buckets on page load.
- Verify TimescaleDB migration does not regress common historical queries.
- Verify backend-worker can keep current/open buckets fresh under expected event volume.
- Verify Redis replay and snapshot behavior under browser reconnects.

## Baseline scenarios

| Scenario | Target observation |
|---|---|
| 1 browser on Live for 30 minutes | realtime connected, no repeated stream failures |
| 10 browsers on Live | no linear increase in database query load from live stream |
| Browser refresh/reconnect | snapshot loads and missed events replay when available |
| Analytics page repeated refresh | reads persisted buckets, no request-path bucket generation |
| Reports bucket view repeated refresh | reads persisted buckets, stable latency |
| Worker pause/restart | stale buckets visible until worker recovers; no duplicate buckets |
| Redis restart in staging | Live degraded state visible; fallback path understood |
| TimescaleDB historical query | stable query plan and acceptable latency over high-volume data |

## Suggested test stages

### Stage 1 - local/container smoke

```bash
docker compose -f docker-compose.yml -f docker-compose.prod.yml config
ENV_FILE=.env.production SKIP_DOCKER_CONFIG=false bash scripts/ops/production_preflight.sh
```

### Stage 2 - staging functional load

1. Start realistic simulator data.
2. Open multiple Live sessions.
3. Run authenticated realtime probe:

```bash
python3 scripts/ops/live_realtime_probe.py --base-url https://<staging-host> --bearer-token "$ACCESS_TOKEN"
```

4. Refresh Live sessions and confirm no loss of current state.
5. Refresh Analytics/Reports repeatedly and confirm bucket worker owns updates.

### Stage 3 - database/time-series load

1. Restore a large anonymized production-like dataset.
2. Run TimescaleDB validation SQL.
3. Measure common query latencies for Live fallback, Analytics, Reports, OEE, and AI Advisor.
4. Compare CPU, IO, memory, and query plans against the pre-Timescale baseline.
5. Do not enable retention/compression until retention rules are approved and backup/restore rehearsals pass.

## Acceptance gates

- `/health/ready` healthy for API and worker after startup grace period.
- Live realtime remains connected during normal use.
- Live refresh restores current state without relying on high-frequency DB polling.
- Analytics bucket endpoints return persisted rollup metadata.
- No duplicate `(RunId, BucketStartUtc)` bucket records.
- TimescaleDB hypertables are present for the Phase 4 target tables.
- No production default passwords/secrets appear in rendered config.
- Diagnostics can be collected without mutating data.

## Metrics to capture

- API request rate, p95/p99 latency, and 5xx rate.
- Database CPU, IO, connections, slow queries, and table/chunk sizes.
- Redis memory, connected clients, command rate, evictions, and stream length.
- Worker heartbeat age and failure count.
- Live realtime connection count and stream failures.
- Bucket worker cycle duration and run count per cycle.
- Frontend load errors and visible degraded-state events.
