-- Llama reasoning layer for the Bakery AI Advisor.
-- Additive, advisory-only, and deterministic-evidence-first.
-- Llama cannot write production-control settings and must reason only over persisted feature vectors.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

ALTER TABLE IF EXISTS "AI_CohortFeatureVectors"
  ADD COLUMN IF NOT EXISTS "MaximumBoxWeightG" numeric NULL,
  ADD COLUMN IF NOT EXISTS "BoxWeightStdDevG" numeric NULL,
  ADD COLUMN IF NOT EXISTS "UnderweightBoxPct" numeric NULL,
  ADD COLUMN IF NOT EXISTS "AverageOverMinimumG" numeric NULL,
  ADD COLUMN IF NOT EXISTS "TotalOverMinimumKg" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ExpectedProductsPerHourFromMasterdata" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ExpectedProductsPerHourFromHistoricalBaseline" numeric NULL,
  ADD COLUMN IF NOT EXISTS "LlamaReasoningTraceId" uuid NULL;

ALTER TABLE IF EXISTS "AI_HistoricalSensitivityModels"
  ADD COLUMN IF NOT EXISTS "LagMinutes" integer NULL,
  ADD COLUMN IF NOT EXISTS "RobustEffectSize" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ModelFamily" varchar(80) NOT NULL DEFAULT 'robust-linear',
  ADD COLUMN IF NOT EXISTS "UsedByLlama" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "SupportsRecommendation" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "DriverRank" integer NULL;

ALTER TABLE IF EXISTS "AI_NumericRecommendationCandidates"
  ADD COLUMN IF NOT EXISTS "ExpectedP3ComplianceChange" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ExpectedAverageBoxWeightChangeG" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ExpectedUnderweightRiskChangePct" numeric NULL,
  ADD COLUMN IF NOT EXISTS "SuccessProbability" numeric NULL,
  ADD COLUMN IF NOT EXISTS "LlamaReasoningTraceId" uuid NULL,
  ADD COLUMN IF NOT EXISTS "OperatorSummary" varchar(500) NULL,
  ADD COLUMN IF NOT EXISTS "EngineerAuditSummary" varchar(1200) NULL;

CREATE TABLE IF NOT EXISTS "AI_LlamaReasoningTraces" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE SET NULL,
  "RecommendationCandidateId" uuid NULL REFERENCES "AI_NumericRecommendationCandidates"("Id") ON DELETE SET NULL,
  "LlamaEnabled" boolean NOT NULL DEFAULT false,
  "ProviderCallAttempted" boolean NOT NULL DEFAULT false,
  "FallbackUsed" boolean NOT NULL DEFAULT true,
  "UsedInDecision" boolean NOT NULL DEFAULT false,
  "Provider" varchar(40) NOT NULL DEFAULT 'DeterministicOnly',
  "Endpoint" varchar(160) NULL,
  "Model" varchar(120) NULL,
  "ReasoningMode" varchar(80) NOT NULL DEFAULT 'DeterministicEvidenceOnly',
  "OutputSchemaVersion" varchar(80) NOT NULL DEFAULT 'llama-reasoning-output.v1',
  "ValidationStatus" varchar(80) NOT NULL DEFAULT 'NotRun',
  "SafetyStatus" varchar(80) NOT NULL DEFAULT 'AdvisoryOnly',
  "RejectionReason" varchar(300) NULL,
  "PromptTokenEstimate" integer NULL,
  "ResponseTokenEstimate" integer NULL,
  "DurationMs" bigint NULL,
  "EvidencePacketJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "PromptJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "RawResponseJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "ParsedResponseJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "MissingEvidenceJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "SchemaValidationErrorsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "ReasonedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-llama-reasoning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_AI_LlamaReasoningTraces_AdvisoryOnly" CHECK ("SafetyStatus" ILIKE 'AdvisoryOnly%')
);

CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_Cohort_Reasoned" ON "AI_LlamaReasoningTraces" ("CohortId", "ReasonedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_Candidate_Reasoned" ON "AI_LlamaReasoningTraces" ("RecommendationCandidateId", "ReasonedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_Status" ON "AI_LlamaReasoningTraces" ("ValidationStatus", "SafetyStatus", "ReasonedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFeatureVectors_LlamaTrace" ON "AI_CohortFeatureVectors" ("LlamaReasoningTraceId");
CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_LlamaTrace" ON "AI_NumericRecommendationCandidates" ("LlamaReasoningTraceId");
CREATE INDEX IF NOT EXISTS "IX_AI_HistoricalSensitivityModels_LlamaSupport" ON "AI_HistoricalSensitivityModels" ("ProductId", "StageCode", "SupportsRecommendation", "UsedByLlama");

