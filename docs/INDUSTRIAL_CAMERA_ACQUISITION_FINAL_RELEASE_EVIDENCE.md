# Industrial Camera Acquisition Final Release Evidence

## Final package contents

- Phase 1: Data foundation and production simulator guard.
- Phase 2: Edge service skeleton and SDK/hardware blockers.
- Phase 3: Backend ingest pipeline and read APIs.
- Phase 4: Frontend operator acquisition dashboard.
- Phase 5: Edge stability hardening, alarms, raw ring buffer and metrics.
- Phase 6: SAT/pilot-readiness evidence API, runbook, rollback and validation package.

## Final readiness status

This source package is ready for industrial-pilot validation workflow, not automatically ready for industrial pilot deployment. The code now contains the machinery to record and evaluate pilot-readiness evidence. The real deployment must still execute and pass hardware validation, HIL tests and the 8-hour SAT run on the industrial line.

## Open blockers that cannot be completed in this sandbox

- SICK 3D Stream SDK / Stream Setup / GenTL runtime is not installed here.
- Physical SICK Ruler3120/Ruler3000 cameras are not connected here.
- Physical SICK Inspector83x and selected result protocol are not connected/validated here.
- Isolated NICs, jumbo frames, receive buffers, camera subnets and firewall rules cannot be validated here.
- Encoder wiring, trigger frequency and real 6 kHz profile acquisition cannot be validated here.
- 8-hour SAT at 3 m/s cannot be executed here.

These blockers must remain visible. They must not be replaced by simulator evidence.

## Required signoffs before pilot

- Edge/Industrial Vision Engineer: SDK binding, Ruler streaming, Inspector83x result adapter, encoder synchronization and ring buffer.
- Backend Engineer: ingest, idempotency, migrations, health checks, readiness, audit and tests.
- Frontend Engineer: acquisition dashboard, live source labeling, alarms and per-piece fidelity UX.
- Database/Platform Engineer: PostgreSQL/TimescaleDB schema, indexes, migration safety, backup/restore and deployment configuration.
- QA/Automation Engineer: simulator parity, HIL tests, load tests, reconnect/power-cycle tests and SAT evidence.
- Security/Operations Engineer: network isolation, firewall rules, mTLS/secrets, RBAC, observability and incident runbooks.
- Production owner: line operation approval and SAT acceptance.

## Final go/no-go check

Before pilot, run:

```http
GET /acquisition/pilot-readiness?runId={sat-run-id}
```

Pilot deployment is blocked unless the result status is `READY_FOR_INDUSTRIAL_PILOT`.
