namespace Bakery.Api.Services;

public static class AIAdvisorSchemaSql
{
    public const string Sql = """
-- AI Advisor database foundation.
-- This file is idempotent and safe for fresh PostgreSQL initialization.
-- Runtime services are still disabled until later approved steps.

CREATE TABLE IF NOT EXISTS "AI_RunFeatureSnapshots" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "RunStartUtc" timestamptz NOT NULL,
  "RunEndUtc" timestamptz NULL,
  "RunDurationMinutes" numeric NULL,
  "PlannedQuantity" numeric NULL,
  "ActualQuantity" numeric NULL,
  "ActualProductsPerHour" numeric NULL,
  "OeeAvailability" numeric NULL,
  "OeePerformance" numeric NULL,
  "OeeQuality" numeric NULL,
  "OeeTotal" numeric NULL,
  "DefectRatePct" numeric NULL,
  "RejectRatePct" numeric NULL,
  "DowntimeMinutes" numeric NULL,
  "DowntimeEventsCount" integer NULL,
  "UnplannedDowntimeMinutes" numeric NULL,
  "AverageLineSpeed" numeric NULL,
  "AverageEncoderSpeed" numeric NULL,
  "SpeedStabilityScore" numeric NULL,
  "AverageP1Length" numeric NULL,
  "AverageP1Width" numeric NULL,
  "AverageP1Height" numeric NULL,
  "AverageP2Length" numeric NULL,
  "AverageP2Width" numeric NULL,
  "AverageP2Height" numeric NULL,
  "AverageP3Length" numeric NULL,
  "AverageP3Width" numeric NULL,
  "AverageP3Height" numeric NULL,
  "AverageEstimatedWeightG" numeric NULL,
  "AverageBoxWeightG" numeric NULL,
  "PackagingRejectCount" integer NULL,
  "PackagingRejectRate" numeric NULL,
  "AverageProoferTemperature" numeric NULL,
  "AverageProoferTime" numeric NULL,
  "AverageOvenZone1Temperature" numeric NULL,
  "AverageOvenZone2Temperature" numeric NULL,
  "AverageOvenZone3Temperature" numeric NULL,
  "AverageOvenZone4Temperature" numeric NULL,
  "AverageCoolerTemperature" numeric NULL,
  "AverageFreezerTemperature" numeric NULL,
  "AverageAmbientTemperature" numeric NULL,
  "AverageAmbientHumidity" numeric NULL,
  "AverageDoughTemperature" numeric NULL,
  "AverageWaterTemperature" numeric NULL,
  "DataCompletenessScore" numeric NOT NULL DEFAULT 0,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_RunFeatureSnapshots_Run" ON "AI_RunFeatureSnapshots" ("RunId");
CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Product_Start" ON "AI_RunFeatureSnapshots" ("ProductId", "RunStartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RunFeatureSnapshots_Context" ON "AI_RunFeatureSnapshots" ("ProductId", "RecipeId", "LineId", "ShiftCode");

CREATE TABLE IF NOT EXISTS "AI_LiveWindowFeatures" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "WindowStartUtc" timestamptz NOT NULL,
  "WindowEndUtc" timestamptz NOT NULL,
  "LineStatus" varchar(40) NULL,
  "ProductsPerHour" numeric NULL,
  "OeeAvailability" numeric NULL,
  "OeePerformance" numeric NULL,
  "OeeQuality" numeric NULL,
  "OeeTotal" numeric NULL,
  "DefectRatePct" numeric NULL,
  "RejectRatePct" numeric NULL,
  "DowntimeMinutes" numeric NULL,
  "DowntimeEventsCount" integer NULL,
  "AverageLineSpeed" numeric NULL,
  "AverageEncoderSpeed" numeric NULL,
  "SpeedStabilityScore" numeric NULL,
  "AverageP1Length" numeric NULL,
  "AverageP2Length" numeric NULL,
  "AverageP3Length" numeric NULL,
  "AverageEstimatedWeightG" numeric NULL,
  "AverageBoxWeightG" numeric NULL,
  "PackagingRejectRate" numeric NULL,
  "AverageProoferTemperature" numeric NULL,
  "AverageProoferTime" numeric NULL,
  "AverageOvenZone1Temperature" numeric NULL,
  "AverageOvenZone2Temperature" numeric NULL,
  "AverageOvenZone3Temperature" numeric NULL,
  "AverageOvenZone4Temperature" numeric NULL,
  "AverageCoolerTemperature" numeric NULL,
  "AverageFreezerTemperature" numeric NULL,
  "AverageAmbientTemperature" numeric NULL,
  "AverageAmbientHumidity" numeric NULL,
  "AverageDoughTemperature" numeric NULL,
  "AverageWaterTemperature" numeric NULL,
  "DataCompletenessScore" numeric NOT NULL DEFAULT 0,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_LiveWindowFeatures_Run_Window" ON "AI_LiveWindowFeatures" ("RunId", "WindowStartUtc", "WindowEndUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_LiveWindowFeatures_Product_Window" ON "AI_LiveWindowFeatures" ("ProductId", "WindowStartUtc");

CREATE TABLE IF NOT EXISTS "AI_ProductBenchmarks" (
  "Id" uuid PRIMARY KEY,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "RecipeVersion" varchar(80) NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "MetricCode" varchar(80) NOT NULL,
  "SegmentId" integer NOT NULL DEFAULT 0,
  "SampleCount" integer NOT NULL DEFAULT 0,
  "Mean" numeric NULL,
  "Median" numeric NULL,
  "P10" numeric NULL,
  "P25" numeric NULL,
  "P75" numeric NULL,
  "P90" numeric NULL,
  "StdDev" numeric NULL,
  "BestRunMedian" numeric NULL,
  "DataQualityScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ValidFromUtc" timestamptz NOT NULL,
  "ValidToUtc" timestamptz NULL,
  "ComputedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_ProductBenchmarks_Context" ON "AI_ProductBenchmarks" ("ProductId", "RecipeId", "LineId", "ShiftCode", "MetricCode", "SegmentId", "ValidFromUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_ProductBenchmarks_Current" ON "AI_ProductBenchmarks" ("ProductId", "MetricCode", "ValidToUtc");

CREATE TABLE IF NOT EXISTS "AI_DeviationEvents" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "LiveWindowFeatureId" uuid NULL REFERENCES "AI_LiveWindowFeatures"("Id") ON DELETE SET NULL,
  "ProductBenchmarkId" uuid NULL REFERENCES "AI_ProductBenchmarks"("Id") ON DELETE SET NULL,
  "MetricCode" varchar(80) NOT NULL,
  "ActualValue" numeric NULL,
  "ExpectedValue" numeric NULL,
  "BenchmarkMedian" numeric NULL,
  "BenchmarkP25" numeric NULL,
  "BenchmarkP75" numeric NULL,
  "DeviationValue" numeric NULL,
  "DeviationPercent" numeric NULL,
  "Direction" varchar(20) NOT NULL DEFAULT 'UNKNOWN',
  "Severity" varchar(20) NOT NULL DEFAULT 'Watch',
  "Status" varchar(20) NOT NULL DEFAULT 'Open',
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "DetectionReason" varchar(300) NOT NULL DEFAULT '',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "DedupeKey" varchar(240) NOT NULL DEFAULT '',
  "DetectedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "AcknowledgedAtUtc" timestamptz NULL,
  "ClosedAtUtc" timestamptz NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Dedupe" ON "AI_DeviationEvents" ("DedupeKey");
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Run_Status_Detected" ON "AI_DeviationEvents" ("RunId", "Status", "DetectedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_DeviationEvents_Product_Metric_Detected" ON "AI_DeviationEvents" ("ProductId", "MetricCode", "DetectedAtUtc");

CREATE TABLE IF NOT EXISTS "AI_RootCauseCandidates" (
  "Id" uuid PRIMARY KEY,
  "DeviationEventId" uuid NOT NULL REFERENCES "AI_DeviationEvents"("Id") ON DELETE CASCADE,
  "Category" varchar(60) NOT NULL,
  "CauseCode" varchar(80) NOT NULL,
  "CauseTitle" varchar(240) NOT NULL,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "ContributionScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "Rank" integer NOT NULL DEFAULT 0,
  "RecommendedActionType" varchar(60) NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RootCauseCandidates_Deviation_Rank" ON "AI_RootCauseCandidates" ("DeviationEventId", "Rank");

CREATE TABLE IF NOT EXISTS "AI_Recommendations" (
  "Id" uuid PRIMARY KEY,
  "DeviationEventId" uuid NULL REFERENCES "AI_DeviationEvents"("Id") ON DELETE SET NULL,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "Title" varchar(220) NOT NULL,
  "Summary" text NOT NULL,
  "RecommendedAction" text NOT NULL,
  "ExpectedImpact" text NULL,
  "FollowUpKpi" varchar(120) NULL,
  "ActionType" varchar(60) NOT NULL DEFAULT 'InspectOnly',
  "RiskLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ConfidenceScore" numeric NOT NULL DEFAULT 0,
  "ConfidenceLevel" varchar(20) NOT NULL DEFAULT 'Low',
  "ApprovalRequired" boolean NOT NULL DEFAULT true,
  "Status" varchar(30) NOT NULL DEFAULT 'Pending',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "StructuredActionsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
  "PracticalAdviceAvailable" boolean NOT NULL DEFAULT false,
  "FeedbackAllowed" boolean NOT NULL DEFAULT false,
  "PracticalAdviceReason" varchar(300) NULL,
  "PracticalMeasureJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "SuggestedParameter" varchar(120) NULL,
  "CurrentValue" numeric NULL,
  "TargetValue" numeric NULL,
  "MinAllowedValue" numeric NULL,
  "MaxAllowedValue" numeric NULL,
  "MeasureUnit" varchar(20) NULL,
  "TrustRate" numeric NOT NULL DEFAULT 0,
  "TrustLabel" varchar(40) NULL,
  "TrustExplanation" text NULL,
  "SafetyNotes" text NULL,
  "RejectedReason" text NULL,
  "RecommendationCreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "AcknowledgedAtUtc" timestamptz NULL,
  "ApprovedAtUtc" timestamptz NULL,
  "RejectedAtUtc" timestamptz NULL,
  "ImplementedAtUtc" timestamptz NULL,
  "ClosedAtUtc" timestamptz NULL,
  "AcknowledgedBy" varchar(200) NULL,
  "ApprovedBy" varchar(200) NULL,
  "RejectedBy" varchar(200) NULL,
  "ImplementedBy" varchar(200) NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Run_Status_Created" ON "AI_Recommendations" ("RunId", "Status", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Product_Status_Created" ON "AI_Recommendations" ("ProductId", "Status", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Practical_Feedback_Created" ON "AI_Recommendations" ("PracticalAdviceAvailable", "FeedbackAllowed", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_SuggestedParameter_Created" ON "AI_Recommendations" ("SuggestedParameter", "RecommendationCreatedAtUtc");

CREATE TABLE IF NOT EXISTS "AI_RecommendationFeedback" (
  "Id" uuid PRIMARY KEY,
  "RecommendationId" uuid NOT NULL REFERENCES "AI_Recommendations"("Id") ON DELETE CASCADE,
  "Accepted" boolean NULL,
  "ActionImplemented" boolean NULL,
  "FeedbackType" varchar(120) NULL,
  "SpecialistRole" varchar(80) NULL,
  "FeedbackOutcome" varchar(120) NULL,
  "RejectedReason" text NULL,
  "ResultAfterAction" text NULL,
  "ManagerOperatorComment" text NULL,
  "OutcomeMetricCode" varchar(80) NULL,
  "ValueBefore" numeric NULL,
  "ValueAfter" numeric NULL,
  "OutcomeSuccess" boolean NULL,
  "StoredForLearning" boolean NOT NULL DEFAULT true,
  "UserEmail" varchar(200) NULL,
  "FeedbackAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Recommendation_FeedbackAt" ON "AI_RecommendationFeedback" ("RecommendationId", "FeedbackAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Role_Outcome_FeedbackAt" ON "AI_RecommendationFeedback" ("SpecialistRole", "FeedbackOutcome", "FeedbackAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Type_FeedbackAt" ON "AI_RecommendationFeedback" ("FeedbackType", "FeedbackAtUtc");


CREATE TABLE IF NOT EXISTS "AI_RecommendationWorkflowAudit" (
  "Id" uuid PRIMARY KEY,
  "RecommendationId" uuid NOT NULL REFERENCES "AI_Recommendations"("Id") ON DELETE CASCADE,
  "TransitionType" varchar(80) NOT NULL,
  "PreviousStatus" varchar(30) NOT NULL,
  "NewStatus" varchar(30) NOT NULL,
  "Actor" varchar(200) NOT NULL,
  "TransitionedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "AdvisoryOnly" boolean NOT NULL DEFAULT true,
  "MachineControlAllowed" boolean NOT NULL DEFAULT false,
  "ExternalManualActionOnly" boolean NOT NULL DEFAULT true,
  "PolicyDecision" varchar(80) NOT NULL DEFAULT 'Allowed',
  "ActorComment" text NULL,
  "RejectedReason" text NULL,
  "ResultAfterExternalAction" text NULL,
  "SafetyBoundary" text NULL,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Recommendation_TransitionedAt" ON "AI_RecommendationWorkflowAudit" ("RecommendationId", "TransitionedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Actor_TransitionedAt" ON "AI_RecommendationWorkflowAudit" ("Actor", "TransitionedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Type_TransitionedAt" ON "AI_RecommendationWorkflowAudit" ("TransitionType", "TransitionedAtUtc");


-- STEP5 practical advice columns: safe for existing demo databases.
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalAdviceAvailable" boolean NOT NULL DEFAULT false;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "FeedbackAllowed" boolean NOT NULL DEFAULT false;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalAdviceReason" varchar(300) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "PracticalMeasureJson" jsonb NOT NULL DEFAULT '{}'::jsonb;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "SuggestedParameter" varchar(120) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "CurrentValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TargetValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MinAllowedValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MaxAllowedValue" numeric NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "MeasureUnit" varchar(20) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustRate" numeric NOT NULL DEFAULT 0;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustLabel" varchar(40) NULL;
ALTER TABLE "AI_Recommendations" ADD COLUMN IF NOT EXISTS "TrustExplanation" text NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "SpecialistRole" varchar(80) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "FeedbackOutcome" varchar(120) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "OutcomeMetricCode" varchar(80) NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "ValueBefore" numeric NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "ValueAfter" numeric NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "OutcomeSuccess" boolean NULL;
ALTER TABLE "AI_RecommendationFeedback" ADD COLUMN IF NOT EXISTS "StoredForLearning" boolean NOT NULL DEFAULT true;

CREATE TABLE IF NOT EXISTS "AI_RecommendationOutcomes" (
  "Id" uuid PRIMARY KEY,
  "RecommendationId" uuid NOT NULL REFERENCES "AI_Recommendations"("Id") ON DELETE CASCADE,
  "MetricCode" varchar(80) NOT NULL,
  "MetricBefore" numeric NULL,
  "MetricAfter" numeric NULL,
  "Delta" numeric NULL,
  "MeasuredWindowMinutes" integer NOT NULL DEFAULT 0,
  "Successful" boolean NULL,
  "Comment" text NULL,
  "MeasuredAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationOutcomes_Recommendation_Metric_Measured" ON "AI_RecommendationOutcomes" ("RecommendationId", "MetricCode", "MeasuredAtUtc");

CREATE TABLE IF NOT EXISTS "AI_DataQualityIssues" (
  "Id" uuid PRIMARY KEY,
  "RunId" uuid NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "LiveWindowFeatureId" uuid NULL REFERENCES "AI_LiveWindowFeatures"("Id") ON DELETE SET NULL,
  "IssueCode" varchar(80) NOT NULL,
  "IssueTitle" varchar(220) NOT NULL,
  "IssueDetail" text NULL,
  "Severity" varchar(20) NOT NULL DEFAULT 'Watch',
  "Status" varchar(40) NOT NULL DEFAULT 'OPEN',
  "DataSource" varchar(80) NULL,
  "MetricCode" varchar(80) NULL,
  "ObservedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "ResolvedAtUtc" timestamptz NULL,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-advisor',
  "DataStamp" text NOT NULL DEFAULT md5(random()::text)
);
CREATE INDEX IF NOT EXISTS "IX_AI_DataQualityIssues_Run_Status_Observed" ON "AI_DataQualityIssues" ("RunId", "Status", "ObservedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_DataQualityIssues_Product_Issue_Observed" ON "AI_DataQualityIssues" ("ProductId", "IssueCode", "ObservedAtUtc");
""";
}
