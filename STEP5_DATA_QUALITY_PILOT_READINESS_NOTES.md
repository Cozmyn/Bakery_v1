# Step 5 - Data Quality + Pilot Readiness

This step finalizes the second-review hardening pass around data quality, pilot readiness, and no-advice analytics.

## Implemented

- Added explicit cohort data-quality scoring inside `EvidenceJson.dataQuality`.
- Added station-level data quality interpretation for P1 sequence, strict P1->P2 alignment, VIS time-window inference, P3 after manual sorting, and packaging matching.
- Added pilot-level summary counters to `GET /ai-advisor/cohorts/summary`:
  - cohorts with data-quality warnings;
  - weak packaging evidence;
  - stale incomplete cohorts;
  - no-advice analytics endpoint reference.
- Added `GET /ai-advisor/fine-tune/no-advice-analytics` to explain why AI Advisor stayed silent.
- Updated UI with a Data quality & pilot readiness panel.
- Added frontend tests for data-quality/packaging quality grading and no-advice trend explanation.

## Advisory-only boundary

No code in this step modifies PLC, SCADA, HMI, recipes, machines, line speed, temperatures, proofing time, packaging settings, or production equipment.

The new analytics are read-only AI evidence and operator guidance.

## Remaining backend validation requirement

The sandbox does not include the .NET SDK, so backend compilation and xUnit execution must be run in a .NET 8 environment.
