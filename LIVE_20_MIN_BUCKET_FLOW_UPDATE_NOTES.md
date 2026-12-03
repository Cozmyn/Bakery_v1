# Live 20-Minute Bucket Flow Update

## Scope
This update changes the existing live data / live reporting 20-minute bucket model. It does not change the AI Advisor historical learning model or the AI 10-minute cohort analysis.

## Accepted live flow model
The live bucket is anchored at P1. P2 and VIS use the same P1 piece sequence range. P3 is aligned as the downstream VIS/manual-sort flow. Packaging is derived from P3Count and masterdata ProductsPerBox, not from an independent packaging time window.

Physical line model retained:

P1 -> Proofer -> P2 -> Oven -> VIS/VIES -> Manual Sorting -> Cooler/Freezer -> P3 -> Packaging

## Backend changes
- Added `LiveBucketMetrics` with reusable calculations for:
  - normalized pieces/hour for 20-minute buckets;
  - manual sort loss from VISCount - P3Count;
  - expected full boxes from floor(P3Count / ProductsPerBox);
  - remaining loose products;
  - packaged product equivalent;
  - selected chronological box weights by expected box index;
  - average/min/max/stddev box weight;
  - underweight box count and percent;
  - average over minimum = AverageBoxWeightG - MinimumRequiredBoxWeightG;
  - total over minimum kg = sum(max(0, BoxWeightG - MinimumRequiredBoxWeightG)) / 1000;
  - giveaway kg/value where economic data exists;
  - packaging status and completeness flags.
- Updated `AnalyticsBucketService` to persist upgraded JSON payloads in the existing `AnalyticsBuckets20` row JSON fields.
- Updated `/analytics/buckets20` and `/reports/run/{runId}/buckets20` responses to include a period summary plus enriched bucket DTOs.
- Added concise process context when available: proofer, oven, cooler/freezer, ambient, line speed, and encoder speed averages.
- Preserved existing dimensional P1/P2/P3 position payloads and VIS Pareto details.

## Frontend changes
- Updated the existing Analytics live bucket UI to show:
  - P1 pieces/hour;
  - P3 pieces/hour;
  - packaged pieces/hour;
  - manual sort loss;
  - average box weight;
  - average over minimum;
  - total over minimum kg;
  - underweight boxes;
  - packaging completeness.
- Added trend tiles for:
  - pieces/hour;
  - average box weight;
  - over-minimum kg;
  - manual sort loss;
  - underweight boxes.
- Updated the run report 20-minute bucket list to expose the new live bucket metrics.
- Missing packaging values are rendered as em dash/status, not zero.

## Updated DTO fields
Per bucket:
- `counts.bucketStartUtc`
- `counts.bucketEndUtc`
- `counts.productId`
- `counts.runId`
- `counts.p1Count`
- `counts.p2Count`
- `counts.visCount`
- `counts.p3Count`
- `counts.manualSortLossCount`
- `counts.manualSortLossPct`
- `piecesPerHour.p1PiecesPerHour`
- `piecesPerHour.p2PiecesPerHour`
- `piecesPerHour.visPiecesPerHour`
- `piecesPerHour.p3PiecesPerHour`
- `piecesPerHour.packagedPiecesPerHour`
- `piecesPerHour.targetPiecesPerHour`
- `piecesPerHour.*DeltaVsTarget`
- `packaging.packagingStatus`
- `packaging.productsPerBox`
- `packaging.minimumRequiredBoxWeightG`
- `packaging.expectedFullBoxCount`
- `packaging.remainingLooseProducts`
- `packaging.packagedProductEquivalent`
- `packaging.selectedBoxCount`
- `packaging.missingBoxWeights`
- `packaging.averageBoxWeightG`
- `packaging.minimumBoxWeightG`
- `packaging.maximumBoxWeightG`
- `packaging.boxWeightStdDevG`
- `packaging.underweightBoxCount`
- `packaging.underweightBoxPct`
- `packaging.averageOverMinimumG`
- `packaging.totalOverMinimumKg`
- `packaging.giveawayKg`
- `packaging.giveawayValue`
- `packaging.metricsFinal`
- `processContext.*`

Per response summary:
- `summary.bucketCount`
- `summary.bucketMinutes`
- `summary.piecesPerHour.{p1,p2,vis,p3,packaged}.{average,min,max,target,deltaVsTarget}`
- `summary.totalManualSortLossCount`
- `summary.averageManualSortLossPct`
- `summary.totalOverMinimumKg`
- `summary.totalUnderweightBoxCount`
- `summary.partialPackagingBucketCount`

## Packaging statuses
- `Complete`
- `PartialMissingWeights`
- `NoP3Count`
- `MissingProductsPerBox`
- `MissingMinimumBoxWeight`
- `NoBoxWeightsAvailable`

## Database migrations
No new migration was required. The live bucket rollup already stores flexible JSON payloads in `AnalyticsBuckets20`, so the new fields are added to the JSON payload and API DTOs without schema changes.

## Safety statement
The AI/live report remains advisory/reporting-only. No code in this update writes to PLC, SCADA, HMI, recipes, machine settings, line settings, proofer settings, oven settings, packaging settings, or production control systems.

## Demo/prod migrator hardening update
After deployment testing on Docker Desktop, the .NET based `db-migrator` container could terminate with exit code 139 before the API stack started. The live bucket implementation did not require any schema migration, but the compose dependency still blocked startup when the migrator process crashed.

Changes made:
- Replaced the demo and production `db-migrator` service with a lightweight `postgres:16` SQL migrator.
- Added `scripts/db/apply_sql_migrations.sh` to apply the existing ordered SQL migration files with:
  - PostgreSQL readiness wait;
  - `__BakerySchemaMigrations` history table creation;
  - advisory lock protection;
  - SHA-256 checksum validation;
  - per-migration transaction wrapping;
  - checksum-mismatch failure if an applied SQL file is later changed.
- Kept backend/worker startup gated on `db-migrator: service_completed_successfully`.
- Kept runtime API containers on `DatabaseMigrations__RunOnStartup=false` for the demo/prod paths using the dedicated migrator.

No live reporting schema migration was added; this is deployment hardening for the existing migration runner path.

## 2026-05-18 migrator view-definition fix

A deployment trace showed migration `20260517_000017_ai_llama_reasoning_layer.sql` failing at the BI view refresh step with PostgreSQL error `cannot change name of view column "UnderweightBoxCount" to "MaximumBoxWeightG"`. PostgreSQL does not allow `CREATE OR REPLACE VIEW` to change existing view column names or reorder inserted columns. The migration now explicitly drops and recreates the affected BI views inside the same migration transaction before creating the new definitions. This only affects reporting views; no production-control behavior is added.
