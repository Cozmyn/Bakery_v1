# Step 4 - API/controller and mature cohort refresh

Implemented after Step 3, without changing the database schema and without adding any production-control write path.

## Scope

- Added `POST /ai-advisor/cohorts/refresh-mature`.
- `fine-tune/review` and `fine-tune/advice` now refresh recent partial/maturing cohorts before selecting a cohort.
- The cohort service can now recalculate an existing cohort on its original `[BucketStartUtc, BucketEndUtc)` window instead of only creating the latest 20-minute window.
- `cohorts/summary` now exposes explicit dashboard fields: latest partial cohort, latest mature cohort, latest fine-tune-ready cohort, low-trust count, unstable-signal count, and maturity guidance for 20/40/60/80+ minute review.
- Fine-tune cohort selection prefers mature, non-partial, higher-trust cohorts and uses 40/60/80+ minute maturity tiers before falling back to the latest available cohort.

## Advisory-only boundary

The refresh endpoint recalculates AI analysis records only. It does not modify PLC, SCADA, HMI, recipes, machine setpoints, production settings, or equipment state. All recommendations remain text-only and require human approval.

## Tests added

- `RefreshPartialCohorts_ReevaluatesOriginalWindow_WhenPackagingArrivesLater`
- `Summary_ExposesMaturityAndRiskFields_ForControllerDashboard`
- `FineTuneReview_PrefersMatureCohort_OverLatestPartialCohort`

## Validation in this environment

- Frontend `npm install`: OK
- Frontend `npm run typecheck`: OK
- Frontend `npm run build`: OK
- Frontend `npm run test:ci`: OK, 5/5 tests passed
- Backend `dotnet build` / `dotnet test`: not run because the container does not have the .NET SDK (`dotnet: command not found`).
