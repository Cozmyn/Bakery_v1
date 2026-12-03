# Migration Dry-Run Against Production Clone

## Purpose

Run pending database migrations against a restored production backup clone before the real production database is changed.

## Why this is required

Versioned migrations protect production only if they are tested against data that resembles production. A clean empty database is not enough; real customer data can expose constraint conflicts, column type issues, duplicate keys, or long-running DDL operations.

## Command

```bash
BACKUP_FILE=/secure/backups/bakery/bakery_bakery_YYYYMMDDTHHMMSSZ.dump \
scripts/db/dry_run_migrations_against_clone.sh
```

This command:

1. starts an isolated PostgreSQL clone,
2. starts isolated Redis,
3. restores the production backup,
4. runs the backend migrator in `--migrate-only` mode,
5. records the migration ledger,
6. writes release evidence.

## Output

- `docs/release-evidence/migration-dryrun-<timestamp>.md`

## Pass criteria

- Restore succeeds.
- Migrator exits with code `0`.
- `__BakerySchemaMigrations` contains the expected migration rows.
- No checksum mismatch occurs.
- No manual schema edits are required.
- Evidence is reviewed by DBA and application owner.

## Fail criteria

- Restore fails.
- Migrator fails.
- Migration checksum mismatch occurs.
- Unexpected data loss or table/column disappearance is detected.
- Migration duration exceeds the approved maintenance window.

## Required sign-off

Production migration must not proceed until the dry-run evidence is reviewed and attached to the change ticket.
