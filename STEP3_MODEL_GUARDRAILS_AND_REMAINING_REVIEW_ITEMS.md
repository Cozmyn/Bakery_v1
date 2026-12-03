# Step 3 — Model guardrails and remaining review items

This step does not add a new production model. It locks the accepted real-line model into the project and resolves which older review items still apply.

## Implemented / documented

- Added root and docs guardrail files explaining the accepted 20-minute count-based AI cohort model.
- Confirmed P3 delay uses `P1ToVisDelayMinutes + VisToP3DelayMinutes` in AI Cohort Flow.
- Changed default fine-tuning policy to review-only: `P3InferredAdvicePolicy = ReviewOnlyWhenP3Inferred` unless explicitly configured otherwise.
- Updated the summary/UI wording from “Fine-tune ready” to “Review-ready only” when advice is not enabled by policy.
- Updated the recent history table to show stage-specific KPIs instead of falling back to legacy `SellableProductsPerHour`.
- Made migration `20260516_000010_ai_cohort_flow_integrity_fixes.sql` non-destructive so it no longer deletes packaging-match audit rows.

## Not applicable after accepted model

The old “extra loads / extra weights in time window” packaging contamination model is no longer the primary model because packaging is now derived from P3 count and `ProductsPerBox`, not an independent packaging time window. The current packaging audit still records selected versus total run load/weight counts, selected load products, and load overage for evidence quality.

## Still required before pilot

- Run `dotnet build` and `dotnet test` in a .NET 8 environment.
- Apply migrations to a PostgreSQL clone and rehearse rollback.
- Validate the actual `P1ToVisDelayMinutes`, `VisToP3DelayMinutes`, encoder speed assumptions, and `ProductsPerBox` masterdata with process engineering.
- Run a shadow-mode pilot before any operational use of advice.
