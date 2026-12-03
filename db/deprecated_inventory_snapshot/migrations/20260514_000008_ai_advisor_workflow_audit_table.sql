-- 20260514_000008_ai_advisor_workflow_audit_table.sql
-- Hotfix: create the workflow audit table required by AI Advisor demo seeding and feedback workflow.
-- Idempotent for existing demo databases.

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

CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Recommendation_TransitionedAt"
  ON "AI_RecommendationWorkflowAudit" ("RecommendationId", "TransitionedAtUtc");

CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Actor_TransitionedAt"
  ON "AI_RecommendationWorkflowAudit" ("Actor", "TransitionedAtUtc");

CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationWorkflowAudit_Type_TransitionedAt"
  ON "AI_RecommendationWorkflowAudit" ("TransitionType", "TransitionedAtUtc");
