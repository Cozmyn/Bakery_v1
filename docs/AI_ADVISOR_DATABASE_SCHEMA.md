# AI Advisor database schema

This document describes the Step 2 AI Advisor database foundation.

## Table overview

| Table | Purpose | Populated in |
|---|---|---|
| `AI_RunFeatureSnapshots` | One AI-ready feature row per completed production run | Step 3 |
| `AI_LiveWindowFeatures` | One AI-ready feature row per live monitoring window | Step 5 |
| `AI_ProductBenchmarks` | Product/recipe/line/shift historical benchmark metrics | Step 4 |
| `AI_DeviationEvents` | Detected live deviations from benchmark or target | Step 5 |
| `AI_RootCauseCandidates` | Deterministic candidate causes with evidence and score | Step 6 |
| `AI_Recommendations` | Safe, approval-based recommendations | Step 7 |
| `AI_RecommendationFeedback` | Manager/operator feedback on recommendations | Step 8/9 |
| `AI_RecommendationWorkflowAudit` | Actor/timestamp/status audit trail for recommendation workflow transitions | Production Step 8 |
| `AI_RecommendationOutcomes` | Measured before/after KPI outcomes | Step 8/9 |
| `AI_DataQualityIssues` | Missing/invalid data observations that reduce AI confidence | Step 3+ |

## Main design principles

1. **AI tables are separate from core production tables.**
   Core tables such as `Runs`, `Products`, `MeasurementEvents`, `VisualDefectEvents`, and downtime data remain the source of truth.

2. **AI outputs are audit-friendly.**
   Recommendations, deviations, root causes, and outcomes are persisted rather than generated only on screen.

3. **AI evidence is structured.**
   Evidence fields are `jsonb` so later services can add structured facts such as metric values, comparisons, timestamps, and supporting signals.

4. **Human approval is built into the schema.**
   `AI_Recommendations` contains status, approval, implementation, rejection, and user fields. `AI_RecommendationWorkflowAudit` records each workflow transition with actor, UTC timestamp, previous status, new status, and policy decision.

5. **No direct machine-control table exists.**
   This schema intentionally supports decision support, not autonomous PLC writes.

## Key relationships

```text
Runs ── AI_RunFeatureSnapshots
Runs ── AI_LiveWindowFeatures
Runs ── AI_DeviationEvents ── AI_RootCauseCandidates
Runs ── AI_Recommendations ── AI_RecommendationFeedback
Runs ── AI_Recommendations ── AI_RecommendationWorkflowAudit
Runs ── AI_Recommendations ── AI_RecommendationOutcomes
Products ── AI_ProductBenchmarks
Products ── AI_DeviationEvents
Products ── AI_Recommendations
```

## Status values

### Deviation status

- `Open`
- `Acknowledged`
- `Closed`
- `Suppressed`

### Recommendation status

- `Pending`
- `Acknowledged`
- `Approved`
- `Rejected`
- `Implemented`
- `Measured`
- `Closed`
- `Expired`

## Safety fields

`AI_Recommendations` includes:

- `ActionType`
- `RiskLevel`
- `ApprovalRequired`
- `SafetyNotes`
- `FollowUpKpi`
- `ConfidenceScore`
- `ConfidenceLevel`

These fields support the approved safety design:

```text
Detect → Explain → Recommend → Human approval → Action → Monitor result → Learn
```

## Environmental data note

The AI feature tables already include environmental columns:

- ambient temperature,
- ambient humidity,
- dough temperature,
- water temperature.

Ambient temperature and ambient humidity are now sourced from `LineTelemetryEvents.AmbientTemperatureC` and `LineTelemetryEvents.AmbientHumidityPct` when populated. Dough temperature is now sourced from P1/P2 `MeasurementEvents.DoughTemperatureC` when populated. Water temperature remains unavailable until a trusted source field/event is added.
