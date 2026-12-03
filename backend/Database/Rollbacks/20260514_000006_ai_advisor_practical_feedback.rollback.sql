-- 20260514_000006_ai_advisor_practical_feedback.rollback.sql
-- Rollback for practical AI Advisor advice and specialist feedback storage.

DROP INDEX IF EXISTS "IX_AI_RecommendationFeedback_Type_Outcome";
DROP INDEX IF EXISTS "IX_AI_Recommendations_SuggestedParameter_Created";
DROP INDEX IF EXISTS "IX_AI_Recommendations_Practical_Feedback_Created";

ALTER TABLE IF EXISTS "AI_RecommendationFeedback"
  DROP COLUMN IF EXISTS "ResultAfterAction",
  DROP COLUMN IF EXISTS "ValueAfter",
  DROP COLUMN IF EXISTS "ValueBefore",
  DROP COLUMN IF EXISTS "OutcomeMetricCode",
  DROP COLUMN IF EXISTS "OutcomeSuccess",
  DROP COLUMN IF EXISTS "ActionImplemented",
  DROP COLUMN IF EXISTS "SpecialistRole",
  DROP COLUMN IF EXISTS "FeedbackOutcome",
  DROP COLUMN IF EXISTS "FeedbackType";

ALTER TABLE IF EXISTS "AI_Recommendations"
  DROP COLUMN IF EXISTS "TrustExplanation",
  DROP COLUMN IF EXISTS "TrustLabel",
  DROP COLUMN IF EXISTS "TrustRate",
  DROP COLUMN IF EXISTS "MeasureUnit",
  DROP COLUMN IF EXISTS "MaxAllowedValue",
  DROP COLUMN IF EXISTS "MinAllowedValue",
  DROP COLUMN IF EXISTS "TargetValue",
  DROP COLUMN IF EXISTS "CurrentValue",
  DROP COLUMN IF EXISTS "SuggestedParameter",
  DROP COLUMN IF EXISTS "PracticalMeasureJson",
  DROP COLUMN IF EXISTS "PracticalAdviceReason",
  DROP COLUMN IF EXISTS "FeedbackAllowed",
  DROP COLUMN IF EXISTS "PracticalAdviceAvailable";
