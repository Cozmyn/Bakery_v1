# AI Historical Learning Engine

This document is the current source for the upgraded Bakery AI Advisor learning model.

## Safety boundary

The Advisor is advisory-only. It may write AI analysis, recommendation, simulation, and verification records, but it must never write to PLC, SCADA, HMI, recipes, line speed, proofer settings, oven settings, cooler/freezer settings, packaging settings, or any production-control target. Numeric recommendations require human review and approval outside the system.

## Physical line model

The line model is:

`P1 -> Proofer -> P2 -> Oven -> VIS/VIES -> Manual Sorting -> Cooler/Freezer -> P3 -> Packaging`

The learning cohort is anchored at P1 with a 10-minute window. P2 is matched strict one-to-one by product sequence within the P1 cohort. VIS/VIES is aligned by count/flow and first/last timestamps; order shuffle is accepted and no strict VIS identity mode is introduced. P3 is computed from VIS first/last timestamps plus VIS-to-P3 distance and integrated P3 encoder speed. Packaging is count-based from P3Count and ProductsPerBox.

## Structured feature storage

Migration `20260517_000016_ai_historical_learning_engine.sql` adds structured storage for:

- `AI_CohortFeatureVectors`
- `AI_ProductP1P2Matches`
- `AI_RowPositionFeatureVectors`
- `AI_MinuteProcessFeatureVectors`
- `AI_ProcessStageFeatureVectors`
- `AI_HistoricalSensitivityModels`
- `AI_NumericRecommendationCandidates`
- `AI_RecommendationSimulationResults`
- `AI_RecommendationVerificationResults`

JSON remains available for explanation and audit, but reporting and governance should use structured columns.

## Cohort alignment rules

1. P1 defines the 10-minute cohort and P1 sequence range.
2. P2 uses the same sequence range and is strict one-to-one.
3. VIS uses the same sequence range for count/flow alignment and stores first/last VIS timestamps.
4. P3Start and P3End are computed by integrating encoder speed from VIS first/last timestamps until the integrated distance reaches ProductProcessLimits.VisToP3DistanceMeters.
5. ManualSortLossCount is VISCount minus P3Count.
6. ExpectedFullBoxCount is floor(P3Count / ProductsPerBox).
7. RemainingLooseProducts is P3Count modulo ProductsPerBox.
8. Loose products are not forced into complete boxes.
9. No bread-to-box physical identity is invented.

## Stage-causal interpretation

- Proofer context can explain P1->P2 growth and uniformity.
- Oven context can explain VIS/VIES defects and post-bake quality.
- Cooler/freezer context can explain P3 dimensional drift and stability.
- Packaging context can explain box weight, giveaway, underweight risk, and known packaging loss.

Process telemetry is possible root-cause context only when real values exist, are out of range, and align with downstream changes. Missing telemetry is shown as missing/unavailable and is not invented.

## Recommendation policy

The numeric recommendation solver is conservative. It only produces concrete numbers when comparable historical cohorts and sensitivity evidence are sufficient. It blocks packaging target/giveaway optimization when underweight risk, P3 dimensional noncompliance, P1/P2 row-lane imbalance, high manual sort loss, or high VIS defects dominate.

Every numeric candidate records historical sample size, confidence, expected impact, risk, advisory-only status, human approval requirement, and verification window.
