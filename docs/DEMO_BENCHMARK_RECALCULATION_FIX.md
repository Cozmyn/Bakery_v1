# Demo benchmark recalculation fix

## Problem

In the demo UI, clicking **Recalculate benchmarks** could appear to do nothing when historical AI run feature snapshots had not yet been created. Benchmarks are derived from `AI_RunFeatureSnapshots`; without those rows, the benchmark service has no product/time-series data to process.

Browser console messages such as `auth/refresh 401` before login and `A listener indicated an asynchronous response...` are not the benchmark failure; those are respectively unauthenticated session refresh and browser-extension noise.

## Fix

`POST /ai-advisor/recalculate/benchmarks` now performs a backend preflight:

1. Check whether matching `AI_RunFeatureSnapshots` already exist.
2. If not, create missing historical run feature snapshots in the same request.
3. Recalculate product benchmarks.
4. Return a stable response that includes benchmark results plus optional `featureSnapshotPreparation` diagnostics.

This means an admin can click **Recalculate benchmarks** directly in the demo and the backend will prepare missing snapshots first instead of silently producing no benchmark rows.

## UI improvement

The AI Advisor page now displays:

- benchmark recalculation message
- snapshot-preparation counts when auto-preparation was needed
- per-product benchmark status and messages

This makes it clear whether zero benchmarks means no data, not enough samples, low completeness, or a real backend error.
