-- 20260514_000008_ai_advisor_workflow_audit_table.rollback.sql
-- Rollback for AI Advisor workflow audit table hotfix.

DROP INDEX IF EXISTS "IX_AI_RecommendationWorkflowAudit_Type_TransitionedAt";
DROP INDEX IF EXISTS "IX_AI_RecommendationWorkflowAudit_Actor_TransitionedAt";
DROP INDEX IF EXISTS "IX_AI_RecommendationWorkflowAudit_Recommendation_TransitionedAt";
DROP TABLE IF EXISTS "AI_RecommendationWorkflowAudit";
