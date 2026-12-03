-- Rollback for historical learning engine migration.
-- Audit-preserving for existing production/packaging match history: this rollback only removes the new
-- historical-learning tables/views and the VIS-to-P3 distance column added by migration 000016.

DROP VIEW IF EXISTS "BI_AI_DominantRootCausePriority";
DROP VIEW IF EXISTS "BI_AI_NumericRecommendationOutcomes";
DROP VIEW IF EXISTS "BI_AI_ProcessTelemetryOutOfRangeByStage";
DROP VIEW IF EXISTS "BI_AI_HistoricalLearningCohortLossSummary";

DROP TABLE IF EXISTS "AI_RecommendationVerificationResults";
DROP TABLE IF EXISTS "AI_RecommendationSimulationResults";
DROP TABLE IF EXISTS "AI_NumericRecommendationCandidates";
DROP TABLE IF EXISTS "AI_HistoricalSensitivityModels";
DROP TABLE IF EXISTS "AI_ProcessStageFeatureVectors";
DROP TABLE IF EXISTS "AI_MinuteProcessFeatureVectors";
DROP TABLE IF EXISTS "AI_RowPositionFeatureVectors";
DROP TABLE IF EXISTS "AI_ProductP1P2Matches";
DROP TABLE IF EXISTS "AI_CohortFeatureVectors";

DO $$
BEGIN
  IF to_regclass('"ProductProcessLimits"') IS NOT NULL AND EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_VisToP3DistanceMeters') THEN
    ALTER TABLE "ProductProcessLimits" DROP CONSTRAINT "CK_ProductProcessLimits_VisToP3DistanceMeters";
  END IF;
END $$;

ALTER TABLE IF EXISTS "ProductProcessLimits"
  DROP COLUMN IF EXISTS "VisToP3DistanceMeters";
