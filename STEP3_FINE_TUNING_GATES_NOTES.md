# Step 3 — Strict fine-tuning gates

This step hardens the AI Advisor recommendation engine after the corrected physical flow model and conservative P3→packaging matcher.

## Implemented gates

Fine-tuning advice is now blocked unless all of the following are true:

- the selected cohort is mature (`IsMatured == true`);
- the cohort is not partial (`IsPartial == false`);
- `P1Count >= 5`;
- `TrustRate >= Advisor:FineTune:MinimumTrustRateForAdvice` (default 65%);
- packaging is not partial/not-available and has paired packaging boxes;
- `PackagingMatchJson.packagingQualityScore >= Advisor:FineTune:MinimumPackagingQualityScoreForAdvice` (default 90);
- `BenchmarkComparisonJson.signalStability.isStable == true`;
- `BenchmarkComparisonJson.signalStability.sampleCount >= Advisor:FineTune:MinimumStableCohortsForAdvice` (default 3);
- there is no severe data-quality warning in `EvidenceJson`;
- current underweight risk is within the allowed threshold;
- predicted underweight risk after the suggested target reduction remains within the allowed threshold.

## New no-advice reasons

- `cohort_not_mature`
- `cohort_partial`
- `trust_below_advice_threshold`
- `packaging_quality_too_low`
- `signal_unstable_or_benchmark_not_ready`
- `data_quality_risk`
- `predicted_underweight_risk_too_high`

## Advisory-only boundary

This step only changes whether text advice is produced. It does not add endpoints, jobs, or code that can control PLC, SCADA, HMI, recipes, machine settings, temperature, proofing time, line speed, or packaging settings.

## Tests added/updated

- fine-tune advice requires mature/non-partial evidence;
- fine-tune advice blocks predicted underweight risk above threshold;
- fine-tune advice requires stable benchmark evidence;
- fine-tune advice uses manual ready cohorts for positive expected-output assertions;
- cooldown behavior is tested across different cohorts of the same product.

## Validation limitation

Frontend checks pass in this sandbox. Backend .NET tests cannot be executed here because the sandbox does not provide the .NET SDK.
