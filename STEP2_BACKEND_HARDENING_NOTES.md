# Step 2 - Backend hardening notes

This step hardens the AI Cohort Flow backend without adding any production-control write path.

> Correction after operational clarification: the real line preserves one-to-one identity only from P1 to P2. VIS and P3 order is randomized and manual sorting can remove products before P3, so later steps supersede the earlier P3 PieceUid/PieceLink matching note. P3 is now intentionally time-window inferred.


## Implemented

- Stabilized `latest-20m` bucket boundaries by snapping the bucket end timestamp to a configurable minute boundary (`Advisor:Cohort:BucketSnapMinutes`, default 1).
- [Superseded by corrected physical-flow model] Earlier P3 matching by `PieceUid`/`PieceLink` has been removed; P3 is now time-window inferred after manual sorting.
- Populated `ShiftCode` from `ShiftCalendars` when configured.
- Hardened row/lane balance for `RowIndex`/`PosInRow` values of `0`.
- Extended fine-tuning config use:
  - `MaxAdjustmentStepPct`
  - `MaxLineSpeedChangePct`
  - `MaxTemperatureChangeC`
  - `MaxProofingTimeChangeMinutes`
  - `MinMinutesBetweenSimilarAdvice`
  - `HysteresisDeadbandPct`
  - existing weight/safety settings
- Added cooldown logic for repeated similar fine-tuning recommendations.
- Added tests for stable buckets, the corrected P3 inferred-matching behavior, shift code, row position zero, and cooldown.

## Validation

- Frontend typecheck/build passed after this step.
- Backend build/tests could not be executed in this environment because the .NET SDK is not installed (`dotnet_missing`).

## Advisory-only boundary

The step only writes analysis/recommendation records. It does not add PLC, SCADA, HMI, recipe, machine, setting, or equipment-control endpoints/jobs.
