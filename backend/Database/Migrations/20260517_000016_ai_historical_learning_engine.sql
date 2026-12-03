-- Historical learning engine for the Bakery AI Advisor.
-- Additive and advisory-only: no machine-control writes, no VIS identity mode,
-- no P3 one-to-one tracking, and no bread-to-box identity.

CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

ALTER TABLE IF EXISTS "ProductProcessLimits"
  ADD COLUMN IF NOT EXISTS "VisToP3DistanceMeters" numeric NULL;

DO $$
BEGIN
  IF to_regclass('"ProductProcessLimits"') IS NOT NULL
     AND NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'CK_ProductProcessLimits_VisToP3DistanceMeters') THEN
    ALTER TABLE "ProductProcessLimits" ADD CONSTRAINT "CK_ProductProcessLimits_VisToP3DistanceMeters" CHECK (
      "VisToP3DistanceMeters" IS NULL OR "VisToP3DistanceMeters" BETWEEN 0.1 AND 5000
    ) NOT VALID;
  END IF;
END $$;

CREATE TABLE IF NOT EXISTS "AI_CohortFeatureVectors" (
  "CohortId" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "P1StartUtc" timestamptz NOT NULL,
  "P1EndUtc" timestamptz NOT NULL,
  "P1FirstSeq" integer NULL,
  "P1LastSeq" integer NULL,
  "P1Count" integer NOT NULL DEFAULT 0,
  "P2FirstSeq" integer NULL,
  "P2LastSeq" integer NULL,
  "P2Count" integer NOT NULL DEFAULT 0,
  "P1ToP2MatchedCount" integer NOT NULL DEFAULT 0,
  "VISFirstTsUtc" timestamptz NULL,
  "VISLastTsUtc" timestamptz NULL,
  "VISCount" integer NOT NULL DEFAULT 0,
  "VISDefectCount" integer NOT NULL DEFAULT 0,
  "VISDefectRatePct" numeric NULL,
  "P3StartTsComputedUtc" timestamptz NULL,
  "P3EndTsComputedUtc" timestamptz NULL,
  "P3Count" integer NOT NULL DEFAULT 0,
  "ManualSortLossCount" integer NOT NULL DEFAULT 0,
  "ManualSortLossPct" numeric NULL,
  "ProductsPerBox" integer NULL,
  "ExpectedFullBoxCount" integer NOT NULL DEFAULT 0,
  "RemainingLooseProducts" integer NOT NULL DEFAULT 0,
  "PackagedProductEquivalent" numeric NULL,
  "SelectedBoxCount" integer NOT NULL DEFAULT 0,
  "AverageBoxWeightG" numeric NULL,
  "MinimumBoxWeightG" numeric NULL,
  "UnderweightBoxCount" integer NOT NULL DEFAULT 0,
  "UnderweightFullBoxLossUnits" numeric NULL,
  "GiveawayKg" numeric NULL,
  "GiveawayValue" numeric NULL,
  "KnownPackagingLossValue" numeric NULL,
  "PackagingValueCompleteness" varchar(60) NOT NULL DEFAULT 'unknown',
  "ProducedProductsPerHour" numeric NULL,
  "P2ConfirmedProductsPerHour" numeric NULL,
  "VISProductsPerHour" numeric NULL,
  "P3ProductsPerHour" numeric NULL,
  "PackagedProductsPerHour" numeric NULL,
  "ProductivityLossUnits" numeric NULL,
  "ProductivityLossPct" numeric NULL,
  "OeeAvailabilityLoss" numeric NULL,
  "OeePerformanceLoss" numeric NULL,
  "OeeQualityLoss" numeric NULL,
  "OeeTotal" numeric NULL,
  "DiscardedDoughBatchVirtualProducts" numeric NULL,
  "P1AvgLength" numeric NULL,
  "P1AvgWidth" numeric NULL,
  "P1AvgHeight" numeric NULL,
  "P1AvgVolume" numeric NULL,
  "P2AvgLength" numeric NULL,
  "P2AvgWidth" numeric NULL,
  "P2AvgHeight" numeric NULL,
  "P2AvgVolume" numeric NULL,
  "P3AvgLength" numeric NULL,
  "P3AvgWidth" numeric NULL,
  "P3AvgHeight" numeric NULL,
  "P3AvgVolume" numeric NULL,
  "P1ToP2GrowthLength" numeric NULL,
  "P1ToP2GrowthWidth" numeric NULL,
  "P1ToP2GrowthHeight" numeric NULL,
  "P1ToP2GrowthVolume" numeric NULL,
  "P3OutOfSpecCount" integer NOT NULL DEFAULT 0,
  "P3OutOfSpecPct" numeric NULL,
  "DominantProblemCode" varchar(80) NULL,
  "DominantProblemSummary" varchar(300) NULL,
  "DecisionPriorityJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "LineModelConfidence" numeric NOT NULL DEFAULT 0,
  "DataCompletenessScore" numeric NOT NULL DEFAULT 0,
  "ActionReadinessStatus" varchar(80) NOT NULL DEFAULT 'CollectMoreData',
  "RecommendationAllowed" boolean NOT NULL DEFAULT false,
  "RecommendationBlockedReason" varchar(300) NULL,
  "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'Unknown',
  "DecisionPolicyStatus" varchar(80) NOT NULL DEFAULT 'AdvisoryOnlyHumanApprovalRequired',
  "LineModelVersion" varchar(80) NOT NULL DEFAULT 'p1_anchored_10m_flow_v1',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_AI_CohortFeatureVectors_Counts" CHECK (
    "P1Count" >= 0 AND "P2Count" >= 0 AND "VISCount" >= 0 AND "P3Count" >= 0 AND
    "ManualSortLossCount" >= 0 AND "ExpectedFullBoxCount" >= 0 AND "RemainingLooseProducts" >= 0 AND
    "SelectedBoxCount" >= 0 AND "UnderweightBoxCount" >= 0
  ),
  CONSTRAINT "CK_AI_CohortFeatureVectors_Packaging" CHECK (
    "ProductsPerBox" IS NULL OR "ProductsPerBox" > 0
  )
);

CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_CohortFeatureVectors_Run_P1Window" ON "AI_CohortFeatureVectors" ("RunId", "P1StartUtc", "P1EndUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFeatureVectors_Product_Line_Start" ON "AI_CohortFeatureVectors" ("ProductId", "LineId", "P1StartUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFeatureVectors_Baseline" ON "AI_CohortFeatureVectors" ("ProductId", "RecipeId", "LineId", "ProductsPerBox", "DataQualityStatus");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFeatureVectors_DominantProblem" ON "AI_CohortFeatureVectors" ("DominantProblemCode", "P1EndUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_CohortFeatureVectors_RecommendationAllowed" ON "AI_CohortFeatureVectors" ("RecommendationAllowed", "P1EndUtc");

CREATE TABLE IF NOT EXISTS "AI_ProductP1P2Matches" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "ProductSeqInCohort" integer NOT NULL,
  "P1MeasurementId" uuid NOT NULL,
  "P2MeasurementId" uuid NOT NULL,
  "RowIndex" integer NULL,
  "PosInRow" integer NULL,
  "SideGroup" varchar(20) NOT NULL DEFAULT 'unknown',
  "P1Length" numeric NOT NULL,
  "P1Width" numeric NOT NULL,
  "P1Height" numeric NOT NULL,
  "P1Volume" numeric NOT NULL,
  "P2Length" numeric NOT NULL,
  "P2Width" numeric NOT NULL,
  "P2Height" numeric NOT NULL,
  "P2Volume" numeric NOT NULL,
  "DeltaLength" numeric NOT NULL,
  "DeltaWidth" numeric NOT NULL,
  "DeltaHeight" numeric NOT NULL,
  "DeltaVolume" numeric NOT NULL,
  "GrowthLengthPct" numeric NULL,
  "GrowthWidthPct" numeric NULL,
  "GrowthHeightPct" numeric NULL,
  "GrowthVolumePct" numeric NULL,
  "IsOutlier" boolean NOT NULL DEFAULT false,
  "DeviationFromRowAverage" numeric NULL,
  "DeviationFromCohortAverage" numeric NULL,
  "DeviationFromMasterdataTarget" numeric NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_ProductP1P2Matches_Cohort_Seq" ON "AI_ProductP1P2Matches" ("CohortId", "ProductSeqInCohort");
CREATE INDEX IF NOT EXISTS "IX_AI_ProductP1P2Matches_RowPosition" ON "AI_ProductP1P2Matches" ("CohortId", "RowIndex", "PosInRow");
CREATE INDEX IF NOT EXISTS "IX_AI_ProductP1P2Matches_Outlier" ON "AI_ProductP1P2Matches" ("CohortId", "IsOutlier");

CREATE TABLE IF NOT EXISTS "AI_RowPositionFeatureVectors" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "PointCode" varchar(10) NOT NULL,
  "RowIndex" integer NULL,
  "PosInRow" integer NULL,
  "SideGroup" varchar(20) NOT NULL DEFAULT 'unknown',
  "SampleCount" integer NOT NULL DEFAULT 0,
  "AvgLength" numeric NULL,
  "AvgWidth" numeric NULL,
  "AvgHeight" numeric NULL,
  "AvgVolume" numeric NULL,
  "StdLength" numeric NULL,
  "StdWidth" numeric NULL,
  "StdHeight" numeric NULL,
  "StdVolume" numeric NULL,
  "CvLength" numeric NULL,
  "CvWidth" numeric NULL,
  "CvHeight" numeric NULL,
  "CvVolume" numeric NULL,
  "DeltaFromTargetLength" numeric NULL,
  "DeltaFromTargetWidth" numeric NULL,
  "DeltaFromTargetHeight" numeric NULL,
  "DeltaFromTargetVolume" numeric NULL,
  "DeltaFromCohortAvgLength" numeric NULL,
  "DeltaFromCohortAvgWidth" numeric NULL,
  "DeltaFromCohortAvgHeight" numeric NULL,
  "DeltaFromCohortAvgVolume" numeric NULL,
  "HistoricalBestBaselineDelta" numeric NULL,
  "StabilityScore" numeric NULL,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_RowPositionFeatureVectors_Cohort_Point_Row_Pos" ON "AI_RowPositionFeatureVectors" ("CohortId", "PointCode", "RowIndex", "PosInRow");
CREATE INDEX IF NOT EXISTS "IX_AI_RowPositionFeatureVectors_Side" ON "AI_RowPositionFeatureVectors" ("CohortId", "SideGroup");

CREATE TABLE IF NOT EXISTS "AI_MinuteProcessFeatureVectors" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE SET NULL,
  "RunId" uuid NOT NULL REFERENCES "Runs"("Id") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "StageCode" varchar(40) NOT NULL,
  "MetricCode" varchar(80) NOT NULL,
  "MinuteUtc" timestamptz NOT NULL,
  "AvgValue" numeric NULL,
  "MinValue" numeric NULL,
  "MaxValue" numeric NULL,
  "TargetValue" numeric NULL,
  "LowerLimit" numeric NULL,
  "UpperLimit" numeric NULL,
  "OutOfRangeFlag" boolean NOT NULL DEFAULT false,
  "SevereOutOfRangeFlag" boolean NOT NULL DEFAULT false,
  "SourceDevice" varchar(80) NULL,
  "SampleCount" integer NOT NULL DEFAULT 0,
  "MissingDataFlag" boolean NOT NULL DEFAULT false,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_MinuteProcessFeatureVectors_Cohort_Stage_Metric_Minute" ON "AI_MinuteProcessFeatureVectors" ("CohortId", "StageCode", "MetricCode", "MinuteUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_MinuteProcessFeatureVectors_Run_Minute_Stage" ON "AI_MinuteProcessFeatureVectors" ("RunId", "MinuteUtc", "StageCode", "MetricCode");
CREATE INDEX IF NOT EXISTS "IX_AI_MinuteProcessFeatureVectors_Product_Metric_Minute" ON "AI_MinuteProcessFeatureVectors" ("ProductId", "MetricCode", "MinuteUtc");

CREATE TABLE IF NOT EXISTS "AI_ProcessStageFeatureVectors" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "StageCode" varchar(40) NOT NULL,
  "MetricCode" varchar(80) NOT NULL,
  "MinuteCount" integer NOT NULL DEFAULT 0,
  "AvgValue" numeric NULL,
  "MinValue" numeric NULL,
  "MaxValue" numeric NULL,
  "TargetValue" numeric NULL,
  "LowerLimit" numeric NULL,
  "UpperLimit" numeric NULL,
  "OutOfRangeMinutePct" numeric NULL,
  "SevereOutOfRangeMinutePct" numeric NULL,
  "StepChangeMagnitude" numeric NULL,
  "StepChangeAtUtc" timestamptz NULL,
  "MissingMinuteCount" integer NOT NULL DEFAULT 0,
  "DataQualityStatus" varchar(80) NOT NULL DEFAULT 'Unknown',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_ProcessStageFeatureVectors_Cohort_Stage_Metric" ON "AI_ProcessStageFeatureVectors" ("CohortId", "StageCode", "MetricCode");
CREATE INDEX IF NOT EXISTS "IX_AI_ProcessStageFeatureVectors_Stage_Metric_Status" ON "AI_ProcessStageFeatureVectors" ("StageCode", "MetricCode", "DataQualityStatus");

CREATE TABLE IF NOT EXISTS "AI_HistoricalSensitivityModels" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "RecipeId" uuid NULL,
  "LineId" varchar(80) NULL,
  "ShiftCode" varchar(40) NULL,
  "StageCode" varchar(40) NOT NULL,
  "InputMetricCode" varchar(80) NOT NULL,
  "OutputMetricCode" varchar(80) NOT NULL,
  "SampleSize" integer NOT NULL DEFAULT 0,
  "EffectDirection" varchar(20) NOT NULL DEFAULT 'unknown',
  "EffectSize" numeric NULL,
  "Correlation" numeric NULL,
  "Confidence" numeric NULL,
  "ResidualError" numeric NULL,
  "ApplicableContext" varchar(300) NOT NULL DEFAULT '',
  "WeakCorrelationWarning" boolean NOT NULL DEFAULT false,
  "NotEnoughHistoricalData" boolean NOT NULL DEFAULT true,
  "ModelVersion" varchar(40) NOT NULL DEFAULT 'sensitivity.linear.v1',
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "ComputedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE INDEX IF NOT EXISTS "IX_AI_HistoricalSensitivityModels_Context" ON "AI_HistoricalSensitivityModels" ("ProductId", "RecipeId", "LineId", "StageCode", "InputMetricCode", "OutputMetricCode", "ComputedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_HistoricalSensitivityModels_Product_Metric_EnoughData" ON "AI_HistoricalSensitivityModels" ("ProductId", "InputMetricCode", "OutputMetricCode", "NotEnoughHistoricalData");

CREATE TABLE IF NOT EXISTS "AI_NumericRecommendationCandidates" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "CohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "ProductId" uuid NOT NULL REFERENCES "Products"("Id") ON DELETE CASCADE,
  "SensitivityModelId" uuid NULL REFERENCES "AI_HistoricalSensitivityModels"("Id") ON DELETE SET NULL,
  "RecommendationType" varchar(80) NOT NULL,
  "ParameterCode" varchar(120) NOT NULL,
  "CurrentObservedValue" numeric NULL,
  "TargetValue" numeric NULL,
  "ProposedAdjustment" numeric NULL,
  "Unit" varchar(20) NULL,
  "HistoricalSampleSize" integer NOT NULL DEFAULT 0,
  "Confidence" numeric NOT NULL DEFAULT 0,
  "ExpectedOeeImprovement" numeric NULL,
  "ExpectedProductivityImprovement" numeric NULL,
  "ExpectedManualSortLossReduction" numeric NULL,
  "ExpectedVISDefectReduction" numeric NULL,
  "ExpectedPackagingGiveawayReductionKg" numeric NULL,
  "ExpectedEconomicValue" numeric NULL,
  "UnderweightSafetyStatus" varchar(40) NOT NULL DEFAULT 'Unknown',
  "RiskLevel" varchar(40) NOT NULL DEFAULT 'Medium',
  "Reversibility" varchar(40) NOT NULL DEFAULT 'HumanReviewRequired',
  "Status" varchar(80) NOT NULL DEFAULT 'Draft',
  "HumanApprovalRequired" boolean NOT NULL DEFAULT true,
  "AdvisoryOnly" boolean NOT NULL DEFAULT true,
  "BlockedReason" varchar(300) NULL,
  "VerificationWindowCohorts" integer NOT NULL DEFAULT 3,
  "RecommendationVersion" varchar(40) NOT NULL DEFAULT 'numeric-recommendation.v1',
  "HistoricalBasisJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "RiskJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "EvidenceJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtModelUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', ''),
  CONSTRAINT "CK_AI_NumericRecommendationCandidates_AdvisoryOnly" CHECK ("AdvisoryOnly" = true AND "HumanApprovalRequired" = true)
);
CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_Cohort_Param_Version" ON "AI_NumericRecommendationCandidates" ("CohortId", "ParameterCode", "RecommendationVersion");
CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_Product_Status_Created" ON "AI_NumericRecommendationCandidates" ("ProductId", "Status", "CreatedAtModelUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_Advisory_Status" ON "AI_NumericRecommendationCandidates" ("AdvisoryOnly", "HumanApprovalRequired", "Status");

