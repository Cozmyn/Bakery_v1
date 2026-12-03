# Step 5 - Versioned database migrations

## Purpose

This step removes the prototype-style database startup mutation pattern and replaces it with an ordered, auditable migration runner.

The previous implementation called `EnsureCreatedAsync()` and then executed a large block of inline `ALTER TABLE` / `CREATE TABLE` SQL from `DbMigrationService.cs` on every API startup. That was convenient for a prototype, but it had no schema history, no checksum, no migration lock, no explicit deployment ordering, and no clean way to prove what changed in production.

## What changed

### Migration files

Schema changes now live in ordered SQL files copied into the backend artifact:

- `backend/Database/Migrations/20260514_000001_baseline_schema.sql`
- `backend/Database/Migrations/20260514_000002_auth_security_columns.sql`

Rollback files live in the same canonical backend artifact tree:

- `backend/Database/Rollbacks/`

The older `db/migrations` and `db/rollbacks` folders are deprecated and must not contain runnable SQL files. Their historical contents are preserved under `db/deprecated_inventory_snapshot` for audit traceability. CI runs `scripts/ci/check_migration_inventory.sh` to fail if the runnable inventories diverge. Production policy should prefer forward-fix migrations unless a DBA-approved emergency rollback is required.

### Migration history table

The runner creates and maintains:

```sql
"__BakerySchemaMigrations"
```

Each row stores:

- `MigrationId`
- `Description`
- `AppliedAtUtc`
- `ChecksumSha256`
- `AppVersion`

Applied migration files must never be edited. If a migration file checksum changes after it was applied, startup/migration verification fails.

### Advisory lock

The runner uses PostgreSQL `pg_advisory_lock(hashtext(...))` so only one migrator can apply migrations at a time.

### Production deployment path

Production should run migrations as a one-shot job before API replicas start.

Recommended Compose flow:

```bash
docker compose \
  --env-file .env.production \
  -f docker-compose.yml \
  -f docker-compose.prod.yml \
  -f docker-compose.tls.yml \
  --profile tls \
  up -d --build db redis db-migrator
```

Then start the application services after the migrator exits successfully:

```bash
docker compose \
  --env-file .env.production \
  -f docker-compose.yml \
  -f docker-compose.prod.yml \
  -f docker-compose.tls.yml \
  --profile tls \
  up -d backend frontend caddy
```

The production API has:

```text
DatabaseMigrations__RunOnStartup=false
```

So it only verifies the schema is current. It does not mutate schema on every API replica startup.

### Manual migration mode

The backend can also be used directly as a migrator:

```bash
dotnet Bakery.Api.dll --migrate-only
```

or:

```text
DatabaseMigrations__Mode=ApplyAndExit
```

In this mode, the process applies pending migrations and exits without starting HTTP listeners.

## Configuration

```json
"DatabaseMigrations": {
  "Mode": "Startup",
  "RunOnStartup": true,
  "AllowStartupInProduction": false,
  "MigrationsPath": "Database/Migrations",
  "AdvisoryLockKey": "bakery-ai-advisor-schema-migrations"
}
```

Development may keep `RunOnStartup=true` for convenience. Production must keep it false and use the dedicated migrator.

## Acceptance criteria

- No `EnsureCreatedAsync()` remains in `DbMigrationService`.
- Demo seed logic no longer calls `EnsureCreatedAsync()`.
- Schema SQL is stored in migration files, not inline in C#.
- Migration application is recorded in `__BakerySchemaMigrations`.
- Changed checksums fail fast.
- Production API refuses startup schema mutation unless explicitly running in apply-and-exit migrator mode.
- Production Compose includes a dedicated `db-migrator` service.
- CI validates that `backend/Database/Migrations` and `backend/Database/Rollbacks` are the only runnable migration/rollback inventories.

## Still not solved in this step

This step does not add a full blue/green database release process, live migration dry-run tooling, or real backup/restore drills. Those are still required before enterprise production rollout.

## Operational completion addendum

The Step 5 package now also includes production database operation tooling:

- backup creation with checksum and manifest,
- restore rehearsal into an isolated database,
- migration dry-run against a restored production clone,
- blue/green deployment process,
- DBA-approved rollback execution with evidence capture.

Start with `docs/STEP5_DATABASE_OPERATIONS_COMPLETION.md` and attach generated files from `docs/release-evidence/` to the release/change ticket.

