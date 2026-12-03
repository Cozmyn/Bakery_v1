#!/usr/bin/env bash
set -euo pipefail
REPORT_DIR="${REPORT_DIR:-artifacts/release-evidence/failure-matrix}"
mkdir -p "$REPORT_DIR"
cat > "$REPORT_DIR/failure-matrix-required-tests.md" <<'EOM'
# Industrial acquisition market failure matrix

Record PASS evidence in `/acquisition/pilot-readiness/evidence` for each item before market release:

| EvidenceType | Required scenario | Expected result |
|---|---|---|
| HIL_RULER_UNPLUG | Disconnect each Ruler NIC while running | device FAULTED/DEGRADED, alarm persisted, no fake metrics |
| HIL_POWER_CYCLE | Power cycle each camera | reconnect within configured window or explicit blocker |
| HIL_ENCODER_NOISE | Inject encoder noise / over-limit frequency | ENCODER_UNSTABLE flag, no silent piece acceptance |
| HIL_DB_BACKPRESSURE | Slow/stop backend DB | Edge queue bounded, dead-letter/backlog alarms |
| HIL_EDGE_RESTART | Restart Edge service during production | idempotent ingest, no duplicate piece metrics |
| HIL_BACKEND_RESTART | Restart backend API | Edge retries, no data loss beyond dead-letter contract |
| HIL_VIS_TIMEOUT | Block VIS result output | VIS_RESULT_MISSING flag for expected pieces |
| MARKET_24H_ENDURANCE_RUN | 24h at 3 m/s, all devices | >=98% min fidelity, 0 drops, 0 missed triggers |
| MARKET_INSTALL_UPGRADE_ROLLBACK | Install, upgrade, rollback package | documented, repeatable, checksum evidence |
| MARKET_BACKUP_RESTORE_REHEARSAL | Backup and restore production clone | RPO/RTO evidence captured |
| MARKET_LOAD_TEST | Ingest load at target/high watermark | no unbounded queue, API remains ready |
| MARKET_GRAFANA_ALERTS_VALIDATED | Alert fire/recover drills | operators see actionable alarms |
EOM
printf 'Wrote %s\n' "$REPORT_DIR/failure-matrix-required-tests.md"
