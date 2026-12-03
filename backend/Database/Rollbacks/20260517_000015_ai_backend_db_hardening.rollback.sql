-- Rollback for 20260517_000015_ai_backend_db_hardening.
-- Audit-preserving: does not delete AI cohort packaging match history, recommendations, or workflow history.

DROP VIEW IF EXISTS "BI_AI_DominantRootCauses";
DROP VIEW IF EXISTS "BI_AI_DiscardedDoughVirtualProductLoss";
DROP VIEW IF EXISTS "BI_AI_DominantPriorities";
DROP VIEW IF EXISTS "BI_AI_ProcessTelemetryOutOfRange";
DROP VIEW IF EXISTS "BI_AI_DataQualityIssues";
DROP VIEW IF EXISTS "BI_AI_CohortLossSummary";
DROP VIEW IF EXISTS "BI_AI_RecommendationOutcomes";
DROP VIEW IF EXISTS "BI_AI_NoAdviceReasons";

ALTER TABLE IF EXISTS "PackagingWeightEvents" DROP CONSTRAINT IF EXISTS "CK_PackagingWeightEvents_PhysicalHardBounds";
ALTER TABLE IF EXISTS "PackagingLoadEvents" DROP CONSTRAINT IF EXISTS "CK_PackagingLoadEvents_PhysicalHardBounds";
ALTER TABLE IF EXISTS "LineTelemetryEvents" DROP CONSTRAINT IF EXISTS "CK_LineTelemetryEvents_PhysicalHardBounds";
ALTER TABLE IF EXISTS "ProductRecipes" DROP CONSTRAINT IF EXISTS "CK_ProductRecipes_ProductsPerBatch_Plausible";
ALTER TABLE IF EXISTS "ProductTolerances" DROP CONSTRAINT IF EXISTS "CK_ProductTolerances_MasterdataHardBounds";
ALTER TABLE IF EXISTS "ProductProcessLimits" DROP CONSTRAINT IF EXISTS "CK_ProductProcessLimits_MasterdataHardBounds";
ALTER TABLE IF EXISTS "ProductProcessLimits" DROP CONSTRAINT IF EXISTS "CK_ProductProcessLimits_MasterdataRangeOrder";

DROP INDEX IF EXISTS "UX_AI_DeviationEvents_Active_DedupeKey";
DROP INDEX IF EXISTS "UX_ProductTolerances_Product_Point";
CREATE INDEX IF NOT EXISTS "IX_ProductTolerances_Product_Point" ON "ProductTolerances" ("ProductId", "Point");
DROP INDEX IF EXISTS "IX_AI_FineTuneRecommendations_StatusQualityPolicy";
DROP INDEX IF EXISTS "IX_AI_CohortFlowWindows_StatusQualityPolicy";
DROP INDEX IF EXISTS "IX_AI_Recommendations_StatusQualityPolicy";
DROP INDEX IF EXISTS "IX_AI_Recommendations_StructuredReporting";
DROP INDEX IF EXISTS "IX_AI_RootCauseCandidates_StatusPolicy";
DROP INDEX IF EXISTS "IX_AI_RootCauseCandidates_BatchVersion";
DROP INDEX IF EXISTS "IX_AI_RootCauseCandidates_Batch_Current";
DROP INDEX IF EXISTS "IX_AI_DeviationEvents_StructuredReporting";
DROP INDEX IF EXISTS "IX_AI_RunFeatureSnapshots_Product_P3Quantity";
DROP INDEX IF EXISTS "IX_AI_RunFeatureSnapshots_Product_QuantityBasis";
DROP INDEX IF EXISTS "IX_AI_LiveWindowFeatures_Product_P3Width_Window";
DROP INDEX IF EXISTS "IX_AI_LiveWindowFeatures_Product_P2Width_Window";
DROP INDEX IF EXISTS "IX_AI_LiveWindowFeatures_Product_P1Width_Window";

ALTER TABLE IF EXISTS "AI_FineTuneRecommendations"
  DROP COLUMN IF EXISTS "RecommendationVersion",
  DROP COLUMN IF EXISTS "DataQualityStatus",
  DROP COLUMN IF EXISTS "DecisionPolicyStatus";

