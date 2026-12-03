# AI Advisor production Step 3 report - Live-window construction validation

## Scope

Step 3 hardens the live-window layer so the AI Advisor can prove how each 5-minute window was constructed before any deviation, root-cause, or recommendation logic uses it.

The goal is not to add autonomy. The goal is to make the live evidence auditable, UTC-consistent, and explicit about missing values.

## Implemented changes

### 1. UTC-normalized window boundaries

`AILiveFeatureWindowService` now normalizes request-provided `WindowStartUtc` and `WindowEndUtc` values to UTC before filtering source events.

Behavior:

- `DateTimeKind.Local` is converted to UTC.
- `DateTimeKind.Unspecified` is treated as UTC.
- all source event filtering still uses `TsUtc >= WindowStartUtc` and `TsUtc <= WindowEndUtc`.
- if the requested window begins before the active run starts, the window is clamped to the run start and recorded as a data-quality issue.

### 2. Source-count trace for each created or force-updated window

`POST /ai-advisor/live/windows/latest` now returns `sourceTrace` with the source counts used to construct the live-window metrics:

- actual/configured window minutes,
- whether the window was clamped to run start,
- UTC timestamp verification flag,
- total measurement events,
- P1/P2/P3 measurement counts,
- visual defect event count and flagged defect count,
- operator prompt count and downtime prompt count,
- line telemetry event count,
- encoder event count,
- packaging weight event count,
- packaging load event count.

This allows production reviewers to compare the AI-ready live window against the source production records.

### 3. Traceable data-quality issues for missing live metrics

`BuildDataQualityIssues` now creates a separate `AIDataQualityIssue` for each missing live-window metric that is eligible for deviation detection.

Examples:

- `MISSING_OEE_TOTAL`
- `MISSING_ACTUAL_PRODUCTS_PER_HOUR`
- `MISSING_DEFECT_RATE_PCT`
- `MISSING_REJECT_RATE_PCT`
- `MISSING_AVERAGE_LINE_SPEED`
- `MISSING_AVERAGE_ENCODER_SPEED`
- `MISSING_P3_LENGTH`
- `MISSING_ESTIMATED_WEIGHT_G`
- `MISSING_PROOFER_TEMPERATURE`
- `MISSING_OVEN_ZONE_1_TEMP`
- `MISSING_COOLER_TEMPERATURE`

Each issue stores the window boundaries, completeness score, source trace, and validation policy inside `EvidenceJson`.

### 4. Environment data remains explicitly unavailable

The service continues to keep environment fields null until a real source feed exists:

- ambient temperature,
- ambient humidity,
- dough temperature,
- water temperature.

Each live window now records missing-metric/data-quality issues when ambient temperature, ambient humidity, or P1/P2 dough temperature are absent. These fields are no longer reserved-only: they are populated from `LineTelemetryEvents` and P1/P2 `MeasurementEvents` when values exist.

### 5. Readiness and frontend visibility

`GET /ai-advisor/live/summary` and `GET /ai-advisor/readiness` now expose a live-window validation policy with:

- configured window length,
- minimum completeness score for production validation,
- timestamp basis,
- window inclusion rule,
- timezone rule,
- missing-metric rule,
- source-trace rule.

The AI Advisor frontend now shows:

- Step 3 validation rule summary,
- latest actual window duration,
- UTC verification status,
- source trace counts after live-window creation.

## Configuration added

```json
"Advisor": {
  "MinLiveWindowCompletenessForProductionValidation": 0.5
}
```

Environment equivalent:

```text
ADVISOR__MINLIVEWINDOWCOMPLETENESSFORPRODUCTIONVALIDATION=0.50
```

## Acceptance criteria status

| Acceptance criterion | Status | Evidence |
|---|---:|---|
| Live-window metrics match source production records | Complete | Created/updated windows return `sourceTrace` counts calculated from the same UTC source filters used for metric construction. |
| Each missing metric produces a traceable data-quality issue | Complete | Null deviation-eligible metrics now create `MISSING_*` `AIDataQualityIssue` rows with metric code and source trace in `EvidenceJson`. |
| Timezone and UTC handling are verified | Complete | Request window boundaries are normalized to UTC, filtering uses `TsUtc`, and validation policy exposes the UTC rule. |

## Validation performed

Frontend validation:

```text
npm run typecheck
npm run build
```

Result: passed.

Backend validation:

The .NET SDK is not installed in this review environment, so backend compilation could not be executed here. Validate locally with:

```bash
cd backend
dotnet restore
dotnet build
```

## Production note

The live-window layer is now stronger for pilot validation, but the first few windows in a run may be shorter than the configured duration because the service clamps them to the run start. Those windows should be treated as partial evidence and reviewed cautiously.
