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

psql -v ON_ERROR_STOP=1 <<'SQL'
CREATE TABLE IF NOT EXISTS "__BakerySchemaMigrations" (
  "MigrationId" varchar(160) PRIMARY KEY,
  "Description" text NOT NULL,
  "AppliedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "ChecksumSha256" char(64) NOT NULL,
  "AppVersion" text NULL
);
SQL

escaped_lock_key="$(sql_escape "$ADVISORY_LOCK_KEY")"
psql -v ON_ERROR_STOP=1 -c "SELECT pg_advisory_lock(hashtext('$escaped_lock_key'));" >/dev/null
unlock() {
  psql -v ON_ERROR_STOP=1 -c "SELECT pg_advisory_unlock(hashtext('$escaped_lock_key'));" >/dev/null || true
}
trap unlock EXIT

applied_count=0
pending_count=0

for file in "${migration_files[@]}"; do
  file_name="$(basename "$file")"
  migration_id="${file_name%.sql}"
  description="$(description_from_id "$migration_id")"
  checksum="$(sha256sum "$file" | awk '{print $1}')"

  escaped_id="$(sql_escape "$migration_id")"
  escaped_description="$(sql_escape "$description")"
  escaped_checksum="$(sql_escape "$checksum")"
  escaped_app_version="$(sql_escape "$APP_VERSION")"

  existing_checksum="$(psql -v ON_ERROR_STOP=1 -Atc "SELECT \"ChecksumSha256\" FROM \"$HISTORY_TABLE\" WHERE \"MigrationId\" = '$escaped_id';")"
  if [ -n "$existing_checksum" ]; then
    if [ "$existing_checksum" != "$checksum" ]; then
      log "Checksum mismatch for already-applied migration $migration_id."
      log "Database has $existing_checksum but file has $checksum. Create a new forward migration instead of editing applied SQL."
      exit 1
    fi
    applied_count=$((applied_count + 1))
    continue
  fi

  pending_count=$((pending_count + 1))
  log "Applying migration $migration_id from $file_name."

  temp_sql="$(mktemp)"
  {
    printf 'BEGIN;\n'
    cat "$file"
    printf '\nINSERT INTO "__BakerySchemaMigrations" ("MigrationId", "Description", "AppliedAtUtc", "ChecksumSha256", "AppVersion") VALUES ('
    printf "'%s', '%s', now(), '%s', '%s'" "$escaped_id" "$escaped_description" "$escaped_checksum" "$escaped_app_version"
    printf ');\nCOMMIT;\n'
  } > "$temp_sql"

  if ! psql -v ON_ERROR_STOP=1 -f "$temp_sql"; then
    rm -f "$temp_sql"
    exit 1
  fi
  rm -f "$temp_sql"
done

if [ "$pending_count" -eq 0 ]; then
  log "Database schema is current. $applied_count migration(s) already applied."
else
  log "Database schema migration complete. Applied $pending_count new migration(s)."
fi
