# DBA-Approved Rollback Procedure

## Purpose

Define the controlled process for rolling back a database migration. Rollback is a high-risk action and must not be executed casually.

## Rollback principles

1. Prefer application rollback when possible.
2. Do not roll back a database after new production writes unless the data impact is understood.
3. Always create a fresh backup immediately before rollback.
4. Require named DBA or change-manager approval.
5. Record evidence in the release/incident ticket.

## Preconditions

- Incident or change ticket exists.
- DBA has reviewed the failed migration and impact.
- Application owner agrees rollback is required.
- Pre-rollback production backup has been created.
- Rollback SQL file exists under the canonical `backend/Database/Rollbacks/` tree.
- Rollback has been tested against a clone where possible.
- `scripts/ci/check_migration_inventory.sh` passes, confirming legacy `db/migrations` and `db/rollbacks` contain no runnable SQL.

## Create pre-rollback backup

```bash
BACKUP_DIR=/secure/backups/bakery \
RELEASE_VERSION=pre-rollback \
CHANGE_TICKET=INC-0001 \
scripts/db/backup_production.sh
```

## Execute rollback

```bash
MIGRATION_ID=20260514_000002_auth_security_columns \
APPROVED_BY=dba@example.com \
APPROVAL_TICKET=INC-0001 \
PRE_ROLLBACK_BACKUP_FILE=/secure/backups/bakery/bakery_bakery_YYYYMMDDTHHMMSSZ.dump \
scripts/db/rollback_migration.sh
```

## Evidence

The script writes:

- `docs/release-evidence/rollback-<migration-id>-<timestamp>.md`
- a row in `__BakerySchemaRollbackAudit` when the database is reachable.

## Post-rollback checks

- Backend starts successfully.
- Health endpoints are green.
- Login works.
- AI Advisor read-only flows work.
- Audit logging works.
- No unexpected DB errors are emitted.
- Change/incident ticket is updated with evidence.

## Forbidden rollback actions

- Running rollback without a fresh backup.
- Editing production schema manually without a ticket.
- Deleting migration history rows to hide a failed migration.
- Reusing old rollback approval for a different incident.
- Rolling back after substantial new data writes without impact analysis.
