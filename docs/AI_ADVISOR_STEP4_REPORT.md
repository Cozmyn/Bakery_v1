# AI Advisor Step 4 Report - Product Benchmark Engine

## Purpose

Step 4 adds the deterministic product benchmark engine. It converts historical run feature snapshots from Step 3 into benchmark records that later live AI services can compare against.

This step still does not create live deviations, root causes, recommendations, or LLM output.

## Backend changes

Added:

- `backend/Services/AIProductBenchmarkService.cs`

Updated:

- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/appsettings.json`

## New endpoints

```http
GET /ai-advisor/benchmarks/summary
GET /ai-advisor/benchmarks?productId={id}&metricCode={code}&maxResults=250
POST /ai-advisor/recalculate/benchmarks
```

`POST /ai-advisor/recalculate/benchmarks` is restricted to `AdminOnly`.

## Benchmark calculation

Benchmarks are calculated from `AI_RunFeatureSnapshots` and stored in `AI_ProductBenchmarks`.

Each benchmark includes:

- sample count
- mean
- median
- P10
- P25
- P75
- P90
- standard deviation
- best-run median
- data quality score
- confidence level
- validity timestamps

## Benchmark contexts

The service creates benchmarks at multiple levels when data is available:

1. Product only
2. Product + line
3. Product + recipe + line
4. Product + recipe + line + shift

This allows Step 5 to choose the most specific benchmark available, then fall back to broader product-level history when there is not enough context-specific history.

## Supported metrics

The benchmark service supports production, quality, downtime, speed, dimension, weight, packaging, process, and environment metrics, including:

- `OEE_TOTAL`
- `OEE_AVAILABILITY`
- `OEE_PERFORMANCE`
- `OEE_QUALITY`
- `ACTUAL_PRODUCTS_PER_HOUR`
- `DEFECT_RATE_PCT`
- `REJECT_RATE_PCT`
- `DOWNTIME_MINUTES`
- `DOWNTIME_EVENTS_COUNT`
- `UNPLANNED_DOWNTIME_MINUTES`
- `AVERAGE_LINE_SPEED`
- `AVERAGE_ENCODER_SPEED`
- `SPEED_STABILITY_SCORE`
- `P1_LENGTH`, `P1_WIDTH`, `P1_HEIGHT`
- `P2_LENGTH`, `P2_WIDTH`, `P2_HEIGHT`
- `P3_LENGTH`, `P3_WIDTH`, `P3_HEIGHT`
- `ESTIMATED_WEIGHT_G`
- `BOX_WEIGHT_G`
- `PACKAGING_REJECT_RATE`
- `PROOFER_TEMPERATURE`
- `PROOFER_TIME`
- `OVEN_ZONE_1_TEMP` to `OVEN_ZONE_4_TEMP`
- `COOLER_TEMPERATURE`
- `FREEZER_TEMPERATURE`
- `AMBIENT_TEMPERATURE`
- `AMBIENT_HUMIDITY`
- `DOUGH_TEMPERATURE`
- `WATER_TEMPERATURE`

## Confidence rules

Current confidence logic:

| Usable snapshot count | Data quality | Confidence |
|---:|---:|---|
| 50+ | 0.75+ | High |
| 30+ | 0.60+ | Medium |
| otherwise | any | Low |

This prevents later AI steps from making strong claims from weak history.

## Data quality filter

Only snapshots with `DataCompletenessScore >= Advisor:MinDataCompletenessForBenchmark` are used.

Default:

```json
"Advisor": {
  "MinDataCompletenessForBenchmark": 0.50
}
```

## Frontend changes

Updated:

- `frontend/src/pages/aiAdvisor.tsx`

The AI Advisor page now shows:

- current benchmark count
- products with benchmarks
- expired benchmark versions
- products with snapshots but no benchmarks
- metric count
- confidence breakdown
- product benchmark summary
- admin action to recalculate benchmarks

## Safety and scope

Step 4 does not:

- monitor live production
- create deviation events
- create recommendations
- call an LLM
- modify PLCs or machine settings

The next approved step is Step 5: live feature windows and deviation detection.
