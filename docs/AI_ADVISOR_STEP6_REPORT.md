# AI Advisor Step 6 Report - Advisory-only root-cause scoring

## Purpose

Step 6 adds deterministic root-cause scoring for deviation events created in Step 5.

This step keeps the system strictly advisory-only:

- The AI Advisor reads production and AI tables.
- It writes ranked root-cause evidence into AI-owned tables.
- It provides text-based insight for managers/operators.
- It does not modify machines, PLCs, SCADA, process setpoints, or production equipment.

## Backend files added

- `backend/Services/AIRootCauseScoringService.cs`

## Backend files updated

- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/appsettings.json`
- `.env.example`

## New endpoints

```text
GET  /ai-advisor/root-causes/summary
GET  /ai-advisor/root-causes?deviationEventId={id}&runId={id}&maxResults=100
POST /ai-advisor/score-root-causes
```

`POST /ai-advisor/score-root-causes` is admin-only.

## What the root-cause engine evaluates

The deterministic engine uses available project data only:

- `AI_DeviationEvents`
- `AI_LiveWindowFeatures`
- `ProductProcessLimits`
- `OperatorEvents`
- `OperatorPrompts`
- `VisualDefectEvents`
- `Batches`
- `Alerts`
- packaging and process values already summarized into live windows

## Root-cause categories

The engine can create ranked candidates for:

- `LineSpeed`
- `DowntimeArea`
- `Proofer`
- `Oven`
- `CoolingFreezing`
- `Packaging`
- `QualityDefect`
- `Maintenance`
- `Environment`
- `BatchTransitionInferred`
- `MaterialPossibleUnconfirmed`

## Important limitation handling

Because the project does not have material-lot, supplier, operator-ID, team, PLC fault-code, or packaging fault-code data, the engine must not claim those as confirmed causes.

Allowed wording example:

```text
A material-related issue is possible, but material lot data is not available to confirm.
```

Forbidden wording example:

```text
The flour lot caused the defect.
```

## Advisory-only safety boundary

The root-cause evidence includes an advisory-only safety boundary:

```text
AI Advisor only reads production data and writes text/evidence into AI tables.
It cannot and must not control machines or change production equipment settings.
```

## Configuration added

```json
"Advisor": {
  "RootCauseMaxCandidatesPerDeviation": 5
}
```

Environment variable:

```text
ADVISOR__ROOTCAUSEMAXCANDIDATESPERDEVIATION=5
```

## Frontend updates

`frontend/src/pages/aiAdvisor.tsx` now shows:

- total root-cause candidates,
- deviations already scored,
- open deviations not yet scored,
- candidates created in the last 24 hours,
- category breakdown,
- latest root-cause candidates,
- an admin button to score root causes.

## What Step 6 does not do

Step 6 does not:

- generate final recommendations,
- call an LLM,
- approve actions,
- track action outcomes,
- modify production data,
- control machines or equipment.

## Next step

Step 7 should add safe text recommendation templates generated from deviation events and root-cause candidates.
Recommendations must remain advisory text only and must include human approval/feedback fields.
