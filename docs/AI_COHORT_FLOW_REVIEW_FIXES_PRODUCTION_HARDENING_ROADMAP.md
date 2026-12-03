# AI Cohort Flow Review Fixes - Production Hardening and Innovation Roadmap

This document consolidates the post-review improvement work after the critical architecture audit. It is intentionally strict: the AI Advisor must remain advisory-only and must not control PLC, SCADA, HMI, recipes, machines, line speed, temperature, proofing time, packaging settings, or production equipment.

## Current status after review-fix steps

Implemented in review-fix steps 1-4:

- Critical data-integrity fixes for cohort packaging match deduplication.
- Guard against false strict matching when `PieceSeqIndex` is unpopulated or all zero.
- Underweight full-box loss modeled as nominal full-box exposure, not actual underweight grams.
- `PackagingRejectValue` kept `null` when the schema has no reliable packaging reject economic signal.
- Early-signal trust tier based on actual first P1 event time, not the artificial bucket start only.
- Throughput and sellable throughput no longer inflated by inferred P3 windows.
- Cohort-level `MatchingMode` reflects the weakest downstream link.
- Historical baselines exclude partial / low-trust cohorts.
- Cp/Cpk is no longer calculated from cohort averages; capability requires raw observations and valid limits.
- Sequence gaps and out-of-order timestamp risks are surfaced as data-quality warnings.
- `fine-tune/review` and `fine-tune/advice` no longer refresh cohort data implicitly.
- Duplicate advice is suppressed for the same cohort inside the cooldown interval.
- UI panels replace raw JSON for operator-critical sections.
- Trust, packaging matching, row/lane balance, prediction readiness, and no-advice reasons are surfaced in operator-friendly views.

## Remaining hardening items before a supervised pilot

These are not optional for a serious factory pilot.

1. Run backend validation in a real .NET 8 environment:
   - `dotnet build`
   - `dotnet test`
   - migration dry-run against a PostgreSQL clone

2. Add real golden replay tests:
   - replay deterministic fixture runs through `AICohortFlowWindowService`;
   - assert exact recommendation/no-recommendation behavior;
   - assert advisory-only flags;
   - assert no production-control writes.

3. Add integration tests against PostgreSQL:
   - EF Core InMemory is useful for unit tests, but it does not validate PostgreSQL indexes, constraints, concurrency, JSON behavior, or migration SQL.

4. Add concurrency tests with real database isolation:
   - double-click `latest-20m`;
   - double-click `fine-tune/advice`;
   - concurrent `refresh-mature` and `fine-tune/review`.

5. Add schema support for packaging mechanical rejects if the business wants `PackagingRejectValue`:
   - current code intentionally keeps this value `null` because the schema does not expose a reliable reject signal.

6. Add explicit sensor/data quality dashboards:
   - PieceSeqIndex coverage per station;
   - event rate vs target throughput;
   - timestamp monotonicity;
   - P1/P2/VIS/P3/packaging completeness per cohort.

7. Add approval workflow state:
   - proposed;
   - reviewed;
   - accepted;
   - rejected;
   - verified;
   - expired.

8. Add audit trail for operator decisions:
   - who reviewed the advice;
   - what evidence was shown;
   - whether it was accepted/rejected;
   - what happened in the verification window.

## Pilot-readiness gate

Do not start even a supervised pilot until all of the following are true:

- Backend .NET build and tests pass.
- PostgreSQL migration dry-run passes on a clone.
- Advisory-only tests pass.
- No endpoint can write to recipes, machines, PLC/SCADA/HMI, or process settings.
- At least 10 representative golden replay fixtures execute real service logic.
- The UI clearly shows when packaging matching is inferred rather than strict identity.
- Operators are trained that AI output is recommendation-only.
- QA/legal metrology has approved underweight loss semantics.

## World-class innovation backlog

### 1. Cohort lineage graph
Show every cohort as a physical flow through P1 -> P2 -> VIS/VIES -> P3 -> packaging, with counts, timestamps, coverage, and matching mode per stage.

### 2. Confidence heatmap per flow stage
A visual heatmap for completeness/trust at each stage. This would make weak evidence obvious before an operator reads the recommendation.

### 3. Learned packaging delay distribution
Instead of a fixed P3->packaging delay, learn per-product and per-shift distributions from historical events. Use p50 as expected arrival and p10/p90 as the matching search interval.

### 4. Recommendation lifecycle and verification loop
Every recommendation should be verified against the next 2-3 mature cohorts. Track predicted vs observed outcome and degrade future trust when recommendations do not materialize.

### 5. No-advice analytics
Track why AI remains silent. If the system returns no-advice repeatedly because of low trust or missing data, surface a data-quality / sensor-quality alert.

### 6. SPC dashboard with validity gates
Show Cp/Cpk only when statistically valid. Always show sample size, source of limits, and whether the calculation uses raw data or aggregates.

### 7. Operator feedback loop
Let supervisors mark advice as useful / not useful / not actionable. Use this to improve workflow and detect bad recommendation patterns.

### 8. Masterdata quality dashboard
Flag missing process limits, inconsistent pack target/min/max, and products without nominal unit weight or value fields.

## Explicit non-goals

- No automatic application of recommendations.
- No PLC, SCADA, HMI, recipe, or machine write path.
- No hidden background control loop.
- No invented bread-to-box identity.
- No invented economic values when source data is missing.