CREATE TABLE IF NOT EXISTS "AI_RecommendationSimulationResults" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RecommendationCandidateId" uuid NOT NULL REFERENCES "AI_NumericRecommendationCandidates"("Id") ON DELETE CASCADE,
  "CohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "ExpectedOeeChangeMin" numeric NULL,
  "ExpectedOeeChangeMax" numeric NULL,
  "ExpectedProductsPerHourChange" numeric NULL,
  "ExpectedManualSortLossChangePct" numeric NULL,
  "ExpectedVISDefectRateChangePct" numeric NULL,
  "ExpectedP3ComplianceChangePct" numeric NULL,
  "ExpectedAverageBoxWeightChangeG" numeric NULL,
  "ExpectedGiveawayChangeKg" numeric NULL,
  "ExpectedUnderweightRiskChangePct" numeric NULL,
  "ExpectedEconomicValue" numeric NULL,
  "Confidence" numeric NOT NULL DEFAULT 0,
  "VerificationWindowCohorts" integer NOT NULL DEFAULT 3,
  "SimulationVersion" varchar(40) NOT NULL DEFAULT 'what-if.v1',
  "SimulationJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationSimulationResults_Candidate_Created" ON "AI_RecommendationSimulationResults" ("RecommendationCandidateId", "CreatedAtUtc");

