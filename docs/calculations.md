# Calculation notes: OEE buckets vs AnalyticsBucket20

This file exists to prevent accidental changes to calculations that look similar but serve different plant/reporting purposes.

## 1. AnalyticsBucket20: P1/P2/VIS/P3 visual bucket

**Code path**

- `backend/Services/AnalyticsBucketService.cs`
- `GET /analytics/buckets20`
- `GET /reports/run/{runId}/buckets20`

**Purpose**

This is the existing visual 20-minute analytics view for P1, P2, VIS and P3. It is not an OEE calculation.

**Current logic intentionally retained**

1. P1 defines the 20-minute time bucket.
2. The bucket stores the P1 `PieceSeqIndex` range.
3. P2 is mapped by that same `PieceSeqIndex` range.
4. VIS is mapped by that same `PieceSeqIndex` range.
5. P3 is mapped by a VIS-derived time window plus the product `VisToP3Minutes` offset.
6. P3 per-position values use a stable pseudo-random distribution so the UI does not jitter while better piece tracking is unavailable.

**Do not change this flow casually.** It drives the current P1/P2/VIS/P3 20-minute visualization.

## 2. OEE buckets: APQ/time-window calculation

**Code path**

- `backend/Services/OeeService.cs`
- `GET /oee/run/{runId}`
- `GET /reports/run/{runId}`
- `GET /reports/run/{runId}/csv`

**Purpose**

OEE buckets calculate Availability, Performance and Quality over a time bucket. They are separate from `AnalyticsBucket20`.

## 3. OEE bucket modes

The API now supports an optional query parameter:

```text
bucketMode=legacy | strict
```

### `legacy` mode

Default. Keeps existing report behaviour.

- Availability window: bucket start to bucket end.
- Count window: bucket start to final run/drain `countsEndUtc`.
- Use this for current production reports until the plant approves a change.

### `strict` mode

Opt-in diagnostic mode.

- Availability window: bucket start to bucket end.
- Count window: bucket start to `min(bucket end, countsEndUtc)`.
- Prevents early OEE buckets from counting later production in the same run.

Example:

```text
GET /oee/run/{runId}?bucketMinutes=10&bucketMode=strict
GET /reports/run/{runId}?bucketMinutes=10&bucketMode=strict
GET /reports/run/{runId}/csv?bucketMinutes=10&bucketMode=strict
```

## 4. Safe migration rule

The current UI remains on `bucketMode=legacy` by default. To change the plant report later:

1. Run both modes on the same historical runs.
2. Compare results with process engineers.
3. Confirm which mode matches the desired bakery reporting definition.
4. Only then change the frontend default.


## Step 4 additions: industrial reporting safeguards

### Shift summary
`GET /reports/shifts` uses the `ShiftCalendars` master table rather than hardcoded shift windows. The default seed still creates three 8-hour shifts: A 06:00-14:00, B 14:00-22:00, and C 22:00-06:00. The endpoint builds local-time shift windows in the requested timezone and converts them to UTC before aggregating events.

This is separate from `GET /reports/period?group=shift`; existing trend reports are kept for compatibility.

### OEE loss monetization
`OeeService.SegmentMoney` now includes speed, downtime, quality, pre-line scrap, changeover, and total loss cost fields. Existing speed loss fields are kept for compatibility. Changeover loss is exposed as zero inside normal OEE windows until a future changeover-target model explicitly tags windows as changeover loss.

### PDF production report
`GET /reports/run/{runId}/pdf` creates a text-only PDF batch/run report with product, times, counts, VIS defects, OEE summary, batches, weight samples, downtime summary, and sign-off lines. It does not modify any OEE or analytics calculations.