CREATE TABLE IF NOT EXISTS "AI_RecommendationOutcomeVerification" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RecommendationCandidateId" uuid NOT NULL REFERENCES "AI_NumericRecommendationCandidates"("Id") ON DELETE CASCADE,
  "AppliedByHuman" boolean NOT NULL DEFAULT false,
  "AppliedByUserId" uuid NULL,
  "AppliedAtUtc" timestamptz NULL,
  "ClaimedAdjustment" varchar(500) NULL,
  "VerificationStartCohortId" uuid NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE SET NULL,
  "VerificationEndCohortId" uuid NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE SET NULL,
  "ExpectedMetricChangesJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "ActualMetricChangesJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "SuccessStatus" varchar(80) NOT NULL DEFAULT 'PendingHumanAction',
  "SuccessRate" numeric NULL,
  "ReasonIfFailed" varchar(500) NULL,
  "LlamaPostMortemSummary" varchar(1200) NULL,
  "EngineerNotes" varchar(1200) NULL,
  "LlamaReasoningTraceId" uuid NULL REFERENCES "AI_LlamaReasoningTraces"("Id") ON DELETE SET NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);

CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationOutcomeVerification_Candidate_Status" ON "AI_RecommendationOutcomeVerification" ("RecommendationCandidateId", "SuccessStatus");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationOutcomeVerification_CohortWindow" ON "AI_RecommendationOutcomeVerification" ("VerificationStartCohortId", "VerificationEndCohortId");

-- PostgreSQL cannot CREATE OR REPLACE a view when existing column names/order change.
-- This migration intentionally extends the BI surface, so recreate the view definition.
DROP VIEW IF EXISTS "BI_AI_HistoricalLearningCohortLossSummary";
CREATE VIEW "BI_AI_HistoricalLearningCohortLossSummary" AS
SELECT
  "CohortId", "RunId", "ProductId", "RecipeId", "LineId", "ShiftCode", "P1StartUtc", "P1EndUtc",
  "P1Count", "P2Count", "VISCount", "VISDefectCount", "VISDefectRatePct", "P3Count",
  "ManualSortLossCount", "ManualSortLossPct", "ProductsPerBox", "ExpectedFullBoxCount", "RemainingLooseProducts",
  "SelectedBoxCount", "AverageBoxWeightG", "MinimumBoxWeightG", "MaximumBoxWeightG", "BoxWeightStdDevG",
  "UnderweightBoxCount", "UnderweightBoxPct", "UnderweightFullBoxLossUnits",
  "AverageOverMinimumG", "TotalOverMinimumKg", "GiveawayKg", "GiveawayValue", "KnownPackagingLossValue",
  "DiscardedDoughBatchVirtualProducts", "ProducedProductsPerHour", "ExpectedProductsPerHourFromMasterdata",
  "ExpectedProductsPerHourFromHistoricalBaseline", "P3ProductsPerHour", "PackagedProductsPerHour", "ProductivityLossUnits",
  "ProductivityLossPct", "OeeTotal", "DominantProblemCode", "DominantProblemSummary", "DataQualityStatus",
  "RecommendationAllowed", "RecommendationBlockedReason", "LlamaReasoningTraceId"
FROM "AI_CohortFeatureVectors";

-- Recreate because this migration inserts Llama/outcome columns before existing BI columns.
DROP VIEW IF EXISTS "BI_AI_NumericRecommendationOutcomes";
CREATE VIEW "BI_AI_NumericRecommendationOutcomes" AS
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
  c."SuccessProbability",
  c."ExpectedOeeImprovement",
  c."ExpectedProductivityImprovement",
  c."ExpectedManualSortLossReduction",
  c."ExpectedVISDefectReduction",
  c."ExpectedP3ComplianceChange",
  c."ExpectedAverageBoxWeightChangeG",
  c."ExpectedPackagingGiveawayReductionKg",
  c."ExpectedUnderweightRiskChangePct",
  c."UnderweightSafetyStatus",
  c."RiskLevel",
  c."Status",
  c."BlockedReason",
  c."OperatorSummary",
  c."EngineerAuditSummary",
  c."AdvisoryOnly",
  c."HumanApprovalRequired",
  c."LlamaReasoningTraceId",
  v."VerificationStatus",
  v."Success",
  v."ObservedOeeChange",
  v."ObservedManualSortLossChangePct",
  v."ObservedVISDefectRateChangePct",
  v."ObservedGiveawayChangeKg",
  ov."SuccessStatus" AS "OutcomeSuccessStatus",
  ov."SuccessRate" AS "OutcomeSuccessRate"
FROM "AI_NumericRecommendationCandidates" c
LEFT JOIN "AI_RecommendationVerificationResults" v ON v."RecommendationCandidateId" = c."Id"
LEFT JOIN "AI_RecommendationOutcomeVerification" ov ON ov."RecommendationCandidateId" = c."Id";

CREATE OR REPLACE VIEW "BI_AI_LlamaReasoningQuality" AS
SELECT
  "Id" AS "LlamaReasoningTraceId",
  "CohortId",
  "RecommendationCandidateId",
  "Provider",
  "Model",
  "ReasoningMode",
  "ValidationStatus",
  "SafetyStatus",
  "FallbackUsed",
  "UsedInDecision",
  "PromptTokenEstimate",
  "ResponseTokenEstimate",
  "DurationMs",
  jsonb_array_length(COALESCE("MissingEvidenceJson", '[]'::jsonb)) AS "MissingEvidenceCount",
  jsonb_array_length(COALESCE("SchemaValidationErrorsJson", '[]'::jsonb)) AS "SchemaValidationErrorCount",
  "ReasonedAtUtc"
FROM "AI_LlamaReasoningTraces";
