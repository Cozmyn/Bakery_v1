# Step 5 - AI Decision Policy & Priority Engine

This step implements the explicit operating doctrine for the accepted 20-minute count-based bakery line model.

## Added

- `IMPORTANT_AI_ADVISOR_DECISION_POLICY.md`
- `docs/AI_ADVISOR_DECISION_POLICY.md`
- `AICohortFlowWindow.DominantProblemCode`
- `AICohortFlowWindow.DominantProblemSummary`
- `AICohortFlowWindow.DecisionPriorityJson`
- migration `20260516_000013_ai_cohort_decision_policy.sql`
- UI panel: `Main priority for this 20-minute cohort`

## Decision priority

1. Never allow underweight boxes.
2. Keep P3 dimensions inside masterdata min/max.
3. Keep P1/P2 dimensions uniform across row/lane/position.
4. Reduce VIS-to-P3 manual sorting loss.
5. Reduce elevated VIS/VIES defect rate.
6. Reduce packaging giveaway only after upstream priorities are stable.

## Implemented behavior

The service now writes a dominant problem code and a full decision-priority JSON per cohort.

Packaging target reduction is blocked when a higher-priority upstream issue dominates:

- `UNDERWEIGHT_RISK`
- `P3_DIMENSIONAL_NONCOMPLIANCE`
- `ROW_LANE_DIMENSION_IMBALANCE`
- `MANUAL_SORT_LOSS_HIGH`
- `VIS_DEFECT_RATE_HIGH`

The row/lane deviation bug was also fixed: `rowToRowDimensionDeviationPct` now uses volume deviation, not estimated weight divided by volume.

## Validation

Frontend validation completed:

- `npm run typecheck` OK
- `npm run build` OK
- `npm run test:ci` OK, 20 tests passed

Backend validation was not executed in this sandbox because the .NET SDK is unavailable.
