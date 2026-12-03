-- 20260514_000007_ai_advisor_feedback_learning_flag.rollback.sql

ALTER TABLE IF EXISTS "AI_RecommendationFeedback"
  DROP COLUMN IF EXISTS "StoredForLearning";