ALTER TABLE IF EXISTS "AI_CohortFlowWindows"
  DROP COLUMN IF EXISTS "NoAdviceReasonCode",
  DROP COLUMN IF EXISTS "DominantPriority",
  DROP COLUMN IF EXISTS "DecisionPolicyStatus",
  DROP COLUMN IF EXISTS "DataQualityStatus",
  DROP COLUMN IF EXISTS "BenchmarkGateStatus",
  DROP COLUMN IF EXISTS "BlocksActionableRecommendation",
  DROP COLUMN IF EXISTS "HumanReviewRequired",
  DROP COLUMN IF EXISTS "RequiresMoreEvidence",
  DROP COLUMN IF EXISTS "ReliabilityStatus";

ALTER TABLE IF EXISTS "AI_Recommendations"
  DROP COLUMN IF EXISTS "DecisionPolicyStatus",
  DROP COLUMN IF EXISTS "DataQualityStatus",
  DROP COLUMN IF EXISTS "RootCauseScoringVersion",
  DROP COLUMN IF EXISTS "RecommendationVersion",
  DROP COLUMN IF EXISTS "BenchmarkGateStatus",
  DROP COLUMN IF EXISTS "BlocksActionableRecommendation",
  DROP COLUMN IF EXISTS "HumanReviewRequired",
  DROP COLUMN IF EXISTS "RequiresMoreEvidence",
  DROP COLUMN IF EXISTS "ReliabilityStatus";

ALTER TABLE IF EXISTS "AI_RootCauseCandidates"
  DROP COLUMN IF EXISTS "DecisionPolicyStatus",
  DROP COLUMN IF EXISTS "DataQualityStatus",
  DROP COLUMN IF EXISTS "BenchmarkGateStatus",
  DROP COLUMN IF EXISTS "BlocksActionableRecommendation",
  DROP COLUMN IF EXISTS "HumanReviewRequired",
  DROP COLUMN IF EXISTS "ReliabilityStatus",
  DROP COLUMN IF EXISTS "RequiresExpertValidation",
  DROP COLUMN IF EXISTS "RequiresMoreEvidence",
  DROP COLUMN IF EXISTS "RootCauseScoringVersion",
  DROP COLUMN IF EXISTS "SupersededReason",
  DROP COLUMN IF EXISTS "SupersededAtUtc",
  DROP COLUMN IF EXISTS "IsSuperseded",
  DROP COLUMN IF EXISTS "IsCurrent",
  DROP COLUMN IF EXISTS "CandidateBatchVersion",
  DROP COLUMN IF EXISTS "CandidateBatchId";

ALTER TABLE IF EXISTS "AI_DeviationEvents"
  DROP COLUMN IF EXISTS "DecisionPolicyStatus",
  DROP COLUMN IF EXISTS "DataQualityStatus",
  DROP COLUMN IF EXISTS "BenchmarkGateStatus",
  DROP COLUMN IF EXISTS "BlocksActionableRecommendation",
  DROP COLUMN IF EXISTS "HumanReviewRequired",
  DROP COLUMN IF EXISTS "RequiresMoreEvidence",
  DROP COLUMN IF EXISTS "ReliabilityStatus";

ALTER TABLE IF EXISTS "AI_RunFeatureSnapshots"
  DROP COLUMN IF EXISTS "QuantityBasisJson",
  DROP COLUMN IF EXISTS "SellableQuantityBasis",
  DROP COLUMN IF EXISTS "ManualSortLossQuantity",
  DROP COLUMN IF EXISTS "PackagedProductEquivalent",
  DROP COLUMN IF EXISTS "PackagedFullBoxCount",
  DROP COLUMN IF EXISTS "P3Quantity",
  DROP COLUMN IF EXISTS "InspectedQuantityVIS",
  DROP COLUMN IF EXISTS "ConfirmedQuantityP2",
  DROP COLUMN IF EXISTS "ProducedQuantityP1";

ALTER TABLE IF EXISTS "AI_LiveWindowFeatures"
  DROP COLUMN IF EXISTS "AverageP3Height",
  DROP COLUMN IF EXISTS "AverageP3Width",
  DROP COLUMN IF EXISTS "AverageP2Height",
  DROP COLUMN IF EXISTS "AverageP2Width",
  DROP COLUMN IF EXISTS "AverageP1Height",
  DROP COLUMN IF EXISTS "AverageP1Width";
