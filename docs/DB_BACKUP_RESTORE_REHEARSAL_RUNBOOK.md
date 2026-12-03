# Database Backup and Restore Rehearsal Runbook

## Purpose

Prove that a production backup can be created, checksummed, restored into an isolated PostgreSQL database, and used as release evidence before migrations are applied.

## Preconditions

- You have production database access through the approved deployment host.
- The application stack is running through Docker Compose or an equivalent environment.
- `BACKUP_DIR` points to encrypted or access-controlled storage.
- A change ticket exists.

## Create a production backup

```bash
BACKUP_DIR=/secure/backups/bakery \
RELEASE_VERSION=step5-db-hardening \
CHANGE_TICKET=CHG-0001 \
scripts/db/backup_production.sh
```

Output:

- `bakery_<database>_<timestamp>.dump`
- `bakery_<database>_<timestamp>.dump.sha256`
- `bakery_<database>_<timestamp>.dump.manifest.json`

## Restore rehearsal

```bash
BACKUP_FILE=/secure/backups/bakery/bakery_bakery_YYYYMMDDTHHMMSSZ.dump \
scripts/db/restore_rehearsal.sh
```

Output:

- `docs/release-evidence/restore-rehearsal-<timestamp>.md`

## Pass criteria

- Backup file exists and has non-zero size.
- SHA-256 file exists.
- Manifest exists and references the change ticket.
- Restore rehearsal exits with code `0`.
- Evidence report says `Result: PASS`.
- The restored database has expected public tables.
- Evidence is attached to the release ticket.

## Fail criteria

- Backup command fails.
- Checksum cannot be generated.
- Restore fails.
- Rehearsal stack cannot become healthy.
- Restored database is missing expected tables.

Any fail result blocks production migration until investigated.
