# AI Advisor production Step 2 report - benchmark quality gates

## Objective

Step 2 establishes benchmark quality gates so historical baselines are not treated equally regardless of evidence strength. The Advisor may still store low-confidence benchmark rows for transparency, but low-confidence benchmark evidence is inspect-only and cannot produce actionable operational recommendations.

## Production rule added

A benchmark must pass two levels of quality control:

1. **Benchmark creation gate**
   - Run snapshots must meet `Advisor:MinDataCompletenessForBenchmark`.
   - A product/context/metric benchmark must have at least `Advisor:MinBenchmarkSampleCount` usable completed-run metric values.

2. **Actionable baseline gate**
   - The benchmark must have at least `Advisor:MinRunsForBaseline` completed-run metric values.
   - The benchmark data quality must meet `Advisor:MinBenchmarkDataQualityForMediumConfidence`.
   - The benchmark confidence must meet `Advisor:MinBenchmarkConfidenceForActionableRecommendation`.

If the actionable baseline gate fails, recommendation generation downgrades the item to inspect-only guidance and marks `requiresMoreEvidence=true` in the stored evidence and structured action payload.

## Configurable thresholds

The following `Advisor` settings are now part of the production benchmark policy:

```json
{
  "MinDataCompletenessForBenchmark": 0.6,
  "MinBenchmarkSampleCount": 6,
  "MinRunsForBaseline": 30,
  "MinBenchmarkDataQualityForMediumConfidence": 0.6,
  "MinBenchmarkRunsForHighConfidence": 50,
  "MinBenchmarkDataQualityForHighConfidence": 0.75,
  "MinBenchmarkConfidenceForActionableRecommendation": "Medium"
}
```

## Backend changes

### `AIProductBenchmarkService`

Added a `BenchmarkQualityGatePolicy` that is returned in benchmark summary and benchmark list responses.

Benchmark calculation now skips product/context/metric rows with fewer than `MinBenchmarkSampleCount` usable metric values. Benchmarks that are created but do not meet the medium/high thresholds remain low confidence.

The summary now exposes:

- `actionableCurrentBenchmarks`
- `lowConfidenceCurrentBenchmarks`
- `qualityGatePolicy`
- per-product `actionableBenchmarkCount`

The current benchmark list now exposes `isActionableBaseline` per benchmark row.

### `AIRecommendationService`

Recommendation generation now checks the benchmark attached to a deviation. If the benchmark does not meet the actionable quality gate, the generated item is downgraded to:

- `ActionType=InspectOnly`
- `RiskLevel=Low`
- `ConfidenceLevel=Low`
- `ApprovalRequired=false`
- `requiresMoreEvidence=true`
- `safeToSuggest=false`

The stored `EvidenceJson` includes a `benchmarkQualityGate` assessment with the actual sample count, data quality, confidence level, and configured thresholds.

### `AIRecommendationWorkflowService`

Workflow protection now rejects approval or implementation of inspect-only items created because benchmark evidence is below the actionable quality gate. These items can still be acknowledged, rejected, commented on, or closed.

## Frontend changes

The AI Advisor benchmark panel now displays:

- current benchmark count,
- actionable baseline count,
- low-confidence baseline count,
- the active benchmark quality gate thresholds,
- per-product actionable benchmark count.

This makes benchmark quality visible to supervisors and reviewers instead of hidden in backend logic.

## Acceptance criteria status

| Acceptance criterion | Status |
|---|---|
| Minimum run count and data quality thresholds are configured | Complete |
| Product/context/metric benchmark confidence is visible | Complete |
| Low-confidence benchmarks do not produce actionable recommendations | Complete |

## Validation performed in this environment

Frontend validation was run successfully:

```bash
cd frontend
npm run typecheck
npm run build
```

Backend compile could not be run in this environment because the .NET SDK is not installed. Run this locally or in CI:

```bash
cd backend
dotnet restore
dotnet build
```

## Manual validation checklist for Step 2

1. Start the backend and authenticate as Admin.
2. Call `GET /ai-advisor/readiness` and confirm `productBenchmarkSummary.qualityGatePolicy` is present.
3. Recalculate historical snapshots.
4. Recalculate benchmarks.
5. Confirm benchmark rows with fewer than `Advisor:MinBenchmarkSampleCount` usable values are not created.
6. Confirm low-confidence benchmark counts appear on the AI Advisor page.
7. Create a deviation linked to a low-confidence benchmark.
8. Score root causes and generate recommendations.
9. Confirm the generated item is inspect-only with `requiresMoreEvidence=true`.
10. Confirm approval and implementation endpoints reject that inspect-only item as operational advice.

## Step 3 handoff

Step 3 should validate live-window construction against actual production events and make missing live metrics traceable as data-quality issues.
