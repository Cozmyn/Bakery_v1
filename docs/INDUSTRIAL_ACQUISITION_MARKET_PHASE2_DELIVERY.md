# Market Phase 2 Delivery - Calibrated Industrial Segmentation and Piece Identity

## Scope

Market Phase 2 upgrades the Phase 8 3D calibration preview from threshold-only candidate detection to calibrated industrial segmentation for P1/P2/P3 Ruler cameras.

This phase does not fake hardware completion. Real SDK frame/profile delivery is still required from the SICK adapter before hardware acceptance can be signed off.

## Implemented

### Empty-belt baseline calibration

- Added Edge empty-belt baseline store per Ruler camera.
- Added admin-only capture command through backend proxy:
  - `POST /acquisition/calibration-3d/baseline/capture`
  - Edge route: `POST /api/edge/calibration-3d/baseline/capture`
- Added baseline inspection routes:
  - `GET /acquisition/calibration-3d/baselines`
  - `GET /acquisition/calibration-3d/{deviceKey}/baseline`
- Baseline fitting computes a plane: `height = A*x + B*y + C`.
- Baseline evidence includes calibration version, sample count, min/max height, standard deviation and max residual.
- Baselines are persisted on the Edge PC under the raw-ring calibration folder.

### Calibrated piece versus empty-belt logic

- Segmentation now uses `heightAboveBeltMm`, not only absolute Z height.
- Piece detection is blocked when `RequireBeltBaselineForPieceDetection=true` and no active baseline exists.
- Empty belt confidence is computed from the absence of active points above calibrated noise thresholds.
- Configurable thresholds now include:
  - minimum height above belt
  - minimum candidate point count
  - minimum area
  - minimum width
  - minimum length
  - minimum valid profile count
  - X/Y grid cell size
  - empty belt noise threshold

### Connected-component segmentation

- Added calibrated connected-component segmentation over rectified X/Y cells.
- Supports multiple pieces per full line.
- Supports side-by-side pieces across belt width.
- Rejects crumbs/noise with explicit rejection reasons.
- Continues to report per-piece frame count, profile count, detail mm, quality score and grade.

### Operator/admin UI evidence

- Admin 3D calibration panel now shows:
  - belt baseline status
  - baseline version
  - empty-belt confidence
  - rejected blob count
  - segmentation mode
  - height above belt per piece
  - width/length and segmentation confidence
  - rejected blob table with reason
- Added `Capture empty belt baseline` command.

### Cross-camera piece identity matching

- Added backend `LinePieceIdentityMatcher`.
- Added API:
  - `POST /acquisition/line-piece-matching/preview`
- Uses persisted `LineCameraOffsets` to match local piece detections across P1/P2/VIS/P3 by encoder position and tolerance.
- Returns matched, unmatched and evidence strings. This is a production-facing matching service; final accuracy still depends on calibrated offsets and real encoder data.

### Database and ingest

- Added persisted model `RulerBeltCalibrationSnapshot`.
- Added migration:
  - `20260604_000022_industrial_segmentation_calibration.sql`
  - rollback included.
- Added ingest DTO and persistence path for belt calibration snapshots.

### Tests

- Added backend tests for:
  - missing baseline blocks segmentation
  - empty belt produces no candidates and high empty confidence
  - two side-by-side pieces are separated
  - crumbs/noise are rejected
- Added frontend guard tests for baseline capture and calibrated segmentation evidence.

## Acceptance criteria

The software now implements the market-grade segmentation path, but final customer deployment still requires real hardware validation:

1. Capture empty belt baseline for P1/P2/P3.
2. Verify baseline quality is `OK` and standard deviation is within tolerance.
3. Run empty belt for at least 10 minutes and confirm no false pieces.
4. Run multiple side-by-side pieces and verify separated candidates.
5. Run close/touching pieces and verify split or explicit uncertainty/rejection.
6. Calibrate `LineCameraOffsets` and verify cross-camera identity matching.
7. Run SICK SDK/HIL tests at 3 m/s and 6000 profiles/s per Ruler.

## Remaining for Market Phase 3

- Hardware installer validation workflow.
- Full Grafana acquisition dashboard.
- TimescaleDB compression/retention for market production volume.
- 24-hour production-speed endurance test evidence.
- Signed market release package.
