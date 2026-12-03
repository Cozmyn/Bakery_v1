# Step 5 - UI/API cleanup + audit/value completeness

This step keeps the already-decided operating model:

- P1 -> P2 is strict one-to-one while physical layout is preserved.
- VIS/VIES can use order-independent sequence membership when available.
- P3 is inferred by time window only after manual sorting.
- Packaging is inferred by time + count + conservative load/weight pairing only.
- AI Advisor remains advisory-only and never writes production settings, recipes, PLC, SCADA, HMI, machines, or line controls.

## Implemented changes

1. **Packaging half-open windows**
   - Packaging events are queried with `[estimatedStart, estimatedEnd)` instead of inclusive end windows.
   - Load/weight pairing tolerance also uses a half-open `[loadTs, loadTs + tolerance)` window.
   - This avoids double-counting boundary events across adjacent cohorts.

2. **Packaging no-data states**
   - If no packaging events are found before the inferred window has ended, status becomes `PastExpectedWindowNoData` instead of always `NotArrivedYet`.
   - This distinguishes late/not-arrived from missing data or sensor/process evidence gaps.

3. **Known vs net packaging loss**
   - Added `KnownPackagingLossValue` and `PackagingLossValueCompleteness` to `AICohortFlowWindow`.
   - `NetPackagingLossValue` is left null unless all major value components are known.
   - With missing packaging reject value, UI/backend present the loss as `partial_known_components_only`.

4. **Packaging match audit versioning**
   - `AICohortPackagingMatch` now keeps versioned attempts with `AttemptNo`, `IsCurrent`, and `SupersededAtUtc`.
   - Refresh no longer deletes historical match attempts.
   - Only one current match per cohort is allowed by partial unique index.

5. **Operator endpoints ignore client NowUtc**
   - Controller-level operator endpoints clear client-supplied `NowUtc` and use server time.
   - Service-level `NowUtc` remains available for deterministic internal/service tests and future admin-only simulation flows.

6. **Row/lane grouping uses physical coordinates**
   - Row balance now groups by `(RowIndex, PosInRow)` instead of collapsing `PosInRow ?? RowIndex`.
   - This avoids merging Row 1 / Pos 1 with Row 2 / Pos 1.

7. **Summary warning counts parse JSON**
   - Summary no longer counts every JSON object containing the text `severeFlags` as a warning.
   - It parses `dataQuality.severeFlags` and `dataQuality.warnings` and counts only non-empty arrays.

8. **UI value completeness**
   - Packaging panel and headline cohort cards show `Known packaging loss` and value completeness.
   - UI counts backend `pairs` for packaging weights.

## Backend tests added

- `PackagingMatchAudit_IsVersionedAndKeepsOneCurrentAttempt_OnRefresh`
- `PackagingLossValue_IsKnownComponentsOnly_WhenRejectValueIsUnavailable`
- `RowBalance_UsesRowAndPositionCoordinate_NotOnlyPosition`
- `Summary_DoesNotCountEmptySevereFlags_AsDataQualityWarning`

## Validation limitations

Frontend typecheck/build/tests pass in this sandbox. Backend tests were added but not executed because the sandbox does not include the .NET SDK.
