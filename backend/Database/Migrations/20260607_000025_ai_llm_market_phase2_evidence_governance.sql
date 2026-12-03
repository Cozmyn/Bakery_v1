-- AI/LLM Market Phase 2 evidence governance and anti-poisoning.
-- LLM-generated narrative is tagged and excluded from primary evidence unless explicitly approved.
ALTER TABLE "AI_NumericRecommendationCandidates"
    ADD COLUMN IF NOT EXISTS "OperatorSummarySource" varchar(80) NOT NULL DEFAULT 'Deterministic',
    ADD COLUMN IF NOT EXISTS "OperatorSummaryLlamaTraceId" uuid,
    ADD COLUMN IF NOT EXISTS "EngineerAuditSummarySource" varchar(80) NOT NULL DEFAULT 'Deterministic',
    ADD COLUMN IF NOT EXISTS "EngineerAuditSummaryLlamaTraceId" uuid,
    ADD COLUMN IF NOT EXISTS "EvidenceGovernanceStatus" varchar(80) NOT NULL DEFAULT 'NotAssessed',
    ADD COLUMN IF NOT EXISTS "EvidenceQualityScore" numeric(6,2),
    ADD COLUMN IF NOT EXISTS "PoisoningRiskScore" numeric(6,2),
    ADD COLUMN IF NOT EXISTS "LlmDerivedEvidenceCount" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "LlmGeneratedTextApprovedForEvidence" boolean NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS "EvidenceGovernanceWarning" varchar(500);

ALTER TABLE "AI_LlamaReasoningTraces"
    ADD COLUMN IF NOT EXISTS "EvidenceGovernanceVersion" varchar(80) NOT NULL DEFAULT 'ai-evidence-governance.v1',
    ADD COLUMN IF NOT EXISTS "EvidenceQualityScore" numeric(6,2),
    ADD COLUMN IF NOT EXISTS "PoisoningRiskScore" numeric(6,2),
    ADD COLUMN IF NOT EXISTS "LlmDerivedEvidenceCount" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "ReviewEvidenceCount" integer NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS "ReviewEvidenceIncluded" boolean NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS "PrimaryEvidenceEligible" boolean NOT NULL DEFAULT true,
    ADD COLUMN IF NOT EXISTS "EvidenceSourceBreakdownJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
    ADD COLUMN IF NOT EXISTS "EvidenceGovernanceWarningsJson" jsonb NOT NULL DEFAULT '[]'::jsonb;

CREATE TABLE IF NOT EXISTS "AI_EvidenceGovernanceAssessments" (
    "Id" uuid PRIMARY KEY,
    "CohortId" uuid NULL REFERENCES "AI_CohortFeatureVectors"("CohortId") ON DELETE SET NULL,
    "RecommendationCandidateId" uuid NULL REFERENCES "AI_NumericRecommendationCandidates"("Id") ON DELETE SET NULL,
    "LlamaReasoningTraceId" uuid NULL REFERENCES "AI_LlamaReasoningTraces"("Id") ON DELETE SET NULL,
    "GovernanceVersion" varchar(80) NOT NULL DEFAULT 'ai-evidence-governance.v1',
    "EvidenceQualityScore" numeric(6,2) NOT NULL DEFAULT 0,
    "PoisoningRiskScore" numeric(6,2) NOT NULL DEFAULT 0,
    "TotalEvidenceItems" integer NOT NULL DEFAULT 0,
    "ApprovedEvidenceCount" integer NOT NULL DEFAULT 0,
    "ReviewEvidenceCount" integer NOT NULL DEFAULT 0,
    "LlmDerivedEvidenceCount" integer NOT NULL DEFAULT 0,
    "ReviewEvidenceIncluded" boolean NOT NULL DEFAULT false,
    "PrimaryEvidenceEligible" boolean NOT NULL DEFAULT false,
    "Status" varchar(80) NOT NULL DEFAULT 'Assessed',
    "SourceBreakdownJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
    "WarningsJson" jsonb NOT NULL DEFAULT '[]'::jsonb,
    "AssessedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "CreatedAtUtc" timestamptz NOT NULL DEFAULT now(),
    "CreatedBy" text NULL,
    "UpdatedAtUtc" timestamptz NULL,
    "UpdatedBy" text NULL,
    "Source" text NOT NULL DEFAULT 'ai-evidence-governance',
    "DataStamp" text NOT NULL DEFAULT md5(random()::text || clock_timestamp()::text)
);

CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_SummarySource_Approved"
    ON "AI_NumericRecommendationCandidates" ("OperatorSummarySource", "LlmGeneratedTextApprovedForEvidence");
CREATE INDEX IF NOT EXISTS "IX_AI_NumericRecommendationCandidates_EvidenceGovernance"
    ON "AI_NumericRecommendationCandidates" ("EvidenceGovernanceStatus", "EvidenceQualityScore");
CREATE INDEX IF NOT EXISTS "IX_AI_LlamaReasoningTraces_EvidenceGovernance"
    ON "AI_LlamaReasoningTraces" ("EvidenceGovernanceVersion", "EvidenceQualityScore", "PoisoningRiskScore", "ReasonedAtUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_AI_EvidenceGovernanceAssessments_Cohort_AssessedAt"
    ON "AI_EvidenceGovernanceAssessments" ("CohortId", "AssessedAtUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_AI_EvidenceGovernanceAssessments_Candidate_AssessedAt"
    ON "AI_EvidenceGovernanceAssessments" ("RecommendationCandidateId", "AssessedAtUtc" DESC);
CREATE INDEX IF NOT EXISTS "IX_AI_EvidenceGovernanceAssessments_Status_Quality_Risk"
    ON "AI_EvidenceGovernanceAssessments" ("Status", "EvidenceQualityScore", "PoisoningRiskScore");
