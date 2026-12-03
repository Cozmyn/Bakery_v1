# IMPORTANT — AI Cohort Flow line model: do not change without process approval

This project must follow the real bakery-line model below. Do not replace it with theoretical per-bread tracking after P2 unless the production line is physically changed and the change is approved by process engineering/QA.

## Accepted physical model

1. **P1 defines the 10-minute P1-anchored AI cohort.**
   - Example: 500 products in 10 minutes.
   - The cohort is based on actual products passing P1 during `[BucketStartUtc, BucketEndUtc)`.

2. **P1 → P2 is strict one-to-one.**
   - Product layout/order is preserved.
   - P1/P2 can use `PieceSeqIndex`, `RowIndex`, and `PosInRow` for physical comparisons.

3. **VIS/VIES is count/time aligned, not one-to-one.**
   - All products that pass P1/P2 are expected to pass VIS.
   - VIS order may be slightly shuffled: e.g. `1,2,3,4` can arrive as `3,2,4,1` within seconds.
   - Do not require carried identity or 1:1 matching at VIS.
   - Calculate VIS defect yield over the same 10-minute P1-anchored cohort by count/time alignment.

4. **P3 is count/time aligned after VIS and manual sorting.**
   - Some products may be manually removed between VIS and P3.
   - Use masterdata/process configuration for `P1ToVisDelayMinutes` and `VisToP3DelayMinutes`.
   - Compute the P3 window as:
     - `P3Start = P1Start + P1ToVisDelay + VisToP3Delay`
     - `P3End = P1End + P1ToVisDelay + VisToP3Delay + P3SearchWindow`
   - `ManualSortLossCount = VIS expected/observed cohort count - P3Count` when plausible.

5. **Packaging is count-based from P3, not an independent time window.**
   - Use masterdata `ProductsPerBox`.
   - `ExpectedFullBoxCount = floor(P3Count / ProductsPerBox)`.
   - `RemainingLooseProducts = P3Count % ProductsPerBox`.
   - Use the corresponding complete box weights to compute average/min weight, underweight risk, giveaway, and known packaging loss.
   - Do not invent bread-to-box identity.

## Safety/advisory policy

- AI Advisor is advisory-only.
- It must never modify PLC, SCADA, HMI, recipes, machine settings, line speed, temperature, proofing, packaging settings, or production control records.
- Default fine-tuning policy is **review-only** for downstream inferred evidence.
- Fine-tuning advice may only be enabled by explicit configuration/signoff and must remain human-approved.

## Do not reintroduce these incorrect assumptions

- Do not require VIS carried physical identity for the current line.
- Do not match P3 one-to-one with P1/P2/VIS.
- Do not use packaging by independent time-window matching as the primary model.
- Do not treat legacy `SellableProductsPerHour` as final sellable output. Use the stage-specific KPIs.
- Do not delete packaging-match audit history in migrations.

## Required evidence fields

`EvidenceJson` should keep the model visible with fields like:

- `cohortModel`
- `stageMatching`
- `delayModel`
- `outputBreakdown`
- `manualSortLossEstimate`
- `packaging.matching = count_based_from_p3_products_per_box`

This file is intentionally duplicated from the implementation notes so future reviewers do not accidentally change the core logic.


## Dimensional uniformity and P3 dimensional limits

P1/P2 row-lane dimensional uniformity must run together with the 10-minute P1-anchored yield analysis. Use dimensions/volume, not estimated weight, as the primary signal because density can be wrong. P3 acceptance must be checked against masterdata dimensional limits. Packaging optimization must minimize giveaway while never allowing underweight boxes. If P1/P2 dimensions are not uniform or P3 dimensions are outside limits, dimensional correction takes priority over packaging weight-target reduction.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
