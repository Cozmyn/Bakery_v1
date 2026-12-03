# Industrial Camera Acquisition - Phase 8 3D Preview Detail Quality Update

Date: 2026-06-03
Scope: Admin-only 3D calibration preview enhancement for P1_RULER, P2_RULER and P3_RULER.

## Purpose

This update adds per-piece detail quality information to each admin 3D calibration preview without changing the production acquisition architecture. The frontend still does not connect directly to cameras. The Edge service still owns all camera communication, preview collection remains disabled by default, and no continuous raw point clouds are stored in PostgreSQL.

## Added per-piece preview fields

Each detected 3D piece candidate in the calibration preview now includes:

- `ReadFrameBufferCount`: number of SDK frame/profile buffers whose profile windows overlap the detected piece candidate.
- `ReadProfileCount`: number of distinct profile indices represented in the preview candidate.
- `RequestedDetailMm`: requested Y detail target, normally `0.500 mm` from the Ruler device configuration.
- `DetailQualityMm`: achieved preview detail spacing in millimeters, calculated from the detected candidate Y span and distinct profile count.
- `DetailQualityScorePct`: score versus the requested detail target. A value at or below the requested detail gives `100%`; spacing above the target is scored as `requested / actual * 100`.
- `DetailQualityGrade`: `A`, `B`, `C`, or `FAIL` using the same high-level quality threshold pattern as acquisition fidelity.
- `MeetsRequestedDetail`: true only when `DetailQualityMm <= RequestedDetailMm`.

## Calculation

For a detected piece candidate:

```text
ReadProfileCount = count(distinct profileIndex in candidate)
MeasuredCandidateLengthMm = MaxYmm - MinYmm
DetailQualityMm = MeasuredCandidateLengthMm / max(ReadProfileCount - 1, 1)
DetailQualityScorePct = 100 if DetailQualityMm <= RequestedDetailMm
DetailQualityScorePct = clamp(RequestedDetailMm / DetailQualityMm * 100, 0, 100) otherwise
```

When fewer than two profiles are available, `DetailQualityMm` is `null` and the score is `0`. The UI shows this as unknown/failed rather than inventing detail quality.

## Operator UI behavior

The `/acquisition` admin-only 3D calibration panel now shows:

- Line frame buffer count for the selected Ruler preview.
- Requested detail target (`<= 0.500 mm`).
- Worst piece detail in mm for the currently selected camera snapshot.
- Lowest piece quality score for the current snapshot.
- Per-piece table columns for frame buffers per piece, read profiles, quality in mm, requested detail and quality score.

The preview still refreshes only on full-line completion or explicit admin refresh. When disabled or paused, the frontend stops polling snapshots and the Edge preview store returns before collecting/segmenting preview samples.

## Piece detection note

Piece candidates continue to use the P1/P2/P3 height segmentation rule with a minimum height of 10 mm. Multiple pieces in the same line are split by profile gaps and X-cluster gaps, so side-by-side products and separated products in the same full-line capture can each receive their own preview quality metrics.

## Hardware dependency

These metrics depend on real Ruler SDK frame/profile metadata and decimated preview samples. If the SICK SDK adapter does not provide preview samples or frame windows, the UI must display waiting/unknown data and must not generate fake point clouds or fake quality scores.
