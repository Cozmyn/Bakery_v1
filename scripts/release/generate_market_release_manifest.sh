#!/usr/bin/env bash
set -euo pipefail
VERSION="${RELEASE_VERSION:-market-release-local}"
OUT_DIR="${OUT_DIR:-artifacts/release-evidence/market-release}"
mkdir -p "$OUT_DIR"
MANIFEST="$OUT_DIR/market-release-manifest.json"
sha_file(){ if [ -f "$1" ]; then sha256sum "$1" | awk '{print $1}'; fi }
cat > "$MANIFEST" <<JSON
{
  "releaseVersion": "$VERSION",
  "generatedAtUtc": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "requiredEvidence": [
    "MARKET_24H_ENDURANCE_RUN",
    "MARKET_INSTALL_UPGRADE_ROLLBACK",
    "MARKET_BACKUP_RESTORE_REHEARSAL",
    "MARKET_LOAD_TEST",
    "MARKET_GRAFANA_ALERTS_VALIDATED",
    "MARKET_EDGE_HOST_VALIDATION",
    "MARKET_SECURITY_REVIEW",
    "MARKET_LOCALIZATION_REVIEW"
  ],
  "artifacts": {
    "backendCsprojSha256": "$(sha_file backend/Bakery.Api.csproj)",
    "edgeCsprojSha256": "$(sha_file edge/Bakery.Acquisition.Edge/Bakery.Acquisition.Edge.csproj)",
    "frontendPackageSha256": "$(sha_file frontend/package.json)",
    "migration023Sha256": "$(sha_file backend/Database/Migrations/20260605_000023_market_acquisition_timeseries_observability.sql)"
  }
}
JSON
printf 'Wrote %s\n' "$MANIFEST"
