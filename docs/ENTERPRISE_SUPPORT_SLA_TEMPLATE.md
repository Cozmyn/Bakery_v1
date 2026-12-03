# Enterprise support / SLA template

## Suggested SLOs for pilot

- API P95 latency: < 2 seconds for standard dashboard requests.
- Availability target: 99.5% during agreed production window.
- Health readiness alert: within 5 minutes of DB/Redis/worker degradation.
- Critical incident response: 1 business hour during pilot support hours.

## Severity levels

| Severity | Example | Target response |
|---|---|---:|
| Sev 1 | system unavailable, data-loss risk, audit integrity failure | 1 hour |
| Sev 2 | AI Advisor unavailable or false high-risk recommendation | 4 hours |
| Sev 3 | dashboard/report defect with workaround | 1 business day |
| Sev 4 | documentation/configuration question | 3 business days |

## Required customer runbooks

- Backup/restore.
- Migration dry run and rollback.
- Identity provider change process.
- Audit export and retention.
- AI validation review.
