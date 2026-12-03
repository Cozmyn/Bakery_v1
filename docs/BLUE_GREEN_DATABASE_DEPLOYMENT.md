# Blue/Green Database Deployment Process

## Purpose

Reduce production risk by separating schema migration, application startup, validation, and traffic cutover.

## Deployment model

- **Blue**: current production application version and current database schema.
- **Green**: new application version with pending migration package.
- **Database**: shared production database, migrated once by the dedicated `db-migrator` job.

For this application, database migrations must be backward-compatible within a release window. Destructive changes require a two-release expand/contract process.

## Expand/contract rule

### Release A - expand

Allowed:

- add nullable columns,
- add new tables,
- add indexes concurrently where possible,
- backfill data safely,
- write to both old and new columns if needed.

Not allowed:

- drop columns used by the old app,
- rename columns directly,
- change meaning of existing fields without compatibility code.

### Release B - contract

After the old app version is fully retired and verified:

- stop writing old fields,
- remove compatibility code,
- drop obsolete columns/tables through a separate approved migration.

## Production sequence

1. Freeze deploy branch and tag release.
2. Create production backup with `scripts/db/backup_production.sh`.
3. Run restore rehearsal with `scripts/db/restore_rehearsal.sh`.
4. Run dry-run migration against clone with `scripts/db/dry_run_migrations_against_clone.sh`.
5. Obtain DBA and application owner sign-off.
6. Start production maintenance window.
7. Scale backend API replicas to zero or put load balancer in maintenance mode.
8. Run the production `db-migrator` service.
9. Start green backend version.
10. Run smoke tests:
    - `/health/live`
    - `/health/ready`
    - login
    - live dashboard read
    - AI Advisor read-only request
    - audit event write
11. Shift traffic to green.
12. Monitor error rate, latency, DB locks, Redis errors, and background worker failures.
13. Keep blue image available for rollback until the release is accepted.

## Rollback strategy

Application rollback is preferred when the migration is backward-compatible. Database rollback is allowed only when:

- the app rollback cannot restore service,
- data corruption or critical schema regression is confirmed,
- a DBA-approved rollback script exists,
- a fresh pre-rollback backup exists,
- the rollback is approved in the change ticket.

## Release acceptance

The release is accepted only after:

- health checks are green,
- no migration errors exist,
- no critical application errors exist,
- AI Advisor remains advisory-only,
- rollback window has passed or rollback owner releases it.
