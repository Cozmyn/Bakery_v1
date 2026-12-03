# Step 3 - API behavior, concurrency, advisory-only hardening

This step applies the review backlog focused on API behavior and operational safety.

## Implemented

1. Removed hidden mature-refresh side effects from:
   - `POST /ai-advisor/fine-tune/review`
   - `POST /ai-advisor/fine-tune/advice`

   These endpoints now read the currently stored AI cohort evidence only. Operators must explicitly call:
   - `POST /ai-advisor/cohorts/refresh-mature`

2. Added explicit review metadata:
   - `refreshPerformed = false`
   - `refreshRecommended`
   - `refreshEndpoint`
   - `evidenceBoundary`

3. Added duplicate advice suppression for the same cohort within the configured fine-tune cooldown window.
   This protects against double-clicks and parallel user requests creating repeated `AIFineTuneRecommendation` records.

4. Hardened cohort window creation against concurrent clicks:
   - if the DB unique index wins a race, the service reloads the existing cohort window and returns it instead of surfacing an operator-facing 500.
   - packaging match unique-index races are also recovered without creating duplicate audit rows.

5. Fixed fine-tune cohort resolution:
   - mature candidate filtering is pushed to the database before in-memory maturity-tier ranking.
   - older valid mature cohorts are not hidden by hundreds of newer partial/early windows.

6. Added tests for:
   - no hidden refresh in fine-tune review;
   - duplicate advice suppression;
   - older mature cohort resolution with >250 newer partial cohorts.

## Advisory-only boundary

No endpoint in this step writes PLC, SCADA, HMI, recipes, machines, line speed, temperatures, proofing time, or production equipment settings. The API writes AI analysis/advice records only.

## Not yet done

- Full controller-level integration tests require a running ASP.NET Core test host and .NET SDK.
- True concurrent request tests require backend test execution in a .NET 8 environment.
- UI still needs operator-grade panels and removal of raw JSON blocks in the next step.
