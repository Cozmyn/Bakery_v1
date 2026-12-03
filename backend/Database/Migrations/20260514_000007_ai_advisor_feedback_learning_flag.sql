-- 20260514_000007_ai_advisor_feedback_learning_flag.sql
-- Hotfix: add the feedback learning flag used by the AI Advisor feedback model and demo seeder.
-- This is required for existing demo databases where migration 000006 was already applied.

ALTER TABLE IF EXISTS "AI_RecommendationFeedback"
  ADD COLUMN IF NOT EXISTS "StoredForLearning" boolean NOT NULL DEFAULT true;
