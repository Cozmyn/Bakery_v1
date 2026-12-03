# Step 2 - Conservative P3 to Packaging Matcher

This step updates the AI Cohort Flow after the corrected physical flow model:

- P1 -> P2 remains strict one-to-one.
- VIS/VIES and P3 are inferred by time windows because product order is randomized and manual sorting can remove products before P3.
- P3 -> packaging remains inferred by time + count because there is no bread-to-box identity.

## Implemented changes

1. Replaced the previous packaging matching shortcut with conservative load/weight pairing.
   - Packaging load/count events are selected chronologically until they explain the observed P3 output within tolerance.
   - Box weights are used only when paired one-to-one with a selected load event.
   - A weight is eligible only when it occurs after the load timestamp and within `Advisor:Cohort:PackagingWeightPairingToleranceSeconds`.

2. Added explicit partial/ambiguous packaging states.
   - `PartialWeightsOnly`: weight events exist but load/count events do not.
   - `PartialLoadOnly`: load/count events exist but weight events do not.
   - `PartialNoPairedBoxes`: load and weight events exist but no load has a valid paired weight.
   - `PartialAmbiguous`: matched pairs exist, but extra/unpaired weight events exist in the inferred packaging window.
   - `PartialMissingWeights`: some selected loads have no paired weight.
   - `MatchedTimeCountInferred`: clean conservative time + count match with one-to-one load/weight pairing.

3. Added `packagingQualityScore` to `PackagingMatchJson`.
   - Combines product coverage, pairing coverage, and ambiguity penalty.
   - It is explainability metadata, not a legal/metrology truth source.

4. Made weights-only and load-only evidence conservative.
   - Weights-only no longer creates product coverage.
   - Load-only no longer creates weighted box metrics.
   - Both remain partial and low-trust.

5. Reduced TrustRate for weak packaging evidence.
   - Partial/ambiguous packaging caps trust.
   - Weights-only, load-only, and no-paired-boxes are capped more severely.

6. Blocked fine-tuning advice when packaging evidence is partial, ambiguous, unavailable, or not paired.
   - Review is still allowed.
   - Fine-tuning advice is blocked with `packaging_match_weak`.

## Files changed

- `backend/Services/AICohortFlowServices.cs`
- `backend.Tests/AICohortFlowServiceTests.cs`
- `STEP2_CONSERVATIVE_PACKAGING_MATCHER_NOTES.md`

## Tests added

- `PackagingMatcher_TreatsWeightsOnlyAsPartialWithoutProductCoverage`
- `PackagingMatcher_PairsLoadsAndWeightsOneToOne_AndMarksExtraWeightsAmbiguous`
- `FineTuneAdvice_BlocksWhenPackagingEvidenceIsPartialOrAmbiguous`

## Validation limitations

Frontend tests/typecheck/build were run successfully in this environment. Backend .NET tests were not run because the sandbox does not have the `dotnet` SDK installed.