CREATE TABLE IF NOT EXISTS "AI_RecommendationVerificationResults" (
  "Id" uuid PRIMARY KEY DEFAULT uuid_generate_v4(),
  "RecommendationCandidateId" uuid NOT NULL REFERENCES "AI_NumericRecommendationCandidates"("Id") ON DELETE CASCADE,
  "BaselineCohortId" uuid NOT NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE CASCADE,
  "AppliedByUserId" uuid NULL,
  "HumanApprovedAtUtc" timestamptz NULL,
  "VerificationStartedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "VerificationCompletedAtUtc" timestamptz NULL,
  "PlannedVerificationCohorts" integer NOT NULL DEFAULT 3,
  "CompletedVerificationCohorts" integer NOT NULL DEFAULT 0,
  "VerificationStatus" varchar(40) NOT NULL DEFAULT 'PendingHumanAction',
  "Success" boolean NOT NULL DEFAULT false,
  "ObservedOeeChange" numeric NULL,
  "ObservedManualSortLossChangePct" numeric NULL,
  "ObservedVISDefectRateChangePct" numeric NULL,
  "ObservedGiveawayChangeKg" numeric NULL,
  "ObservedUnderweightRiskChangePct" numeric NULL,
  "VerificationJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
  "CreatedBy" text NULL,
  "UpdatedAtUtc" timestamptz NULL,
  "UpdatedBy" text NULL,
  "Source" text NOT NULL DEFAULT 'ai-historical-learning',
  "DataStamp" text NOT NULL DEFAULT replace(uuid_generate_v4()::text, '-', '')
);
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationVerificationResults_Candidate_Started" ON "AI_RecommendationVerificationResults" ("RecommendationCandidateId", "VerificationStartedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationVerificationResults_Status_Completed" ON "AI_RecommendationVerificationResults" ("VerificationStatus", "VerificationCompletedAtUtc");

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

