#!/usr/bin/env sh
set -eu

# Executes a DBA-approved rollback SQL file against the production database service.
# Canonical rollback SQL lives in backend/Database/Rollbacks.
# This script is intentionally strict: it requires approval fields and a pre-rollback backup reference.
# Required:
#   MIGRATION_ID             Example: 20260514_000002_auth_security_columns
#   APPROVED_BY              DBA or change manager name/email.
#   APPROVAL_TICKET          Change/incident ticket ID.
#   PRE_ROLLBACK_BACKUP_FILE Backup artifact created immediately before rollback.
# Optional:
#   ROLLBACK_FILE            Override rollback file path.
#   COMPOSE_FILES            Default: -f docker-compose.yml -f docker-compose.prod.yml
#   COMPOSE_PROJECT          Default: bakery_ai_advisor
#   POSTGRES_DB              Default: bakery
#   POSTGRES_USER            Default: app
#   EVIDENCE_DIR             Default: docs/release-evidence

fail() {
  echo "[rollback] ERROR: $*" >&2
  exit 1
}

has_control_chars() {
  printf '%s' "$1" | LC_ALL=C grep -q '[[:cntrl:]]'
}

MIGRATION_ID="${MIGRATION_ID:?Set MIGRATION_ID}"
APPROVED_BY="${APPROVED_BY:?Set APPROVED_BY to the approving DBA/change manager}"
APPROVAL_TICKET="${APPROVAL_TICKET:?Set APPROVAL_TICKET}"
PRE_ROLLBACK_BACKUP_FILE="${PRE_ROLLBACK_BACKUP_FILE:?Set PRE_ROLLBACK_BACKUP_FILE}"
ROLLBACK_FILE="${ROLLBACK_FILE:-backend/Database/Rollbacks/$MIGRATION_ID.rollback.sql}"
COMPOSE_PROJECT="${COMPOSE_PROJECT:-bakery_ai_advisor}"
COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml -f docker-compose.prod.yml}"
POSTGRES_DB="${POSTGRES_DB:-bakery}"
POSTGRES_USER="${POSTGRES_USER:-app}"
EVIDENCE_DIR="${EVIDENCE_DIR:-docs/release-evidence}"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
REPORT="$EVIDENCE_DIR/rollback-$MIGRATION_ID-$TS.md"

printf '%s' "$MIGRATION_ID" | grep -Eq '^[0-9]{8}_[0-9]{6}_[A-Za-z0-9_]+$' || fail "MIGRATION_ID has an invalid format"
case "$ROLLBACK_FILE" in
  *..*|/*) fail "ROLLBACK_FILE must be a relative path without '..'" ;;
esac
[ ${#APPROVED_BY} -le 200 ] || fail "APPROVED_BY is too long"
[ ${#APPROVAL_TICKET} -le 120 ] || fail "APPROVAL_TICKET is too long"
if has_control_chars "$APPROVED_BY"; then fail "APPROVED_BY contains control characters"; fi
if has_control_chars "$APPROVAL_TICKET"; then fail "APPROVAL_TICKET contains control characters"; fi
if has_control_chars "$PRE_ROLLBACK_BACKUP_FILE"; then fail "PRE_ROLLBACK_BACKUP_FILE contains control characters"; fi

if [ -x scripts/ci/check_migration_inventory.sh ]; then
  scripts/ci/check_migration_inventory.sh >/dev/null
fi

[ -f "$ROLLBACK_FILE" ] || fail "rollback file not found: $ROLLBACK_FILE"
[ -f "$PRE_ROLLBACK_BACKUP_FILE" ] || fail "pre-rollback backup not found: $PRE_ROLLBACK_BACKUP_FILE"

mkdir -p "$EVIDENCE_DIR"
BACKUP_SHA256="$(sha256sum "$PRE_ROLLBACK_BACKUP_FILE" | cut -d ' ' -f 1)"
ROLLBACK_SHA256="$(sha256sum "$ROLLBACK_FILE" | cut -d ' ' -f 1)"

printf '%s\n' "[rollback] applying $ROLLBACK_FILE"
# shellcheck disable=SC2086
docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T db \
  psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB" < "$ROLLBACK_FILE"

# Record that a manual rollback was executed. psql variables are SQL-quoted with :'var'.
# This preserves the migration ledger and writes a separate operational evidence row.
# shellcheck disable=SC2086
docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T db \
  psql -v ON_ERROR_STOP=1 \
    -v migration_id="$MIGRATION_ID" \
    -v rollback_file="$ROLLBACK_FILE" \
    -v rollback_sha256="$ROLLBACK_SHA256" \
    -v backup_file="$PRE_ROLLBACK_BACKUP_FILE" \
    -v backup_sha256="$BACKUP_SHA256" \
    -v approved_by="$APPROVED_BY" \
    -v approval_ticket="$APPROVAL_TICKET" \
    -U "$POSTGRES_USER" -d "$POSTGRES_DB" <<'SQL'
create table if not exists "__BakerySchemaRollbackAudit" (
  "Id" bigserial primary key,
  "MigrationId" text not null,
  "RollbackFile" text not null,
  "RollbackChecksumSha256" text not null,
  "PreRollbackBackupFile" text not null,
  "PreRollbackBackupSha256" text not null,
  "ApprovedBy" text not null,
  "ApprovalTicket" text not null,
  "ExecutedAtUtc" timestamptz not null default now()
);
insert into "__BakerySchemaRollbackAudit" (
  "MigrationId", "RollbackFile", "RollbackChecksumSha256",
  "PreRollbackBackupFile", "PreRollbackBackupSha256",
  "ApprovedBy", "ApprovalTicket"
) values (
  :'migration_id', :'rollback_file', :'rollback_sha256',
  :'backup_file', :'backup_sha256',
  :'approved_by', :'approval_ticket'
);
SQL

cat > "$REPORT" <<MD
# Rollback Execution Evidence

- Date UTC: $TS
- Migration ID: $MIGRATION_ID
- Rollback file: $ROLLBACK_FILE
- Rollback SHA-256: $ROLLBACK_SHA256
- Pre-rollback backup: $PRE_ROLLBACK_BACKUP_FILE
- Pre-rollback backup SHA-256: $BACKUP_SHA256
- Approved by: $APPROVED_BY
- Approval ticket: $APPROVAL_TICKET
- Result: EXECUTED

## Mandatory post-rollback checks

- Application health checked: TODO
- Database integrity smoke checks completed: TODO
- Users notified: TODO
- Incident/change ticket updated: TODO
MD

printf '%s\n' "[rollback] evidence $REPORT"
printf '%s\n' "[rollback] complete"
