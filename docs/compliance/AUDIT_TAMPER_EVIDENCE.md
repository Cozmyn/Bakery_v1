# Audit tamper-evidence design

## Implemented

Each new `AuditLogs` row receives:

- `PreviousRowHash`: hash of the previous audit row.
- `RowHash`: SHA-256 hash over the current row contents and previous hash.
- `IntegrityVersion`: hash-chain version.

`GET /audit/integrity` verifies the chain for a requested row window.

## Operational rule

A failed integrity check is a compliance incident. The operator must:

1. Stop relying on the affected audit window as sole evidence.
2. Compare rows with exported append-only logs.
3. Preserve database backups and application logs.
4. Open a security/compliance incident.
5. Rebuild the audit baseline only after DBA and compliance approval.

## Limitations

A database administrator can still delete rows and recompute hashes if they have enough access. For regulated installations, export audit records to append-only storage such as WORM storage, immutable object storage, or a SIEM with no-delete policy.
