# Phase 6 - Production readiness, QA, and deployment hardening delivery

## Scope completed

Phase 6 added operational controls, runbooks, diagnostics, preflight checks, and guard tests. It did not add new product behavior, change the database schema, enable TimescaleDB retention/compression, or implement real hardware adapters.

## Files added

- `docs/PRODUCTION_OPERATIONS_RUNBOOK.md`
- `docs/INCIDENT_RESPONSE_RUNBOOK.md`
- `docs/PERFORMANCE_AND_LOAD_TEST_PLAN.md`
- `docs/SECURITY_REVIEW_CHECKLIST.md`
- `docs/PHASE6_PRODUCTION_READINESS_DELIVERY.md`
- `scripts/ops/production_preflight.sh`
- `scripts/ops/collect_diagnostics.sh`
- `scripts/ops/live_realtime_probe.py`
- `scripts/ci/check_phase6_production_readiness.sh`
- `frontend/src/pages/phase6.productionReadiness.guard.test.mjs`

## Files updated

- `.github/workflows/ci.yml`
- `docs/START_HERE.md`
- `docs/RUNTIME_OBSERVABILITY_GUIDE.md`

## Reliability effect

- Production environment validation is repeatable through `scripts/ops/production_preflight.sh`.
- Incident evidence collection is repeatable through `scripts/ops/collect_diagnostics.sh`.
- Live realtime refresh/reconnect behavior can be probed using `scripts/ops/live_realtime_probe.py`.
- CI now guards that Phase 6 production readiness assets remain present.
- Operators and release owners have a single production operations runbook and an incident response runbook.

## What remains outside this phase

- Real SICK/GenICam/PLC/hardware integration remains unimplemented and unvalidated.
- TimescaleDB retention/compression policies remain disabled pending explicit retention approval.
- Backend build/tests must run in CI or a local environment with .NET SDK installed; the ChatGPT container used for this phase does not include the .NET SDK.
- Full frontend typecheck/build requires installed frontend dependencies.
- This phase does not remove older historical notes or generated review files because deleting existing documentation would be risky without a separate documentation-retention approval.

## Required production go-live checks

1. CI green, including backend build/tests and frontend build/typecheck.
2. Production preflight passes against the final `.env.production`.
3. Database backup and restore rehearsal evidence are attached to the release ticket.
4. TimescaleDB validation SQL passes.
5. Live realtime probe passes with production auth.
6. Analytics bucket worker is healthy and buckets read as persisted rollups.
7. Acquisition health matches the intended source state.
8. Security checklist is reviewed and signed off.

## Rollback

Phase 6 source rollback is safe and does not require database restore because no database migration was added. Revert the files listed above and remove the CI step that calls `scripts/ci/check_phase6_production_readiness.sh`.
