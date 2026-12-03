#!/usr/bin/env sh
set -eu

# Restores a production backup into an isolated clone, runs pending migrations, and records evidence.
# Required:
#   BACKUP_FILE      Path to production backup dump.
# Optional:
#   EVIDENCE_DIR     Host directory for evidence. Default: docs/release-evidence
#   PROJECT_NAME     Docker Compose project name. Default: bakery-migration-dryrun-<timestamp>
#   APP_PUBLIC_BASE_URL, APP_ALLOWED_HOSTS, ALLOWED_ORIGINS, JWT_ISSUER, JWT_AUDIENCE, JWT_SECRET

BACKUP_FILE="${BACKUP_FILE:?Set BACKUP_FILE to the production backup to dry-run against}"
EVIDENCE_DIR="${EVIDENCE_DIR:-docs/release-evidence}"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
PROJECT_NAME="${PROJECT_NAME:-bakery-migration-dryrun-$TS}"
POSTGRES_DB="${POSTGRES_DB:-bakery_dryrun}"
POSTGRES_USER="${POSTGRES_USER:-dryrun}"
POSTGRES_PASSWORD="${POSTGRES_PASSWORD:-dryrun_postgres_password_change_me}"
REDIS_PASSWORD="${REDIS_PASSWORD:-dryrun_redis_password_change_me}"
REPORT="$EVIDENCE_DIR/migration-dryrun-$TS.md"

# Safe production-like defaults for validation inside the isolated clone.
APP_PUBLIC_BASE_URL="${APP_PUBLIC_BASE_URL:-https://dryrun.local.example}"
APP_ALLOWED_HOSTS="${APP_ALLOWED_HOSTS:-dryrun.local.example}"
ALLOWED_ORIGINS="${ALLOWED_ORIGINS:-https://dryrun.local.example}"
JWT_ISSUER="${JWT_ISSUER:-https://dryrun.local.example}"
JWT_AUDIENCE="${JWT_AUDIENCE:-bakery-ai-advisor-dryrun}"
JWT_SECRET="${JWT_SECRET:-dryrun_jwt_secret_replace_in_real_rehearsal_64_chars_minimum_000000}"

export POSTGRES_DB POSTGRES_USER POSTGRES_PASSWORD REDIS_PASSWORD
export APP_PUBLIC_BASE_URL APP_ALLOWED_HOSTS ALLOWED_ORIGINS JWT_ISSUER JWT_AUDIENCE JWT_SECRET

mkdir -p "$EVIDENCE_DIR"

if [ -x scripts/ci/check_migration_inventory.sh ]; then
  scripts/ci/check_migration_inventory.sh
fi

cleanup() {
  if [ "${KEEP_DRYRUN_STACK:-false}" != "true" ]; then
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml down -v >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

echo "[dry-run] starting clone stack $PROJECT_NAME"
docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml up -d dryrun-db dryrun-redis >/dev/null

for i in $(seq 1 60); do
  if docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null 2>&1; then
    break
  fi
  if [ "$i" -eq 60 ]; then
    echo "[dry-run] database did not become ready" >&2
    exit 1
  fi
  sleep 2
done

case "$BACKUP_FILE" in
  *.sql)
    echo "[dry-run] restoring SQL backup into clone"
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db \
      psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" < "$BACKUP_FILE"
    ;;
  *)
    echo "[dry-run] restoring custom-format backup into clone"
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db \
      pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner --no-privileges < "$BACKUP_FILE"
    ;;
esac

BEFORE="$(docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select coalesce(max(\"AppliedAtUtc\"::text), 'none') from \"__BakerySchemaMigrations\";" 2>/dev/null | tr -d '\r' || true)"

echo "[dry-run] running migration job against clone"
docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml run --rm dryrun-migrator

AFTER_ROWS="$(docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select count(*) from \"__BakerySchemaMigrations\";" | tr -d '\r')"
AFTER_LIST="$(docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select \"MigrationId\" || ' | ' || \"ChecksumSha256\" from \"__BakerySchemaMigrations\" order by \"MigrationId\";" | tr -d '\r')"
SHA256="$(sha256sum "$BACKUP_FILE" | cut -d ' ' -f 1)"

cat > "$REPORT" <<MD
# Migration Dry-Run Evidence

- Date UTC: $TS
- Backup file: $BACKUP_FILE
- Backup SHA-256: $SHA256
- Clone stack: $PROJECT_NAME
- Clone database: $POSTGRES_DB
- Migration state before run: $BEFORE
- Migration rows after run: $AFTER_ROWS
- Result: PASS

## Applied migration ledger

\`\`\`text
$AFTER_LIST
\`\`\`

## Required sign-off before production

- DBA reviewed this evidence: NO
- Application owner reviewed this evidence: NO
- Rollback owner assigned: NO
- Production window approved: NO
MD

echo "[dry-run] evidence $REPORT"
echo "[dry-run] complete"
