# Step 2 — Accepted 20-minute count-based model consistency cleanup

This step intentionally does not introduce a new architecture. It aligns the code, UI text, and tests with the accepted production-line model:

- P1 defines the 20-minute cohort.
- P2 is strict one-to-one with P1 because the physical layout/order is preserved.
- VIS/VIES is evaluated as the same fast-flow 20-minute cohort by count/time after P2; order can shuffle by seconds, but no product loss is expected before VIS.
- P3 is the downstream count in the VIS-to-P3 cohort window after manual sorting.
- Packaging is derived from `P3Count / ProductsPerBox` from masterdata and the corresponding chronological box weights; it is not an independent packaging time-window match.

## Changes

- Removed stale VIS carried-identity helper logic from the AI cohort service.
- Removed `Advisor:Cohort:VisIdentityMode` from test configuration.
- Cleaned operator-facing wording so it no longer says VIS sequence membership is required for the accepted line model.
- Reworded P3 quality/no-advice language to describe count/window plausibility rather than product identity.
- Reworded packaging and throughput limitations around the accepted count-based model.
- Fixed the packaging UI hint to prefer backend `pairs` count before fallback `selectedWeights`.
- Added backend tests for the core production example:
  - P1/P2/VIS = 500 products.
  - P3 = 350 products after manual sorting.
  - ProductsPerBox = 5.
  - ExpectedFullBoxCount = 70.
  - ManualSortLoss = 150.
- Added backend test for loose products:
  - P3 = 353.
  - ProductsPerBox = 5.
  - ExpectedFullBoxCount = 70.
  - RemainingLooseProducts = 3.

## Validation

Frontend validation was executed successfully:

```bash
cd frontend
npm run typecheck
npm run build
npm run test:ci
```

Result: 19 frontend tests passed.

Backend build/test was not executed because the sandbox does not have the .NET SDK installed (`dotnet: command not found`).
