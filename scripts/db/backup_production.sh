#!/usr/bin/env sh
set -eu

# Creates a PostgreSQL custom-format backup using the running Docker Compose db service.
# Required environment variables:
#   BACKUP_DIR      Directory on the host where backups and manifests are written.
# Optional environment variables:
#   COMPOSE_FILES   Compose file list. Default: -f docker-compose.yml -f docker-compose.prod.yml
#   COMPOSE_PROJECT Compose project name. Default: bakery_ai_advisor
#   POSTGRES_DB     Database name. Default: bakery
#   POSTGRES_USER   Database user. Default: app
#   RELEASE_VERSION Release/build identifier stored in the manifest.
#   CHANGE_TICKET   Change ticket stored in the manifest.

BACKUP_DIR="${BACKUP_DIR:?Set BACKUP_DIR to a host directory for backup output}"
COMPOSE_PROJECT="${COMPOSE_PROJECT:-bakery_ai_advisor}"
POSTGRES_DB="${POSTGRES_DB:-bakery}"
POSTGRES_USER="${POSTGRES_USER:-app}"
COMPOSE_FILES="${COMPOSE_FILES:--f docker-compose.yml -f docker-compose.prod.yml}"
RELEASE_VERSION="${RELEASE_VERSION:-unknown}"
CHANGE_TICKET="${CHANGE_TICKET:-not-set}"
TS="$(date -u +%Y%m%dT%H%M%SZ)"
OUT="$BACKUP_DIR/bakery_${POSTGRES_DB}_${TS}.dump"
MANIFEST="$OUT.manifest.json"
CHECKSUM="$OUT.sha256"

mkdir -p "$BACKUP_DIR"

echo "[backup] writing $OUT"
# shellcheck disable=SC2086
docker compose -p "$COMPOSE_PROJECT" $COMPOSE_FILES exec -T db \
  pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom --blobs --no-owner --no-privileges > "$OUT"

sha256sum "$OUT" > "$CHECKSUM"
SIZE_BYTES="$(wc -c < "$OUT" | tr -d ' ')"
SHA256="$(cut -d ' ' -f 1 "$CHECKSUM")"

cat > "$MANIFEST" <<JSON
{
  "artifactType": "postgresql-custom-backup",
  "createdAtUtc": "$TS",
  "database": "$POSTGRES_DB",
  "user": "$POSTGRES_USER",
  "file": "$(basename "$OUT")",
  "sizeBytes": $SIZE_BYTES,
  "sha256": "$SHA256",
  "releaseVersion": "$RELEASE_VERSION",
  "changeTicket": "$CHANGE_TICKET",
  "restoreRehearsalRequired": true
}
JSON

echo "[backup] checksum $CHECKSUM"
echo "[backup] manifest $MANIFEST"
echo "[backup] complete"
