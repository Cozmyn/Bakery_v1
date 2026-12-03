# Step 2 - TrustRate, Benchmark and SPC Hardening

Scope: address the review feedback around false precision, weak benchmark hygiene, small-sample trust, SPC capability misuse, and data-quality risks. AI Advisor remains advisory-only and does not write PLC/SCADA/HMI/recipe/machine settings.

Implemented:

1. Benchmark baseline hygiene
   - Historical AI cohort benchmark now excludes partial and low-trust cohorts.
   - Baseline requires mature, non-partial cohorts with TrustRate >= 55.
   - When the current cohort has line identity, benchmark permits same line or legacy null-line records; this avoids silently dropping older migrated AI cohorts.
   - BenchmarkComparisonJson now exposes totalCandidateCount, filteredOutCount, filterPolicy and benchmarkQuality.

2. SPC / Cp-Cpk hardening
   - Cp/Cpk is no longer computed from cohort averages.
   - Capability output now states that it uses raw individual measurements or raw packaging weights only.
   - Minimum sample threshold was raised to 30 raw observations with valid LSL/USL.
   - If raw observations are insufficient, capability is unavailable with an explicit reason instead of false precision.

3. TrustRate hardening
   - TrustRate now penalizes small samples more aggressively.
   - Inferred/partial packaging has a hard cap.
   - Inferred/unavailable P3 has a hard cap.
   - Missing or late packaging is penalized more strongly.
   - Sequence data-quality warnings reduce trust.
   - Trust components JSON exposes caps and dataQuality.

4. Data-quality detection
   - Detects weak PieceSeqIndex coverage.
   - Detects sequence gaps in P1 cohort span.
   - Detects out-of-order timestamps when sorted by PieceSeqIndex.
   - Data-quality warnings are persisted in EvidenceJson and surfaced in AlertJson.

5. VIS/VIES defect-rate semantics
   - Cohort VisDefectRatePct is now defect count divided by P1 cohort size.
   - EvidenceJson also exposes inspectedDefectRatePct and inspectionCoveragePct.

6. Signal stability
   - Stability now considers sellable throughput, VIS defects, average box weight, underweight risk and P3 rejects.
   - Benchmark warnings include unstable_signal and baseline_filtered.

7. Operator-facing strings
   - Remaining fine-tune no-advice messages touched by this step were converted to English.

Tests added/updated:
- Benchmark_ExcludesPartialAndLowTrustCohorts_FromHistoricalBaseline
- Benchmark_DoesNotComputeCapability_FromCohortAveragesOnly
- Latest20_FlagsSequenceGaps_AsDataQualityRisk

Validation in this environment:
- frontend npm install: OK
- frontend typecheck: OK
- frontend build: OK
- frontend test:ci: OK, 8 passed
- backend dotnet build/test: not run because dotnet SDK is unavailable in this container
