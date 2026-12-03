-- AI/backend/database hardening for the accepted 20-minute count-based line model.
-- Additive and audit-preserving: no VIS identity mode, no P3 one-to-one tracking,
-- no bread-to-box identity, and no packaging time-window identity matching.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- Live window dimensions: keep the legacy/live path consistent with P1/P2/P3 dimensional guardrails.
ALTER TABLE IF EXISTS "AI_LiveWindowFeatures"
  ADD COLUMN IF NOT EXISTS "AverageP1Width" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageP1Height" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageP2Width" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageP2Height" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageP3Width" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageP3Height" numeric NULL;

CREATE INDEX IF NOT EXISTS "IX_AI_LiveWindowFeatures_Product_P1Width_Window"
  ON "AI_LiveWindowFeatures" ("ProductId", "AverageP1Width", "WindowStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LiveWindowFeatures_Product_P2Width_Window"
  ON "AI_LiveWindowFeatures" ("ProductId", "AverageP2Width", "WindowStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LiveWindowFeatures_Product_P3Width_Window"
  ON "AI_LiveWindowFeatures" ("ProductId", "AverageP3Width", "WindowStartUtc");

-- Historical quantity-basis split. P1/P2 counts are upstream bases and must not be labeled final sellable output.
ALTER TABLE IF EXISTS "AI_RunFeatureSnapshots"
  ADD COLUMN IF NOT EXISTS "ProducedQuantityP1" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ConfirmedQuantityP2" numeric NULL,
  ADD COLUMN IF NOT EXISTS "InspectedQuantityVIS" numeric NULL,
  ADD COLUMN IF NOT EXISTS "P3Quantity" numeric NULL,
  ADD COLUMN IF NOT EXISTS "PackagedFullBoxCount" integer NULL,
  ADD COLUMN IF NOT EXISTS "PackagedProductEquivalent" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ManualSortLossQuantity" numeric NULL,
  ADD COLUMN IF NOT EXISTS "SellableQuantityBasis" varchar(80) NOT NULL DEFAULT 'Unavailable',
  ADD COLUMN IF NOT EXISTS "QuantityBasisJson" jsonb NOT NULL DEFAULT '{}'::jsonb;

UPDATE "AI_RunFeatureSnapshots"
SET "P3Quantity" = COALESCE("P3Quantity", "ActualQuantity"),
    "SellableQuantityBasis" = CASE
      WHEN COALESCE("SellableQuantityBasis", '') IN ('', 'Unavailable') AND "ActualQuantity" IS NOT NULL THEN 'legacy_actual_quantity_assumed_p3'
      ELSE "SellableQuantityBasis"
    END,
    "QuantityBasisJson" = CASE
      WHEN "QuantityBasisJson" IS NULL OR "QuantityBasisJson" = '{}'::jsonb THEN
        jsonb_build_object(
          'selectedBasis', CASE WHEN "ActualQuantity" IS NULL THEN 'Unavailable' ELSE 'legacy_actual_quantity_assumed_p3' END,
          'selectedQuantity', "ActualQuantity",
          'warning', 'Legacy rows may have used ActualQuantity as an aggregate; new snapshots store explicit P1/P2/VIS/P3/packaging quantity bases.',
          'rule', 'P1/P2 upstream counts are not final sellable output. VIS is count/time aligned. P3 is after VIS and manual sorting. Packaging is derived from floor(P3Count / ProductsPerBox).'
        )
      ELSE "QuantityBasisJson"
    END
WHERE "ActualQuantity" IS NOT NULL
  AND "P3Quantity" IS NULL;

CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Product_QuantityBasis"
  ON "AI_RunFeatureSnapshots" ("ProductId", "SellableQuantityBasis", "RunStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Product_P3Quantity"
  ON "AI_RunFeatureSnapshots" ("ProductId", "P3Quantity", "RunStartUtc");

-- Structured AI reporting/governance fields. JSON remains explanation, not the primary reporting state.
ALTER TABLE IF EXISTS "AI_DeviationEvents"
  ADD COLUMN IF NOT EXISTS "ReliabilityStatus" varchar(60) NOT NULL DEFAULT 'LiveDeviationEvidence',
  ADD COLUMN IF NOT EXISTS "RequiresMoreEvidence" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "HumanReviewRequired" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "BlocksActionableRecommendation" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "BenchmarkGateStatus" varchar(80) NOT NULL DEFAULT 'evaluated',
  ADD COLUMN IF NOT EXISTS "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'unknown',
  ADD COLUMN IF NOT EXISTS "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'advisory_only';

ALTER TABLE IF EXISTS "AI_RootCauseCandidates"
  ADD COLUMN IF NOT EXISTS "CandidateBatchId" uuid NOT NULL DEFAULT uuid_generate_v4(),
  ADD COLUMN IF NOT EXISTS "CandidateBatchVersion" integer NOT NULL DEFAULT 1,
  ADD COLUMN IF NOT EXISTS "IsCurrent" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "IsSuperseded" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "SupersededAtUtc" timestamptz NULL,
  ADD COLUMN IF NOT EXISTS "SupersededReason" varchar(240) NULL,
  ADD COLUMN IF NOT EXISTS "RootCauseScoringVersion" varchar(80) NOT NULL DEFAULT 'root-cause-scoring.v2',
  ADD COLUMN IF NOT EXISTS "RequiresMoreEvidence" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "RequiresExpertValidation" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "ReliabilityStatus" varchar(60) NOT NULL DEFAULT 'HumanReviewRequired',
  ADD COLUMN IF NOT EXISTS "HumanReviewRequired" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "BlocksActionableRecommendation" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "BenchmarkGateStatus" varchar(80) NOT NULL DEFAULT 'not_applicable',
  ADD COLUMN IF NOT EXISTS "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'unknown',
  ADD COLUMN IF NOT EXISTS "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'advisory_only';

ALTER TABLE IF EXISTS "AI_Recommendations"
  ADD COLUMN IF NOT EXISTS "ReliabilityStatus" varchar(60) NOT NULL DEFAULT 'NeedsMoreEvidence',
  ADD COLUMN IF NOT EXISTS "RequiresMoreEvidence" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "HumanReviewRequired" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "BlocksActionableRecommendation" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "BenchmarkGateStatus" varchar(80) NOT NULL DEFAULT 'unknown',
  ADD COLUMN IF NOT EXISTS "RecommendationVersion" integer NOT NULL DEFAULT 1,
  ADD COLUMN IF NOT EXISTS "RootCauseScoringVersion" integer NOT NULL DEFAULT 1,
  ADD COLUMN IF NOT EXISTS "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'unknown',
  ADD COLUMN IF NOT EXISTS "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'advisory_only';

ALTER TABLE IF EXISTS "AI_CohortFlowWindows"
  ADD COLUMN IF NOT EXISTS "ReliabilityStatus" varchar(80) NOT NULL DEFAULT 'Unknown',
  ADD COLUMN IF NOT EXISTS "RequiresMoreEvidence" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "HumanReviewRequired" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "BlocksActionableRecommendation" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "BenchmarkGateStatus" varchar(80) NOT NULL DEFAULT 'Unknown',
  ADD COLUMN IF NOT EXISTS "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'Unknown',
  ADD COLUMN IF NOT EXISTS "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'AdvisoryOnlyHumanApprovalRequired',
  ADD COLUMN IF NOT EXISTS "DominantPriority" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "NoAdviceReasonCode" varchar(160) NULL;

ALTER TABLE IF EXISTS "AI_FineTuneRecommendations"
  ADD COLUMN IF NOT EXISTS "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'advisory_only',
  ADD COLUMN IF NOT EXISTS "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'unknown',
  ADD COLUMN IF NOT EXISTS "RecommendationVersion" varchar(80) NOT NULL DEFAULT 'fine-tune.v2';

CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_StructuredReporting"
  ON "AI_DeviationEvents" ("ReliabilityStatus", "DecisionPolicyStatus", "DetectedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RootCauseCandidates_Batch_Current"
  ON "AI_RootCauseCandidates" ("DeviationEventId", "IsCurrent", "Rank");
CREATE INDEX IF NOT EXISTS "IX_AI_RootCauseCandidates_BatchVersion"
  ON "AI_RootCauseCandidates" ("DeviationEventId", "CandidateBatchVersion");
CREATE INDEX IF NOT EXISTS "IX_AI_RootCauseCandidates_StatusPolicy"
  ON "AI_RootCauseCandidates" ("RequiresMoreEvidence", "HumanReviewRequired", "CreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_StructuredReporting"
  ON "AI_Recommendations" ("RequiresMoreEvidence", "HumanReviewRequired", "BlocksActionableRecommendation");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_StatusQualityPolicy"
  ON "AI_Recommendations" ("BenchmarkGateStatus", "DataQualityStatus", "DecisionPolicyStatus");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFlowWindows_StatusQualityPolicy"
  ON "AI_CohortFlowWindows" ("DataQualityStatus", "DecisionPolicyStatus", "BucketEndUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_FineTuneRecommendations_StatusQualityPolicy"
  ON "AI_FineTuneRecommendations" ("DataQualityStatus", "DecisionPolicyStatus", "RecommendationCreatedAtUtc");

-- Database-enforced active deviation dedupe. Historical rows are retained; older active duplicates are closed/suppressed first.
WITH ranked AS (
  SELECT "Id",
         ROW_NUMBER() OVER (
           PARTITION BY "DedupeKey"
           ORDER BY "DetectedAtUtc" DESC, "CreatedAtUtc" DESC, "Id" DESC
         ) AS rn
  FROM "AI_DeviationEvents"
  WHERE "Status" IN ('Open', 'Acknowledged')
    AND COALESCE("DedupeKey", '') <> ''
)
UPDATE "AI_DeviationEvents" d
SET "Status" = 'Suppressed',
    "ClosedAtUtc" = COALESCE(d."ClosedAtUtc", now()),
    "UpdatedAtUtc" = now(),
    "DetectionReason" = LEFT(COALESCE(NULLIF(d."DetectionReason", ''), 'duplicate active deviation') || ' | Suppressed by active-dedupe canonical row during migration 20260517_000015.', 300),
    "DecisionPolicyStatus" = COALESCE(NULLIF(d."DecisionPolicyStatus", ''), 'advisory_only')
FROM ranked r
WHERE d."Id" = r."Id" AND r.rn > 1;

DROP INDEX IF EXISTS "UX_AI_DeviationEvents_Active_DedupeKey";
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_DeviationEvents_Active_DedupeKey"
  ON "AI_DeviationEvents" ("DedupeKey")
  WHERE "Status" IN ('Open', 'Acknowledged') AND COALESCE("DedupeKey", '') <> '';

-- Product tolerance database guard. Fail loudly if historical duplicate masterdata exists; do not delete audit-relevant rows.
DO $$
DECLARE duplicate_count integer;
BEGIN
  SELECT COUNT(*) INTO duplicate_count
  FROM (
    SELECT "ProductId", "Point"
    FROM "ProductTolerances"
    GROUP BY "ProductId", "Point"
    HAVING COUNT(*) > 1
  ) d;

  IF duplicate_count > 0 THEN
    RAISE EXCEPTION 'Cannot create UX_ProductTolerances_Product_Point: % duplicate product/point tolerance group(s) exist. Resolve/merge masterdata without deleting audit history, then rerun migration.', duplicate_count;
  END IF;
END $$;

DROP INDEX IF EXISTS "IX_ProductTolerances_Product_Point";
CREATE UNIQUE INDEX IF NOT EXISTS "UX_ProductTolerances_Product_Point"
  ON "ProductTolerances" ("ProductId", "Point");

-- DB-level guardrails for new/updated rows. Existing historical rows are not destroyed; NOT VALID avoids blocking
-- migration on legacy data while still protecting future masterdata/live inputs.
DO $$
BEGIN
  IF to_regclass('"ProductProcessLimits"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_MasterdataRangeOrder') THEN
    ALTER TABLE "ProductProcessLimits" ADD CONSTRAINT "CK_ProductProcessLimits_MasterdataRangeOrder" CHECK (
      ("ProoferTemperatureMinC" IS NULL OR "ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureMinC" <= "ProoferTemperatureTargetC") AND
      ("ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureMaxC" IS NULL OR "ProoferTemperatureTargetC" <= "ProoferTemperatureMaxC") AND
      ("ProoferTimeMinMinutes" IS NULL OR "ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeMinMinutes" <= "ProoferTimeTargetMinutes") AND
      ("ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeMaxMinutes" IS NULL OR "ProoferTimeTargetMinutes" <= "ProoferTimeMaxMinutes") AND
      ("LineSpeedMinMps" IS NULL OR "LineSpeedTargetMps" IS NULL OR "LineSpeedMinMps" <= "LineSpeedTargetMps") AND
      ("LineSpeedTargetMps" IS NULL OR "LineSpeedMaxMps" IS NULL OR "LineSpeedTargetMps" <= "LineSpeedMaxMps") AND
      ("ProductsPerHourMin" IS NULL OR "ProductsPerHourTarget" IS NULL OR "ProductsPerHourMin" <= "ProductsPerHourTarget") AND
      ("ProductsPerHourTarget" IS NULL OR "ProductsPerHourMax" IS NULL OR "ProductsPerHourTarget" <= "ProductsPerHourMax") AND
      ("PackProductsPerBoxMin" IS NULL OR "PackProductsPerBoxTarget" IS NULL OR "PackProductsPerBoxMin" <= "PackProductsPerBoxTarget") AND
      ("PackProductsPerBoxTarget" IS NULL OR "PackProductsPerBoxMax" IS NULL OR "PackProductsPerBoxTarget" <= "PackProductsPerBoxMax") AND
      ("PackAverageWeightMinG" IS NULL OR "PackAverageWeightTargetG" IS NULL OR "PackAverageWeightMinG" <= "PackAverageWeightTargetG") AND
      ("PackAverageWeightTargetG" IS NULL OR "PackAverageWeightMaxG" IS NULL OR "PackAverageWeightTargetG" <= "PackAverageWeightMaxG")
    ) NOT VALID;
  END IF;

  IF to_regclass('"ProductProcessLimits"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_MasterdataHardBounds') THEN
    ALTER TABLE "ProductProcessLimits" ADD CONSTRAINT "CK_ProductProcessLimits_MasterdataHardBounds" CHECK (
      ("ProoferTemperatureMinC" IS NULL OR "ProoferTemperatureMinC" BETWEEN 0 AND 80) AND ("ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureTargetC" BETWEEN 0 AND 80) AND ("ProoferTemperatureMaxC" IS NULL OR "ProoferTemperatureMaxC" BETWEEN 0 AND 80) AND
      ("ProoferTimeMinMinutes" IS NULL OR "ProoferTimeMinMinutes" BETWEEN 1 AND 720) AND ("ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeTargetMinutes" BETWEEN 1 AND 720) AND ("ProoferTimeMaxMinutes" IS NULL OR "ProoferTimeMaxMinutes" BETWEEN 1 AND 720) AND
      ("LineSpeedMinMps" IS NULL OR "LineSpeedMinMps" BETWEEN 0.01 AND 5) AND ("LineSpeedTargetMps" IS NULL OR "LineSpeedTargetMps" BETWEEN 0.01 AND 5) AND ("LineSpeedMaxMps" IS NULL OR "LineSpeedMaxMps" BETWEEN 0.01 AND 5) AND
      ("ProductsPerHourMin" IS NULL OR "ProductsPerHourMin" BETWEEN 1 AND 200000) AND ("ProductsPerHourTarget" IS NULL OR "ProductsPerHourTarget" BETWEEN 1 AND 200000) AND ("ProductsPerHourMax" IS NULL OR "ProductsPerHourMax" BETWEEN 1 AND 200000) AND
      ("OvenZone1TemperatureMinC" IS NULL OR "OvenZone1TemperatureMinC" BETWEEN 50 AND 400) AND ("OvenZone1TemperatureTargetC" IS NULL OR "OvenZone1TemperatureTargetC" BETWEEN 50 AND 400) AND ("OvenZone1TemperatureMaxC" IS NULL OR "OvenZone1TemperatureMaxC" BETWEEN 50 AND 400) AND
      ("OvenZone2TemperatureMinC" IS NULL OR "OvenZone2TemperatureMinC" BETWEEN 50 AND 400) AND ("OvenZone2TemperatureTargetC" IS NULL OR "OvenZone2TemperatureTargetC" BETWEEN 50 AND 400) AND ("OvenZone2TemperatureMaxC" IS NULL OR "OvenZone2TemperatureMaxC" BETWEEN 50 AND 400) AND
      ("OvenZone3TemperatureMinC" IS NULL OR "OvenZone3TemperatureMinC" BETWEEN 50 AND 400) AND ("OvenZone3TemperatureTargetC" IS NULL OR "OvenZone3TemperatureTargetC" BETWEEN 50 AND 400) AND ("OvenZone3TemperatureMaxC" IS NULL OR "OvenZone3TemperatureMaxC" BETWEEN 50 AND 400) AND
      ("OvenZone4TemperatureMinC" IS NULL OR "OvenZone4TemperatureMinC" BETWEEN 50 AND 400) AND ("OvenZone4TemperatureTargetC" IS NULL OR "OvenZone4TemperatureTargetC" BETWEEN 50 AND 400) AND ("OvenZone4TemperatureMaxC" IS NULL OR "OvenZone4TemperatureMaxC" BETWEEN 50 AND 400) AND
      ("CoolerTemperatureMinC" IS NULL OR "CoolerTemperatureMinC" BETWEEN -10 AND 25) AND ("CoolerTemperatureTargetC" IS NULL OR "CoolerTemperatureTargetC" BETWEEN -10 AND 25) AND ("CoolerTemperatureMaxC" IS NULL OR "CoolerTemperatureMaxC" BETWEEN -10 AND 25) AND
      ("FreezerTemperatureMinC" IS NULL OR "FreezerTemperatureMinC" BETWEEN -50 AND 0) AND ("FreezerTemperatureTargetC" IS NULL OR "FreezerTemperatureTargetC" BETWEEN -50 AND 0) AND ("FreezerTemperatureMaxC" IS NULL OR "FreezerTemperatureMaxC" BETWEEN -50 AND 0) AND
      ("PackProductsPerBoxMin" IS NULL OR "PackProductsPerBoxMin" BETWEEN 1 AND 1000) AND ("PackProductsPerBoxTarget" IS NULL OR "PackProductsPerBoxTarget" BETWEEN 1 AND 1000) AND ("PackProductsPerBoxMax" IS NULL OR "PackProductsPerBoxMax" BETWEEN 1 AND 1000) AND
      ("PackAverageWeightMinG" IS NULL OR "PackAverageWeightMinG" BETWEEN 1 AND 100000) AND ("PackAverageWeightTargetG" IS NULL OR "PackAverageWeightTargetG" BETWEEN 1 AND 100000) AND ("PackAverageWeightMaxG" IS NULL OR "PackAverageWeightMaxG" BETWEEN 1 AND 100000)
    ) NOT VALID;
  END IF;

  IF to_regclass('"ProductTolerances"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductTolerances_MasterdataHardBounds') THEN
    ALTER TABLE "ProductTolerances" ADD CONSTRAINT "CK_ProductTolerances_MasterdataHardBounds" CHECK (
      ("WidthMinMm" IS NULL OR "WidthMinMm" BETWEEN 1 AND 1000) AND ("WidthMaxMm" IS NULL OR "WidthMaxMm" BETWEEN 1 AND 1000) AND ("WidthMinMm" IS NULL OR "WidthMaxMm" IS NULL OR "WidthMinMm" <= "WidthMaxMm") AND
      ("LengthMinMm" IS NULL OR "LengthMinMm" BETWEEN 1 AND 2000) AND ("LengthMaxMm" IS NULL OR "LengthMaxMm" BETWEEN 1 AND 2000) AND ("LengthMinMm" IS NULL OR "LengthMaxMm" IS NULL OR "LengthMinMm" <= "LengthMaxMm") AND
      ("HeightMinMm" IS NULL OR "HeightMinMm" BETWEEN 1 AND 500) AND ("HeightMaxMm" IS NULL OR "HeightMaxMm" BETWEEN 1 AND 500) AND ("HeightMinMm" IS NULL OR "HeightMaxMm" IS NULL OR "HeightMinMm" <= "HeightMaxMm") AND
      ("VolumeMinMm3" IS NULL OR "VolumeMinMm3" BETWEEN 1 AND 2000000000) AND ("VolumeMaxMm3" IS NULL OR "VolumeMaxMm3" BETWEEN 1 AND 2000000000) AND ("VolumeMinMm3" IS NULL OR "VolumeMaxMm3" IS NULL OR "VolumeMinMm3" <= "VolumeMaxMm3") AND
      ("WeightMinG" IS NULL OR "WeightMinG" BETWEEN 1 AND 5000) AND ("WeightMaxG" IS NULL OR "WeightMaxG" BETWEEN 1 AND 5000) AND ("WeightMinG" IS NULL OR "WeightMaxG" IS NULL OR "WeightMinG" <= "WeightMaxG")
    ) NOT VALID;
  END IF;

  IF to_regclass('"ProductRecipes"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductRecipes_ProductsPerBatch_Plausible') THEN
    ALTER TABLE "ProductRecipes" ADD CONSTRAINT "CK_ProductRecipes_ProductsPerBatch_Plausible" CHECK ("ProductsPerBatch" IS NULL OR ("ProductsPerBatch" >= 1 AND "ProductsPerBatch" <= 1000000)) NOT VALID;
  END IF;

  IF to_regclass('"LineTelemetryEvents"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_LineTelemetryEvents_PhysicalHardBounds') THEN
    ALTER TABLE "LineTelemetryEvents" ADD CONSTRAINT "CK_LineTelemetryEvents_PhysicalHardBounds" CHECK (
      ("ProoferTemperatureC" IS NULL OR "ProoferTemperatureC" BETWEEN 0 AND 80) AND
      ("ProoferTimeMinutes" IS NULL OR "ProoferTimeMinutes" BETWEEN 1 AND 720) AND
      ("LineSpeedMps" IS NULL OR "LineSpeedMps" BETWEEN 0.01 AND 5) AND
      ("ProductsPerHour" IS NULL OR "ProductsPerHour" BETWEEN 1 AND 200000) AND
      ("OvenZone1TemperatureC" IS NULL OR "OvenZone1TemperatureC" BETWEEN 50 AND 400) AND
      ("OvenZone2TemperatureC" IS NULL OR "OvenZone2TemperatureC" BETWEEN 50 AND 400) AND
      ("OvenZone3TemperatureC" IS NULL OR "OvenZone3TemperatureC" BETWEEN 50 AND 400) AND
      ("OvenZone4TemperatureC" IS NULL OR "OvenZone4TemperatureC" BETWEEN 50 AND 400) AND
      ("CoolerTemperatureC" IS NULL OR "CoolerTemperatureC" BETWEEN -10 AND 25) AND
      ("FreezerTemperatureC" IS NULL OR "FreezerTemperatureC" BETWEEN -50 AND 0) AND
      ("AmbientTemperatureC" IS NULL OR "AmbientTemperatureC" BETWEEN -10 AND 60) AND
      ("AmbientHumidityPct" IS NULL OR "AmbientHumidityPct" BETWEEN 0 AND 100)
    ) NOT VALID;
  END IF;

  IF to_regclass('"PackagingLoadEvents"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_PackagingLoadEvents_PhysicalHardBounds') THEN
    ALTER TABLE "PackagingLoadEvents" ADD CONSTRAINT "CK_PackagingLoadEvents_PhysicalHardBounds" CHECK ("ProductsInBox" BETWEEN 1 AND 1000 AND "TargetProductsInBox" BETWEEN 1 AND 1000) NOT VALID;
  END IF;

  IF to_regclass('"PackagingWeightEvents"') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_PackagingWeightEvents_PhysicalHardBounds') THEN
    ALTER TABLE "PackagingWeightEvents" ADD CONSTRAINT "CK_PackagingWeightEvents_PhysicalHardBounds" CHECK ("WeightG" > 0 AND "WeightG" <= 100000) NOT VALID;
  END IF;
END $$;

-- Database hard guards for masterdata and live ingestion. NOT VALID preserves existing audit history,
-- while new/updated rows must stay inside physical plausibility and min/target/max ordering rules.
DO $$
BEGIN
  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_MasterdataRangeOrder') THEN
    ALTER TABLE "ProductProcessLimits"
      ADD CONSTRAINT "CK_ProductProcessLimits_MasterdataRangeOrder" CHECK (
        ("ProoferTemperatureMinC" IS NULL OR "ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureMinC" <= "ProoferTemperatureTargetC") AND
        ("ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureMaxC" IS NULL OR "ProoferTemperatureTargetC" <= "ProoferTemperatureMaxC") AND
        ("ProoferTimeMinMinutes" IS NULL OR "ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeMinMinutes" <= "ProoferTimeTargetMinutes") AND
        ("ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeMaxMinutes" IS NULL OR "ProoferTimeTargetMinutes" <= "ProoferTimeMaxMinutes") AND
        ("LineSpeedMinMps" IS NULL OR "LineSpeedTargetMps" IS NULL OR "LineSpeedMinMps" <= "LineSpeedTargetMps") AND
        ("LineSpeedTargetMps" IS NULL OR "LineSpeedMaxMps" IS NULL OR "LineSpeedTargetMps" <= "LineSpeedMaxMps") AND
        ("ProductsPerHourMin" IS NULL OR "ProductsPerHourTarget" IS NULL OR "ProductsPerHourMin" <= "ProductsPerHourTarget") AND
        ("ProductsPerHourTarget" IS NULL OR "ProductsPerHourMax" IS NULL OR "ProductsPerHourTarget" <= "ProductsPerHourMax") AND
        ("OvenZone1TemperatureMinC" IS NULL OR "OvenZone1TemperatureTargetC" IS NULL OR "OvenZone1TemperatureMinC" <= "OvenZone1TemperatureTargetC") AND
        ("OvenZone1TemperatureTargetC" IS NULL OR "OvenZone1TemperatureMaxC" IS NULL OR "OvenZone1TemperatureTargetC" <= "OvenZone1TemperatureMaxC") AND
        ("OvenZone2TemperatureMinC" IS NULL OR "OvenZone2TemperatureTargetC" IS NULL OR "OvenZone2TemperatureMinC" <= "OvenZone2TemperatureTargetC") AND
        ("OvenZone2TemperatureTargetC" IS NULL OR "OvenZone2TemperatureMaxC" IS NULL OR "OvenZone2TemperatureTargetC" <= "OvenZone2TemperatureMaxC") AND
        ("OvenZone3TemperatureMinC" IS NULL OR "OvenZone3TemperatureTargetC" IS NULL OR "OvenZone3TemperatureMinC" <= "OvenZone3TemperatureTargetC") AND
        ("OvenZone3TemperatureTargetC" IS NULL OR "OvenZone3TemperatureMaxC" IS NULL OR "OvenZone3TemperatureTargetC" <= "OvenZone3TemperatureMaxC") AND
        ("OvenZone4TemperatureMinC" IS NULL OR "OvenZone4TemperatureTargetC" IS NULL OR "OvenZone4TemperatureMinC" <= "OvenZone4TemperatureTargetC") AND
        ("OvenZone4TemperatureTargetC" IS NULL OR "OvenZone4TemperatureMaxC" IS NULL OR "OvenZone4TemperatureTargetC" <= "OvenZone4TemperatureMaxC") AND
        ("CoolerTemperatureMinC" IS NULL OR "CoolerTemperatureTargetC" IS NULL OR "CoolerTemperatureMinC" <= "CoolerTemperatureTargetC") AND
        ("CoolerTemperatureTargetC" IS NULL OR "CoolerTemperatureMaxC" IS NULL OR "CoolerTemperatureTargetC" <= "CoolerTemperatureMaxC") AND
        ("FreezerTemperatureMinC" IS NULL OR "FreezerTemperatureTargetC" IS NULL OR "FreezerTemperatureMinC" <= "FreezerTemperatureTargetC") AND
        ("FreezerTemperatureTargetC" IS NULL OR "FreezerTemperatureMaxC" IS NULL OR "FreezerTemperatureTargetC" <= "FreezerTemperatureMaxC") AND
        ("PackProductsPerBoxMin" IS NULL OR "PackProductsPerBoxTarget" IS NULL OR "PackProductsPerBoxMin" <= "PackProductsPerBoxTarget") AND
        ("PackProductsPerBoxTarget" IS NULL OR "PackProductsPerBoxMax" IS NULL OR "PackProductsPerBoxTarget" <= "PackProductsPerBoxMax") AND
        ("PackAverageWeightMinG" IS NULL OR "PackAverageWeightTargetG" IS NULL OR "PackAverageWeightMinG" <= "PackAverageWeightTargetG") AND
        ("PackAverageWeightTargetG" IS NULL OR "PackAverageWeightMaxG" IS NULL OR "PackAverageWeightTargetG" <= "PackAverageWeightMaxG")
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_MasterdataHardBounds') THEN
    ALTER TABLE "ProductProcessLimits"
      ADD CONSTRAINT "CK_ProductProcessLimits_MasterdataHardBounds" CHECK (
        ("ProoferTemperatureMinC" IS NULL OR "ProoferTemperatureMinC" BETWEEN 0 AND 80) AND
        ("ProoferTemperatureTargetC" IS NULL OR "ProoferTemperatureTargetC" BETWEEN 0 AND 80) AND
        ("ProoferTemperatureMaxC" IS NULL OR "ProoferTemperatureMaxC" BETWEEN 0 AND 80) AND
        ("ProoferTimeMinMinutes" IS NULL OR "ProoferTimeMinMinutes" BETWEEN 1 AND 720) AND
        ("ProoferTimeTargetMinutes" IS NULL OR "ProoferTimeTargetMinutes" BETWEEN 1 AND 720) AND
        ("ProoferTimeMaxMinutes" IS NULL OR "ProoferTimeMaxMinutes" BETWEEN 1 AND 720) AND
        ("LineSpeedMinMps" IS NULL OR "LineSpeedMinMps" BETWEEN 0.01 AND 5) AND
        ("LineSpeedTargetMps" IS NULL OR "LineSpeedTargetMps" BETWEEN 0.01 AND 5) AND
        ("LineSpeedMaxMps" IS NULL OR "LineSpeedMaxMps" BETWEEN 0.01 AND 5) AND
        ("ProductsPerHourMin" IS NULL OR "ProductsPerHourMin" BETWEEN 1 AND 200000) AND
        ("ProductsPerHourTarget" IS NULL OR "ProductsPerHourTarget" BETWEEN 1 AND 200000) AND
        ("ProductsPerHourMax" IS NULL OR "ProductsPerHourMax" BETWEEN 1 AND 200000) AND
        ("OvenZone1TemperatureMinC" IS NULL OR "OvenZone1TemperatureMinC" BETWEEN 50 AND 400) AND
        ("OvenZone1TemperatureTargetC" IS NULL OR "OvenZone1TemperatureTargetC" BETWEEN 50 AND 400) AND
        ("OvenZone1TemperatureMaxC" IS NULL OR "OvenZone1TemperatureMaxC" BETWEEN 50 AND 400) AND
        ("OvenZone2TemperatureMinC" IS NULL OR "OvenZone2TemperatureMinC" BETWEEN 50 AND 400) AND
        ("OvenZone2TemperatureTargetC" IS NULL OR "OvenZone2TemperatureTargetC" BETWEEN 50 AND 400) AND
        ("OvenZone2TemperatureMaxC" IS NULL OR "OvenZone2TemperatureMaxC" BETWEEN 50 AND 400) AND
        ("OvenZone3TemperatureMinC" IS NULL OR "OvenZone3TemperatureMinC" BETWEEN 50 AND 400) AND
        ("OvenZone3TemperatureTargetC" IS NULL OR "OvenZone3TemperatureTargetC" BETWEEN 50 AND 400) AND
        ("OvenZone3TemperatureMaxC" IS NULL OR "OvenZone3TemperatureMaxC" BETWEEN 50 AND 400) AND
        ("OvenZone4TemperatureMinC" IS NULL OR "OvenZone4TemperatureMinC" BETWEEN 50 AND 400) AND
        ("OvenZone4TemperatureTargetC" IS NULL OR "OvenZone4TemperatureTargetC" BETWEEN 50 AND 400) AND
        ("OvenZone4TemperatureMaxC" IS NULL OR "OvenZone4TemperatureMaxC" BETWEEN 50 AND 400) AND
        ("CoolerTemperatureMinC" IS NULL OR "CoolerTemperatureMinC" BETWEEN -10 AND 25) AND
        ("CoolerTemperatureTargetC" IS NULL OR "CoolerTemperatureTargetC" BETWEEN -10 AND 25) AND
        ("CoolerTemperatureMaxC" IS NULL OR "CoolerTemperatureMaxC" BETWEEN -10 AND 25) AND
        ("FreezerTemperatureMinC" IS NULL OR "FreezerTemperatureMinC" BETWEEN -50 AND 0) AND
        ("FreezerTemperatureTargetC" IS NULL OR "FreezerTemperatureTargetC" BETWEEN -50 AND 0) AND
        ("FreezerTemperatureMaxC" IS NULL OR "FreezerTemperatureMaxC" BETWEEN -50 AND 0) AND
        ("PackProductsPerBoxMin" IS NULL OR ("PackProductsPerBoxMin" BETWEEN 1 AND 1000 AND "PackProductsPerBoxMin" = trunc("PackProductsPerBoxMin"))) AND
        ("PackProductsPerBoxTarget" IS NULL OR ("PackProductsPerBoxTarget" BETWEEN 1 AND 1000 AND "PackProductsPerBoxTarget" = trunc("PackProductsPerBoxTarget"))) AND
        ("PackProductsPerBoxMax" IS NULL OR ("PackProductsPerBoxMax" BETWEEN 1 AND 1000 AND "PackProductsPerBoxMax" = trunc("PackProductsPerBoxMax"))) AND
        ("PackAverageWeightMinG" IS NULL OR "PackAverageWeightMinG" BETWEEN 1 AND 100000) AND
        ("PackAverageWeightTargetG" IS NULL OR "PackAverageWeightTargetG" BETWEEN 1 AND 100000) AND
        ("PackAverageWeightMaxG" IS NULL OR "PackAverageWeightMaxG" BETWEEN 1 AND 100000) AND
        ("VisTtlOverrideSeconds" IS NULL OR "VisTtlOverrideSeconds" BETWEEN 15 AND 3600)
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductTolerances_MasterdataHardBounds') THEN
    ALTER TABLE "ProductTolerances"
      ADD CONSTRAINT "CK_ProductTolerances_MasterdataHardBounds" CHECK (
        ("WidthMinMm" IS NULL OR "WidthMinMm" BETWEEN 1 AND 1000) AND
        ("WidthMaxMm" IS NULL OR "WidthMaxMm" BETWEEN 1 AND 1000) AND
        ("LengthMinMm" IS NULL OR "LengthMinMm" BETWEEN 1 AND 2000) AND
        ("LengthMaxMm" IS NULL OR "LengthMaxMm" BETWEEN 1 AND 2000) AND
        ("HeightMinMm" IS NULL OR "HeightMinMm" BETWEEN 1 AND 500) AND
        ("HeightMaxMm" IS NULL OR "HeightMaxMm" BETWEEN 1 AND 500) AND
        ("VolumeMinMm3" IS NULL OR "VolumeMinMm3" BETWEEN 1 AND 2000000000) AND
        ("VolumeMaxMm3" IS NULL OR "VolumeMaxMm3" BETWEEN 1 AND 2000000000) AND
        ("WeightMinG" IS NULL OR "WeightMinG" BETWEEN 1 AND 5000) AND
        ("WeightMaxG" IS NULL OR "WeightMaxG" BETWEEN 1 AND 5000) AND
        ("WidthMinMm" IS NULL OR "WidthMaxMm" IS NULL OR "WidthMinMm" <= "WidthMaxMm") AND
        ("LengthMinMm" IS NULL OR "LengthMaxMm" IS NULL OR "LengthMinMm" <= "LengthMaxMm") AND
        ("HeightMinMm" IS NULL OR "HeightMaxMm" IS NULL OR "HeightMinMm" <= "HeightMaxMm") AND
        ("VolumeMinMm3" IS NULL OR "VolumeMaxMm3" IS NULL OR "VolumeMinMm3" <= "VolumeMaxMm3") AND
        ("WeightMinG" IS NULL OR "WeightMaxG" IS NULL OR "WeightMinG" <= "WeightMaxG")
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductRecipes_ProductsPerBatch_Plausible') THEN
    ALTER TABLE "ProductRecipes"
      ADD CONSTRAINT "CK_ProductRecipes_ProductsPerBatch_Plausible" CHECK (
        "ProductsPerBatch" IS NULL OR "ProductsPerBatch" BETWEEN 1 AND 1000000
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_LineTelemetryEvents_PhysicalHardBounds') THEN
    ALTER TABLE "LineTelemetryEvents"
      ADD CONSTRAINT "CK_LineTelemetryEvents_PhysicalHardBounds" CHECK (
        ("ProoferTemperatureC" IS NULL OR "ProoferTemperatureC" BETWEEN 0 AND 80) AND
        ("ProoferTimeMinutes" IS NULL OR "ProoferTimeMinutes" BETWEEN 1 AND 720) AND
        ("LineSpeedMps" IS NULL OR "LineSpeedMps" BETWEEN 0.01 AND 5) AND
        ("ProductsPerHour" IS NULL OR "ProductsPerHour" BETWEEN 1 AND 200000) AND
        ("OvenZone1TemperatureC" IS NULL OR "OvenZone1TemperatureC" BETWEEN 50 AND 400) AND
        ("OvenZone2TemperatureC" IS NULL OR "OvenZone2TemperatureC" BETWEEN 50 AND 400) AND
        ("OvenZone3TemperatureC" IS NULL OR "OvenZone3TemperatureC" BETWEEN 50 AND 400) AND
        ("OvenZone4TemperatureC" IS NULL OR "OvenZone4TemperatureC" BETWEEN 50 AND 400) AND
        ("CoolerTemperatureC" IS NULL OR "CoolerTemperatureC" BETWEEN -10 AND 25) AND
        ("FreezerTemperatureC" IS NULL OR "FreezerTemperatureC" BETWEEN -50 AND 0) AND
        ("AmbientTemperatureC" IS NULL OR "AmbientTemperatureC" BETWEEN -10 AND 60) AND
        ("AmbientHumidityPct" IS NULL OR "AmbientHumidityPct" BETWEEN 0 AND 100)
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_PackagingLoadEvents_PhysicalHardBounds') THEN
    ALTER TABLE "PackagingLoadEvents"
      ADD CONSTRAINT "CK_PackagingLoadEvents_PhysicalHardBounds" CHECK (
        "ProductsInBox" BETWEEN 1 AND 1000 AND "TargetProductsInBox" BETWEEN 1 AND 1000
      ) NOT VALID;
  END IF;

  IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_PackagingWeightEvents_PhysicalHardBounds') THEN
    ALTER TABLE "PackagingWeightEvents"
      ADD CONSTRAINT "CK_PackagingWeightEvents_PhysicalHardBounds" CHECK (
        "WeightG" > 0 AND "WeightG" <= 100000
      ) NOT VALID;
  END IF;
END $$;

-- Operator/BI-ready summary views. These views are read-only and do not change AI behavior.
CREATE OR REPLACE VIEW "BI_AI_NoAdviceReasons" AS
SELECT
  r."Id" AS "RecommendationId",
  r."RunId",
  r."ProductId",
  r."RecommendationCreatedAtUtc",
  r."ReliabilityStatus",
  r."RequiresMoreEvidence",
  r."HumanReviewRequired",
  r."BlocksActionableRecommendation",
  r."BenchmarkGateStatus",
  r."DataQualityStatus",
  r."DecisionPolicyStatus",
  r."PracticalAdviceReason" AS "NoAdviceReason",
  r."ActionType",
  r."Status"
FROM "AI_Recommendations" r
WHERE r."RequiresMoreEvidence" = true
   OR r."BlocksActionableRecommendation" = true
   OR r."PracticalAdviceAvailable" = false;

CREATE OR REPLACE VIEW "BI_AI_RecommendationOutcomes" AS
SELECT
  r."Id" AS "RecommendationId",
  r."RunId",
  r."ProductId",
  r."RecommendationCreatedAtUtc",
  r."Status",
  r."ReliabilityStatus",
  r."RequiresMoreEvidence",
  r."BenchmarkGateStatus",
  r."DataQualityStatus",
  r."DecisionPolicyStatus",
  r."ActionType",
  r."SuggestedParameter",
  f."FeedbackType",
  f."FeedbackOutcome",
  f."Accepted",
  f."ActionImplemented",
  f."OutcomeSuccess",
  f."RejectedReason",
  o."MetricCode" AS "OutcomeMetricCode",
  o."MetricBefore",
  o."MetricAfter",
  o."Delta",
  o."Successful" AS "OutcomeSuccessful",
  CASE
    WHEN r."Status" = 'Rejected' THEN true
    WHEN COALESCE(f."Accepted", true) = false THEN true
    WHEN COALESCE(f."FeedbackOutcome", '') ILIKE '%reject%' THEN true
    WHEN COALESCE(f."FeedbackType", '') ILIKE '%false positive%' THEN true
    ELSE false
  END AS "RejectedOrFalsePositive"
FROM "AI_Recommendations" r
LEFT JOIN "AI_RecommendationFeedback" f ON f."RecommendationId" = r."Id"
LEFT JOIN "AI_RecommendationOutcomes" o ON o."RecommendationId" = r."Id";

CREATE OR REPLACE VIEW "BI_AI_CohortLossSummary" AS
SELECT
  c."Id" AS "CohortFlowWindowId",
  c."RunId",
  c."ProductId",
  c."BucketStartUtc",
  c."BucketEndUtc",
  c."P1Count",
  c."P2Count",
  c."VisTotalCount",
  c."P3Count",
  c."ManualSortLossEstimate",
  c."ManualSortLossPct",
  c."PackagingMatchedBoxCount",
  c."PackagingMatchedProductCount",
  c."GiveawayKg",
  c."GiveawayValue",
  c."UnderweightBoxCount",
  c."UnderweightRiskPct",
  c."UnderweightFullBoxLossKg",
  c."UnderweightFullBoxLossValue",
  c."PackagingRejectValue",
  c."KnownPackagingLossValue",
  c."PackagingLossValueCompleteness",
  COALESCE(w."DiscardedDoughBatchCount", 0) AS "DiscardedDoughBatchCount",
  COALESCE(w."DiscardedDoughVirtualProductLoss", 0) AS "DiscardedDoughVirtualProductLoss",
  COALESCE(w."DiscardedDoughValueLoss", 0) AS "DiscardedDoughValueLoss",
  c."DataQualityStatus",
  c."DecisionPolicyStatus",
  c."DominantProblemCode",
  c."DominantProblemSummary",
  c."DominantPriority",
  c."NoAdviceReasonCode"
FROM "AI_CohortFlowWindows" c
LEFT JOIN (
  SELECT "RunId",
         COUNT(*) AS "DiscardedDoughBatchCount",
         SUM(COALESCE("EquivalentUnits", 0)) AS "DiscardedDoughVirtualProductLoss",
         SUM(COALESCE("ValueLoss", 0)) AS "DiscardedDoughValueLoss"
  FROM "BatchWasteEvents"
  WHERE "WasteType" IN ('DISCARDED_DOUGH_BATCH', 'BATCH_DISCARDED', 'MIX_SCRAP')
  GROUP BY "RunId"
) w ON w."RunId" = c."RunId";

CREATE OR REPLACE VIEW "BI_AI_DataQualityIssues" AS
SELECT
  q."Id" AS "IssueId",
  q."RunId",
  q."ProductId",
  q."LiveWindowFeatureId",
  q."IssueCode",
  q."IssueTitle",
  q."Severity",
  q."Status",
  q."DataSource",
  q."MetricCode",
  q."ObservedAtUtc",
  q."ResolvedAtUtc",
  q."EvidenceJson"
FROM "AI_DataQualityIssues" q;

CREATE OR REPLACE VIEW "BI_AI_ProcessTelemetryOutOfRange" AS
SELECT
  t."Id" AS "TelemetryEventId",
  t."RunId",
  r."ProductId",
  t."TsUtc",
  m."Stage",
  m."MetricCode",
  m."ActualValue" AS "Value",
  m."MinValue",
  m."TargetValue",
  m."MaxValue",
  CASE
    WHEN m."MinValue" IS NULL OR m."MaxValue" IS NULL THEN 'missing_process_limits'
    WHEN m."ActualValue" < m."MinValue" THEN 'below_process_min'
    WHEN m."ActualValue" > m."MaxValue" THEN 'above_process_max'
    ELSE 'within_process_limits'
  END AS "Status",
  t."SourceDeviceId"
FROM "LineTelemetryEvents" t
JOIN "Runs" r ON r."Id" = t."RunId"
LEFT JOIN "ProductProcessLimits" l ON l."ProductId" = r."ProductId"
CROSS JOIN LATERAL (VALUES
  ('P1_TO_P2_PROOFER', 'PROOFER_TEMPERATURE', t."ProoferTemperatureC", l."ProoferTemperatureMinC", l."ProoferTemperatureTargetC", l."ProoferTemperatureMaxC"),
  ('P1_TO_P2_PROOFER', 'PROOFER_TIME', t."ProoferTimeMinutes", l."ProoferTimeMinMinutes", l."ProoferTimeTargetMinutes", l."ProoferTimeMaxMinutes"),
  ('P2_TO_VIS_OVEN', 'OVEN_ZONE_1_TEMP', t."OvenZone1TemperatureC", l."OvenZone1TemperatureMinC", l."OvenZone1TemperatureTargetC", l."OvenZone1TemperatureMaxC"),
  ('P2_TO_VIS_OVEN', 'OVEN_ZONE_2_TEMP', t."OvenZone2TemperatureC", l."OvenZone2TemperatureMinC", l."OvenZone2TemperatureTargetC", l."OvenZone2TemperatureMaxC"),
  ('P2_TO_VIS_OVEN', 'OVEN_ZONE_3_TEMP', t."OvenZone3TemperatureC", l."OvenZone3TemperatureMinC", l."OvenZone3TemperatureTargetC", l."OvenZone3TemperatureMaxC"),
  ('P2_TO_VIS_OVEN', 'OVEN_ZONE_4_TEMP', t."OvenZone4TemperatureC", l."OvenZone4TemperatureMinC", l."OvenZone4TemperatureTargetC", l."OvenZone4TemperatureMaxC"),
  ('VIS_TO_P3_COOLER_FREEZER', 'COOLER_TEMPERATURE', t."CoolerTemperatureC", l."CoolerTemperatureMinC", l."CoolerTemperatureTargetC", l."CoolerTemperatureMaxC"),
  ('VIS_TO_P3_COOLER_FREEZER', 'FREEZER_TEMPERATURE', t."FreezerTemperatureC", l."FreezerTemperatureMinC", l."FreezerTemperatureTargetC", l."FreezerTemperatureMaxC"),
  ('LINE_THROUGHPUT', 'LINE_SPEED', t."LineSpeedMps", l."LineSpeedMinMps", l."LineSpeedTargetMps", l."LineSpeedMaxMps"),
  ('LINE_THROUGHPUT', 'PRODUCTS_PER_HOUR', t."ProductsPerHour", l."ProductsPerHourMin", l."ProductsPerHourTarget", l."ProductsPerHourMax")
) AS m("Stage", "MetricCode", "ActualValue", "MinValue", "TargetValue", "MaxValue")
WHERE m."ActualValue" IS NOT NULL
  AND (
    m."MinValue" IS NULL OR m."MaxValue" IS NULL
    OR m."ActualValue" < m."MinValue"
    OR m."ActualValue" > m."MaxValue"
  );

CREATE OR REPLACE VIEW "BI_AI_DiscardedDoughVirtualProductLoss" AS
SELECT
  w."Id" AS "BatchWasteEventId",
  w."RunId",
  r."ProductId",
  w."BatchId",
  w."TsUtc",
  w."WasteType",
  w."AmountKg",
  w."EquivalentUnits" AS "VirtualLostProducts",
  pr."ProductsPerBatch",
  w."ValueLoss",
  w."ReasonCode",
  w."Comment"
FROM "BatchWasteEvents" w
JOIN "Runs" r ON r."Id" = w."RunId"
LEFT JOIN "ProductRecipes" pr ON pr."ProductId" = r."ProductId" AND pr."IsCurrent" = true
WHERE w."WasteType" IN ('DISCARDED_DOUGH_BATCH', 'BATCH_DISCARDED', 'MIX_SCRAP');

CREATE OR REPLACE VIEW "BI_AI_DominantRootCauses" AS
SELECT
  c."Id" AS "RootCauseCandidateId",
  d."RunId",
  d."ProductId",
  d."MetricCode",
  d."DetectedAtUtc",
  c."Category",
  c."CauseCode",
  c."CauseTitle",
  c."ContributionScore",
  c."ConfidenceScore",
  c."ReliabilityStatus",
  c."DataQualityStatus",
  c."DecisionPolicyStatus",
  c."CandidateBatchVersion",
  c."RootCauseScoringVersion"
FROM "AI_RootCauseCandidates" c
JOIN "AI_DeviationEvents" d ON d."Id" = c."DeviationEventId"
WHERE c."IsCurrent" = true
  AND c."IsSuperseded" = false
  AND c."Rank" = 1;

CREATE OR REPLACE VIEW "BI_AI_DominantPriorities" AS
SELECT
  c."RunId",
  c."ProductId",
  c."BucketEndUtc",
  c."DominantProblemCode",
  c."DominantProblemSummary",
  c."DominantPriority",
  c."ManualSortLossEstimate",
  c."ManualSortLossPct",
  c."GiveawayKg",
  c."UnderweightBoxCount",
  c."DataQualityStatus",
  c."DecisionPolicyStatus"
FROM "AI_CohortFlowWindows" c
WHERE c."DominantProblemCode" IS NOT NULL OR c."DominantPriority" IS NOT NULL;
