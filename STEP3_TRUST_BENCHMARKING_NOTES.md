# Step 3 - Trust, Benchmarking and Explainability Hardening

Scope: backend-only hardening plus tests for AI Cohort Flow. No PLC, SCADA, HMI, recipe, machine, setting or production-control write path was added.

## Implemented

- Replaced the simple confidence-style TrustRate with a component-based trust calculation.
- TrustRate now considers:
  - data completeness;
  - cohort maturity classification: under 20m, 20-40m, 40-60m, 60m+;
  - P3 matching mode: Strict, Linked, Inferred, Partial, NotAvailable;
  - packaging match mode/status;
  - event volume;
  - flow completeness P1 -> P2 -> VIS/VIES -> P3 -> packaging;
  - stability of the last 2-3 cohorts;
  - benchmark sample quality;
  - availability of packaging masterdata limits.
- TrustExplanation now uses the required explicit style, for example:
  - `Trust 62%: P1/P2/VIS/P3 sunt complete, ambalarea este match-uita partial prin timp + count, nu prin identitate produs...`
- BenchmarkComparisonJson now includes:
  - median, mean, p10/p25/p75/p90, stddev, coefficient of variation, min/max;
  - rolling baselines over 20/40/60/80 minutes;
  - historical baseline over recent cohorts;
  - best stable cohort;
  - simplified Cp/Cpk capability for average box weight when enough data and LSL/USL exist;
  - capability placeholders for P1/P2/P3 estimated weights when tolerance masterdata is not sufficient.
- EvidenceJson now includes:
  - P1 cohort evidence;
  - P2 delta from P1;
  - VIS/VIES pareto and defect rate;
  - P3 matching mode and P2 -> P3 delta;
  - packaging loss/risk evidence;
  - trust component JSON;
  - explicit advisory-only boundary.
- PredictionJson now marks low-trust predictions explicitly when packaging/matching is immature.
- AlertJson now includes unstable signal and row/lane imbalance warnings when detected.

## Tests added

- `Latest20_WritesExplainableTrustComponents_BenchmarkAndPredictionJson`
- `Benchmark_CalculatesCapability_WhenTwentyHistoricalCohortsAndLimitsExist`

## Validation performed here

- Frontend typecheck: OK
- Frontend production build: OK
- Backend build/test: not executed because this container has no .NET SDK (`dotnet` missing).

## Known limitations after Step 3

- Backend compile/test still needs to be run in a .NET 8 SDK environment.
- Mature 40/60/80+ refresh of older partial cohorts is not yet fully automated; the trust model now supports those maturity classes, but Step 4 should wire API behavior so older partial cohorts can be refreshed deterministically.
- P3 -> packaging remains inferred by time + count because the schema has no bread-to-box identity.
