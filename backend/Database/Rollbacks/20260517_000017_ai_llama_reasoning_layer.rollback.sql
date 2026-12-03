-- Rollback Llama reasoning layer. Audit-relevant historical learning and packaging match history are preserved.
DROP VIEW IF EXISTS "BI_AI_LlamaReasoningQuality";

CREATE OR REPLACE VIEW "BI_AI_NumericRecommendationOutcomes" AS
SELECT
  c."Id" AS "RecommendationCandidateId",
  c."CohortId",
  c."ProductId",
  c."RecommendationType",
  c."ParameterCode",
  c."ProposedAdjustment",
  c."Unit",
  c."HistoricalSampleSize",
  c."Confidence",
  c."ExpectedOeeImprovement",
  c."ExpectedProductivityImprovement",
  c."ExpectedManualSortLossReduction",
  c."ExpectedVISDefectReduction",
  c."ExpectedPackagingGiveawayReductionKg",
  c."UnderweightSafetyStatus",
  c."RiskLevel",
  c."Status",
  c."BlockedReason",
  c."AdvisoryOnly",
  c."HumanApprovalRequired",
  v."VerificationStatus",
  v."Success",
  v."ObservedOeeChange",
  v."ObservedManualSortLossChangePct",
  v."ObservedVISDefectRateChangePct",
  v."ObservedGiveawayChangeKg"
FROM "AI_NumericRecommendationCandidates" c
LEFT JOIN "AI_RecommendationVerificationResults" v ON v."RecommendationCandidateId" = c."Id";

CREATE OR REPLACE VIEW "BI_AI_HistoricalLearningCohortLossSummary" AS
SELECT
  "CohortId", "RunId", "ProductId", "RecipeId", "LineId", "ShiftCode", "P1StartUtc", "P1EndUtc",
  "P1Count", "P2Count", "VISCount", "VISDefectCount", "VISDefectRatePct", "P3Count",
  "ManualSortLossCount", "ManualSortLossPct", "ProductsPerBox", "ExpectedFullBoxCount", "RemainingLooseProducts",
  "SelectedBoxCount", "AverageBoxWeightG", "MinimumBoxWeightG", "UnderweightBoxCount", "UnderweightFullBoxLossUnits",
  "GiveawayKg", "GiveawayValue", "KnownPackagingLossValue", "DiscardedDoughBatchVirtualProducts",
  "ProducedProductsPerHour", "P3ProductsPerHour", "PackagedProductsPerHour", "ProductivityLossUnits", "ProductivityLossPct",
  "OeeTotal", "DominantProblemCode", "DominantProblemSummary", "DataQualityStatus", "RecommendationAllowed", "RecommendationBlockedReason"
FROM "AI_CohortFeatureVectors";

DROP TABLE IF EXISTS "AI_RecommendationOutcomeVerification";
DROP TABLE IF EXISTS "AI_LlamaReasoningTraces";

ALTER TABLE IF EXISTS "AI_NumericRecommendationCandidates"
  DROP COLUMN IF EXISTS "ExpectedP3ComplianceChange",
  DROP COLUMN IF EXISTS "ExpectedAverageBoxWeightChangeG",
  DROP COLUMN IF EXISTS "ExpectedUnderweightRiskChangePct",
  DROP COLUMN IF EXISTS "SuccessProbability",
  DROP COLUMN IF EXISTS "LlamaReasoningTraceId",
  DROP COLUMN IF EXISTS "OperatorSummary",
  DROP COLUMN IF EXISTS "EngineerAuditSummary";

ALTER TABLE IF EXISTS "AI_HistoricalSensitivityModels"
  DROP COLUMN IF EXISTS "LagMinutes",
  DROP COLUMN IF EXISTS "RobustEffectSize",
  DROP COLUMN IF EXISTS "ModelFamily",
  DROP COLUMN IF EXISTS "UsedByLlama",
  DROP COLUMN IF EXISTS "SupportsRecommendation",
  DROP COLUMN IF EXISTS "DriverRank";

ALTER TABLE IF EXISTS "AI_CohortFeatureVectors"
  DROP COLUMN IF EXISTS "MaximumBoxWeightG",
  DROP COLUMN IF EXISTS "BoxWeightStdDevG",
  DROP COLUMN IF EXISTS "UnderweightBoxPct",
  DROP COLUMN IF EXISTS "AverageOverMinimumG",
  DROP COLUMN IF EXISTS "TotalOverMinimumKg",
  DROP COLUMN IF EXISTS "ExpectedProductsPerHourFromMasterdata",
  DROP COLUMN IF EXISTS "ExpectedProductsPerHourFromHistoricalBaseline",
  DROP COLUMN IF EXISTS "LlamaReasoningTraceId";
