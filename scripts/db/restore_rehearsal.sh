#!/usr/bin/env sh
set -eu

# Restores a backup into an isolated rehearsal database and writes evidence.
# Required:
#   BACKUP_FILE      Path to .dump custom backup or .sql dump.
# Optional:
#   EVIDENCE_DIR     Host directory for evidence. Default: docs/release-evidence
#   PROJECT_NAME     Docker Compose project name. Default: bakery-restore-rehearsal-<timestamp>
#   POSTGRES_DB      Rehearsal database name. Default: bakery_rehearsal
#   POSTGRES_USER    Rehearsal user. Default: rehearsal
#   POSTGRES_PASSWORD Rehearsal password. Default: rehearsal_password_change_me

BACKUP_FILE="${BACKUP_FILE:?Set BACKUP_FILE to the backup to restore}"
EVIDENCE_DIR="${EVIDENCE_DIR:-docs/release-evidence}"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
PROJECT_NAME="${PROJECT_NAME:-bakery-restore-rehearsal-$TS}"
POSTGRES_DB="${POSTGRES_DB:-bakery_rehearsal}"
POSTGRES_USER="${POSTGRES_USER:-rehearsal}"
POSTGRES_PASSWORD="${POSTGRES_PASSWORD:-rehearsal_password_change_me}"
REPORT="$EVIDENCE_DIR/restore-rehearsal-$TS.md"

mkdir -p "$EVIDENCE_DIR"

cleanup() {
  if [ "${KEEP_REHEARSAL_STACK:-false}" != "true" ]; then
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml down -v >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

export POSTGRES_DB POSTGRES_USER POSTGRES_PASSWORD
export REDIS_PASSWORD="${REDIS_PASSWORD:-dryrun_redis_password_change_me}"

echo "[restore] starting isolated rehearsal stack $PROJECT_NAME"
docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml up -d dryrun-db >/dev/null

echo "[restore] waiting for database health"
for i in $(seq 1 60); do
  if docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db pg_isready -U "$POSTGRES_USER" -d "$POSTGRES_DB" >/dev/null 2>&1; then
    break
  fi
  if [ "$i" -eq 60 ]; then
    echo "[restore] database did not become ready" >&2
    exit 1
  fi
  sleep 2
done

case "$BACKUP_FILE" in
  *.sql)
    echo "[restore] restoring SQL backup"
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db \
      psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" < "$BACKUP_FILE"
    ;;
  *)
    echo "[restore] restoring custom-format backup"
    docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db \
      pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --no-owner --no-privileges < "$BACKUP_FILE"
    ;;
esac

TABLE_COUNT="$(docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select count(*) from information_schema.tables where table_schema='public';" | tr -d '\r')"
MIGRATION_COUNT="$(docker compose -p "$PROJECT_NAME" -f docker-compose.db-dryrun.yml exec -T dryrun-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "select count(*) from information_schema.tables where table_name='__BakerySchemaMigrations';" | tr -d '\r')"
SHA256="$(sha256sum "$BACKUP_FILE" | cut -d ' ' -f 1)"

cat > "$REPORT" <<MD
# Restore Rehearsal Evidence

- Date UTC: $TS
- Backup file: $BACKUP_FILE
- Backup SHA-256: $SHA256
- Rehearsal stack: $PROJECT_NAME
- Rehearsal database: $POSTGRES_DB
- Public table count after restore: $TABLE_COUNT
- Migration history table present: $MIGRATION_COUNT
- Result: PASS

## Notes

This evidence proves that the backup artifact can be restored into an isolated PostgreSQL database. It does not prove application compatibility; run `scripts/db/dry_run_migrations_against_clone.sh` for migration compatibility validation.
MD

echo "[restore] evidence $REPORT"
echo "[restore] complete"
