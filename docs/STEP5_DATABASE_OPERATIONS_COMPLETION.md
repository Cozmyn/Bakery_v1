# Step 5 Extension - Database Operations Completion

This package completes the operational side of Step 5 by adding executable procedures for:

1. real backup creation,
2. restore rehearsal,
3. migration dry-run against a production clone,
4. blue/green database deployment,
5. DBA-approved rollback execution.

## Added files

- `scripts/db/backup_production.sh`
- `scripts/db/restore_rehearsal.sh`
- `scripts/db/dry_run_migrations_against_clone.sh`
- `scripts/db/rollback_migration.sh`
- `docker-compose.db-dryrun.yml`
- `docs/DB_BACKUP_RESTORE_REHEARSAL_RUNBOOK.md`
- `docs/MIGRATION_DRY_RUN_PRODUCTION_CLONE.md`
- `docs/BLUE_GREEN_DATABASE_DEPLOYMENT.md`
- `docs/DBA_ROLLBACK_PROCEDURE.md`
- `docs/DBA_ROLLBACK_APPROVAL_TEMPLATE.md`

## What is complete inside this package

The project now contains the scripts, Docker Compose support, evidence templates, and runbooks needed to perform and document database backup, restore, dry-run, blue/green deployment, and rollback operations.

## What still requires real infrastructure

A real production rehearsal cannot be certified from a zip file alone. Certification requires:

- access to the production or staging database backup source,
- permission to run Docker Compose or equivalent infrastructure,
- encrypted backup storage location,
- a real change ticket,
- named DBA/application owner approval,
- execution evidence generated from the scripts.

Until that evidence exists, the package is **process-ready**, not **rehearsal-certified**.

## Minimum release gate

Before production migration, attach the following to the release ticket:

- latest `*.dump` backup and `*.sha256`,
- `restore-rehearsal-*.md`,
- `migration-dryrun-*.md`,
- DBA-signed rollback approval,
- production deployment window approval,
- post-deployment health check evidence.
