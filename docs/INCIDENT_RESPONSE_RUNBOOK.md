# Incident response runbook

Use this guide when the Bakery AI Advisor production system is degraded or unavailable.

## Severity model

| Severity | Example | Initial response |
|---|---|---|
| Sev 1 | production unavailable, database corruption suspected, auth compromise suspected | freeze changes, page release owner/DBA/security, preserve evidence |
| Sev 2 | Live page realtime degraded during production, worker unhealthy, reports unavailable | keep safe fallback visible, collect diagnostics, decide rollback/fix |
| Sev 3 | single page failing, stale analytics, non-critical export issue | triage during business hours unless production decision-making is affected |

## First 10 minutes

1. Do not delete containers, volumes, database data, Redis data, logs, or evidence.
2. Record current UTC time, release version, and affected users/pages.
3. Run diagnostics:

```bash
BACKEND_URL=https://<host> FRONTEND_URL=https://<host> bash scripts/ops/collect_diagnostics.sh
```

4. Check `/health/live`, `/health/ready`, frontend `/healthz`, and Prometheus/Grafana if available.
5. Identify whether this is API, worker, database, Redis, frontend/proxy, auth, live realtime, acquisition, or AI Advisor specific.
6. Communicate the current trust boundary to operators. Example: "Live realtime degraded; historical data remains available; AI advice should not be acted on until service is healthy."

## Decision tree

### Backend live fails but readiness is healthy

- Check API logs for exceptions with correlation IDs.
- Run `scripts/ops/live_realtime_probe.py` with a valid token/cookie.
- Check Redis connectivity and memory.
- Confirm legacy REST fallback is visible in the Live page.
- If browser count is high, verify the old `/live/stream` DB-polled path is not being used as the normal path.

### Readiness is unhealthy

- Read readiness payload and backend logs.
- If TimescaleDB health fails, stop rollout and run the Phase 4 validation SQL against the target DB.
- If worker health fails, check `backend-worker` logs and Redis worker leases.
- If acquisition readiness fails and `RequireRunningForReadiness=true`, confirm whether the source should be running.

### Database migration incident

- Stop API and worker writers.
- Do not run ad-hoc destructive SQL.
- Use the DBA-approved rollback plan and the latest tested backup/blue-green source.
- Keep the migration runner output and failed SQL state for RCA.

### Redis incident

- Live snapshot/replay, VIS image cache, and worker leases can be degraded.
- Do not flush Redis in production unless explicitly approved; it may remove live replay and cached images.
- Confirm whether DB durability remains healthy before restarting workers.

### AI Advisor incident

- Treat AI recommendations as advisory-only.
- Disable or hide recommendation drafting if evidence quality or governance checks are compromised.
- Preserve audit logs and recommendation history.
- Do not alter decision-policy guardrails during an incident without release-owner approval.

## Evidence package

Every Sev 1/2 incident should produce an evidence package containing:

- diagnostics directory from `scripts/ops/collect_diagnostics.sh`
- release version and deployment time
- CI/release evidence
- health/readiness payloads
- logs around the incident window
- database migration output if applicable
- operator-visible symptoms and screenshots where possible
- final root-cause analysis and corrective action list

## Recovery rules

- Prefer failback to a known-good release and known-good database snapshot over manual database surgery.
- Restart stateless API/frontend containers only after collecting logs.
- Restart workers carefully; duplicate workers should be protected by distributed leases, but repeated restarts can hide root cause.
- After recovery, validate Live refresh/reconnect, analytics buckets, reports, AI Advisor readiness, auth/login, and audit logging.
