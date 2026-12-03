#!/usr/bin/env sh
set -eu

CANONICAL_MIGRATIONS="${CANONICAL_MIGRATIONS:-backend/Database/Migrations}"
CANONICAL_ROLLBACKS="${CANONICAL_ROLLBACKS:-backend/Database/Rollbacks}"
LEGACY_MIGRATIONS="${LEGACY_MIGRATIONS:-db/migrations}"
LEGACY_ROLLBACKS="${LEGACY_ROLLBACKS:-db/rollbacks}"

fail() {
  echo "[migration-inventory] ERROR: $*" >&2
  exit 1
}

[ -d "$CANONICAL_MIGRATIONS" ] || fail "canonical migrations folder missing: $CANONICAL_MIGRATIONS"
[ -d "$CANONICAL_ROLLBACKS" ] || fail "canonical rollbacks folder missing: $CANONICAL_ROLLBACKS"

migration_count=$(find "$CANONICAL_MIGRATIONS" -maxdepth 1 -type f -name '*.sql' | wc -l | tr -d ' ')
[ "$migration_count" -gt 0 ] || fail "no canonical migration SQL files found"

legacy_migration_count=0
legacy_rollback_count=0
if [ -d "$LEGACY_MIGRATIONS" ]; then
  legacy_migration_count=$(find "$LEGACY_MIGRATIONS" -maxdepth 1 -type f -name '*.sql' | wc -l | tr -d ' ')
fi
if [ -d "$LEGACY_ROLLBACKS" ]; then
  legacy_rollback_count=$(find "$LEGACY_ROLLBACKS" -maxdepth 1 -type f -name '*.sql' | wc -l | tr -d ' ')
fi
[ "$legacy_migration_count" -eq 0 ] || fail "legacy db/migrations contains live SQL files; move them to $CANONICAL_MIGRATIONS or db/deprecated_inventory_snapshot"
[ "$legacy_rollback_count" -eq 0 ] || fail "legacy db/rollbacks contains live SQL files; move them to $CANONICAL_ROLLBACKS or db/deprecated_inventory_snapshot"

tmp_ids=$(mktemp)
tmp_dups=$(mktemp)
trap 'rm -f "$tmp_ids" "$tmp_dups"' EXIT

find "$CANONICAL_MIGRATIONS" -maxdepth 1 -type f -name '*.sql' -exec basename {} .sql \; | sort > "$tmp_ids"
uniq -d "$tmp_ids" > "$tmp_dups"
if [ -s "$tmp_dups" ]; then
  fail "duplicate canonical migration IDs: $(tr '\n' ' ' < "$tmp_dups")"
fi

missing_rollbacks=""
while IFS= read -r migration_id; do
  case "$migration_id" in
    *_baseline_schema) continue ;;
  esac
  if [ ! -f "$CANONICAL_ROLLBACKS/$migration_id.rollback.sql" ]; then
    missing_rollbacks="$missing_rollbacks $migration_id"
  fi
done < "$tmp_ids"

[ -z "$missing_rollbacks" ] || fail "missing rollback files for:$missing_rollbacks"

echo "[migration-inventory] PASS: $migration_count canonical migrations, legacy runnable inventories empty, rollbacks present"
