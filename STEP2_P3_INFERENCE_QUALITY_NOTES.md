# Step 2 - P3 inference quality model

This step keeps the operational rule decided by the user:

- P1 -> P2 is strict one-to-one while product layout is preserved.
- VIS/VIES can use sequence membership when sequence numbers are available, random order accepted.
- P3 is never strict identity matching because manual sorting after VIS can remove products and randomize order.
- Packaging remains inferred by time + count and one-to-one load/weight pairing.

## Changes

- Replaced the unsafe `Take(P1 + 10)` P3 selection pattern with a full inferred-window observation and a dedicated `P3InferenceQuality` model.
- Added P3 inference fields in `EvidenceJson`:
  - `qualityScore`
  - `status`
  - `windowObservedCount`
  - `upstreamReferenceCount`
  - `expectedMin`
  - `expectedMax`
  - `manualSortLossEstimate`
  - `manualSortLossPct`
  - `countPlausibilityScore`
  - `overlapRiskScore`
  - `lineStopRiskScore`
  - `delayConfidenceScore`
  - `warnings`
- Added statuses:
  - `P3_PLAUSIBLE_INFERRED_WINDOW`
  - `P3_WINDOW_CONTAMINATED_OR_OVERLAPPING`
  - `P3_LOW_OUTPUT_OR_MANUAL_SORT_LOSS_HIGH`
  - `P3_BOUNDARY_OVERLAP_RISK`
  - `P3_LINE_STOP_OR_SPARSE_WINDOW_RISK`
  - `P3_NOT_ARRIVED_OR_NO_DATA`
- Marked P3 windows as partial/ambiguous when contamination or overlap risk is detected.
- Added trust caps tied to P3 inference quality instead of blindly capping all inferred P3 windows below fine-tune eligibility.
- Added a fine-tuning gate requiring `Advisor:FineTune:MinimumP3InferenceQualityScoreForAdvice` (default 85) and no contamination/overlap risk.
- Added data quality evidence and alerts for contaminated or low-output P3 windows.

## Tests added/updated

- P3 count greater than P1 now marks contamination, caps trust, and blocks advice readiness.
- P3 count lower than upstream but inside the configured plausible range is treated as normal manual-sort loss, not as a fault.
- Existing fine-tune-ready seed data now includes explicit P3 inference quality evidence so tests reflect the real advice gate.

## Remaining limitations

- The P3 delay model is still configuration-based. A future step should learn delay distribution from historical VIS/P3/packaging timing.
- Line-stop risk is detected from sparse gaps inside the P3 window, but it is not yet connected to external line-stop events.
- P3 quality score is deterministic and conservative, but should be validated against real plant data during shadow-mode pilot.
