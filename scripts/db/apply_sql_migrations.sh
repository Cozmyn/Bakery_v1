#!/usr/bin/env bash
set -euo pipefail

MIGRATIONS_PATH="${MIGRATIONS_PATH:-/migrations}"
ADVISORY_LOCK_KEY="${ADVISORY_LOCK_KEY:-bakery-ai-advisor-schema-migrations}"
APP_VERSION="${APP_VERSION:-sql-migrator}"
HISTORY_TABLE='__BakerySchemaMigrations'

log() {
  printf '[db-migrator] %s\n' "$*"
}

sql_escape() {
  printf "%s" "$1" | sed "s/'/''/g"
}

description_from_id() {
  local id="$1"
  local rest="$id"
  rest="${rest#*_}"
  rest="${rest#*_}"
  printf "%s" "${rest//_/ }"
}

if ! command -v psql >/dev/null 2>&1; then
  log "psql is required but was not found."
  exit 1
fi

if ! command -v sha256sum >/dev/null 2>&1; then
  log "sha256sum is required but was not found."
  exit 1
fi

if [ ! -d "$MIGRATIONS_PATH" ]; then
  log "Migration directory does not exist: $MIGRATIONS_PATH"
  exit 1
fi

mapfile -t migration_files < <(find "$MIGRATIONS_PATH" -maxdepth 1 -type f -name '*.sql' | sort)
if [ "${#migration_files[@]}" -eq 0 ]; then
  log "No SQL migration files found in $MIGRATIONS_PATH"
  exit 1
fi

log "Waiting for PostgreSQL at ${PGHOST:-db}:${PGPORT:-5432}/${PGDATABASE:-bakery_demo}."
until pg_isready -q; do
  sleep 2
done

# Generate one psql script: retain the session lock until all migrations finish.
temp_sql="$(mktemp)"
trap 'rm -f "$temp_sql"' EXIT
escaped_lock_key="$(sql_escape "$ADVISORY_LOCK_KEY")"
{
  printf "SELECT pg_advisory_lock(hashtext('%s'));\n" "$escaped_lock_key"
  cat <<'SQL'
CREATE TABLE IF NOT EXISTS "__BakerySchemaMigrations" (
  "MigrationId" varchar(160) PRIMARY KEY,
  "Description" text NOT NULL,
  "AppliedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "ChecksumSha256" char(64) NOT NULL,
  "AppVersion" text NULL
);
SQL
  for file in "${migration_files[@]}"; do
    file_name="$(basename "$file")"
    migration_id="${file_name%.sql}"
    description="$(description_from_id "$migration_id")"
    checksum="$(sed 's/\r$//' "$file" | sha256sum | awk '{print $1}')"
    escaped_id="$(sql_escape "$migration_id")"
    escaped_description="$(sql_escape "$description")"
    escaped_checksum="$(sql_escape "$checksum")"
    escaped_app_version="$(sql_escape "$APP_VERSION")"
    printf "SELECT NOT EXISTS (SELECT 1 FROM \"%s\" WHERE \"MigrationId\" = '%s') AS migration_pending, EXISTS (SELECT 1 FROM \"%s\" WHERE \"MigrationId\" = '%s' AND lower(\"ChecksumSha256\") <> lower('%s')) AS migration_mismatch\n" "$HISTORY_TABLE" "$escaped_id" "$HISTORY_TABLE" "$escaped_id" "$escaped_checksum"
    printf '\\gset\n\\if :migration_mismatch\n'
    printf '\\echo Checksum mismatch for already-applied migration %s. Create a new forward migration.\n' "$migration_id"
    printf 'SELECT 1 / 0;\n\\endif\n\\if :migration_pending\n'
    printf '\\echo Applying migration %s\nBEGIN;\n' "$migration_id"
    cat "$file"
    printf '\nINSERT INTO "__BakerySchemaMigrations" ("MigrationId", "Description", "AppliedAtUtc", "ChecksumSha256", "AppVersion") VALUES ('
    printf "'%s', '%s', now(), '%s', '%s'" "$escaped_id" "$escaped_description" "$escaped_checksum" "$escaped_app_version"
    printf ');\nCOMMIT;\n\\endif\n'
  done
  printf "SELECT pg_advisory_unlock(hashtext('%s'));\n" "$escaped_lock_key"
} > "$temp_sql"
psql -X -v ON_ERROR_STOP=1 -f "$temp_sql"
log "Database schema migration complete."
