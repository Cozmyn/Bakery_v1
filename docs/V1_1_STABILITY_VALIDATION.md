# Bakery v1.1 stability validation

## Scope and release gate
All original 15 audit findings have implementation changes on the stability branch. Do not merge until the entire Bakery CI workflow succeeds for the current PR head. Do not disable tests or weaken evidence/approval gates to make CI green.

## Newly exposed test failures
The first runnable backend suite (CI run 47194370585) reported 135 passing and 47 failing out of 182. Most failures are in AI cohort, recommendation, reasoning and historical learning scenarios, which were hidden by earlier compilation failures.

- The authoritative production model is in `AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md` and `AI_ADVISOR_DECISION_POLICY.md`: P1-anchored 10-minute AI cohorts, P1/P2 strict, VIS/P3 count/time, packaging derived from P3 count and masterdata. Historical analytics may retain 20-minute buckets.
- Some existing tests use 20-minute fixture windows, contradictory box counts or downstream timing; reconcile each fixture and assertion against the accepted model, never revert the line model just to pass a test.
- Preserve advisory-only and human-approval requirements; no numeric advice should bypass insufficient evidence.
- The LLM response cap must be respected before buffering any response.
- Navigation properties are excluded from fine-tune recommendation JSON to avoid cycles; IDs and scalar evidence remain exposed.
- PostgreSQL migration 000026 adds durable batch receipts and timestamp-independent event keys. No historical data is deleted. Only committed industrial batches are acknowledged. The Edge's unacknowledged in-memory queue is not a durable disk spool and prolonged outages still need an operational replay/recovery plan.

## Before deployment
Run the full CI, test migrations on a production clone with backup, benchmark ingest under concurrent load, validate API/worker Redis live recovery, and execute physical hardware SAT separately.
