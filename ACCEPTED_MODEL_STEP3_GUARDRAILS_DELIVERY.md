# Accepted model guardrails delivery

This package adds a permanent project guardrail for the real bakery-line AI cohort model and resolves remaining review items that still applied after switching to the accepted count-based model.

## Implemented

1. Added `IMPORTANT_AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md` at the project root.
2. Added `docs/AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md` for project documentation.
3. Confirmed the P3 delay model in AI Cohort Flow uses `P1ToVisDelayMinutes + VisToP3DelayMinutes`.
4. Added explicit `Advisor:Cohort` and `Advisor:FineTune` settings in `backend/appsettings.json`.
5. Changed default fine-tuning policy to review-only: `P3InferredAdvicePolicy = ReviewOnlyWhenP3Inferred`.
6. Updated UI summary wording to show `Review-ready only` when advice is not enabled.
7. Updated history table so it no longer falls back to legacy `SellableProductsPerHour` for packaged sellable/hour.
8. Changed migration `20260516_000010_ai_cohort_flow_integrity_fixes.sql` to be non-destructive; it no longer deletes packaging-match history.
9. Added packaging evidence totals for selected vs expected packaging load products.

## Not implemented because no longer applicable

The previous independent packaging time-window contamination model is not the primary model anymore. Packaging is now derived from P3 count and `ProductsPerBox`, so extra load/weight events in an independent window are not the correct foundation. The current model instead records selected weights/loads by expected box index and reports missing weights, boundary carryover, and load product overage.

## Validation

Frontend typecheck/build/tests pass after `npm install`.
Backend build/test still require a .NET 8 SDK environment.
