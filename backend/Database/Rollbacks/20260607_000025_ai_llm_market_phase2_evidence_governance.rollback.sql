DROP TABLE IF EXISTS "AI_EvidenceGovernanceAssessments";
DROP INDEX IF EXISTS "IX_AI_LlamaReasoningTraces_EvidenceGovernance";
DROP INDEX IF EXISTS "IX_AI_NumericRecommendationCandidates_EvidenceGovernance";
DROP INDEX IF EXISTS "IX_AI_NumericRecommendationCandidates_SummarySource_Approved";
ALTER TABLE "AI_LlamaReasoningTraces"
    DROP COLUMN IF EXISTS "EvidenceGovernanceVersion",
    DROP COLUMN IF EXISTS "EvidenceQualityScore",
    DROP COLUMN IF EXISTS "PoisoningRiskScore",
    DROP COLUMN IF EXISTS "LlmDerivedEvidenceCount",
    DROP COLUMN IF EXISTS "ReviewEvidenceCount",
    DROP COLUMN IF EXISTS "ReviewEvidenceIncluded",
    DROP COLUMN IF EXISTS "PrimaryEvidenceEligible",
    DROP COLUMN IF EXISTS "EvidenceSourceBreakdownJson",
    DROP COLUMN IF EXISTS "EvidenceGovernanceWarningsJson";
ALTER TABLE "AI_NumericRecommendationCandidates"
    DROP COLUMN IF EXISTS "OperatorSummarySource",
    DROP COLUMN IF EXISTS "OperatorSummaryLlamaTraceId",
    DROP COLUMN IF EXISTS "EngineerAuditSummarySource",
    DROP COLUMN IF EXISTS "EngineerAuditSummaryLlamaTraceId",
    DROP COLUMN IF EXISTS "EvidenceGovernanceStatus",
    DROP COLUMN IF EXISTS "EvidenceQualityScore",
    DROP COLUMN IF EXISTS "PoisoningRiskScore",
    DROP COLUMN IF EXISTS "LlmDerivedEvidenceCount",
    DROP COLUMN IF EXISTS "LlmGeneratedTextApprovedForEvidence",
    DROP COLUMN IF EXISTS "EvidenceGovernanceWarning";