CREATE OR REPLACE VIEW "BI_AI_ProcessTelemetryOutOfRangeByStage" AS
SELECT
  "CohortId", "RunId", "ProductId", "StageCode", "MetricCode",
  COUNT(*) AS "MinuteRows",
  SUM(CASE WHEN "MissingDataFlag" THEN 1 ELSE 0 END) AS "MissingMinutes",
  SUM(CASE WHEN "OutOfRangeFlag" THEN 1 ELSE 0 END) AS "OutOfRangeMinutes",
  SUM(CASE WHEN "SevereOutOfRangeFlag" THEN 1 ELSE 0 END) AS "SevereOutOfRangeMinutes",
  AVG("AvgValue") AS "AverageObservedValue",
  MIN("MinValue") AS "MinimumObservedValue",
  MAX("MaxValue") AS "MaximumObservedValue"
FROM "AI_MinuteProcessFeatureVectors"
GROUP BY "CohortId", "RunId", "ProductId", "StageCode", "MetricCode";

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

CREATE OR REPLACE VIEW "BI_AI_DominantRootCausePriority" AS
SELECT
  "CohortId", "RunId", "ProductId", "P1EndUtc", "DominantProblemCode", "DominantProblemSummary",
  "ActionReadinessStatus", "RecommendationAllowed", "RecommendationBlockedReason", "DataQualityStatus", "DecisionPolicyStatus",
  "DecisionPriorityJson"
FROM "AI_CohortFeatureVectors";
