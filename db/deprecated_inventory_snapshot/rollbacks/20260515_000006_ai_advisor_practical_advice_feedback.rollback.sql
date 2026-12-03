-- Rollback for Step 5 practical advice and specialist feedback persistence.
DROP INDEX IF EXISTS "IX_AI_RecommendationFeedback_Type_FeedbackAt";
DROP INDEX IF EXISTS "IX_AI_RecommendationFeedback_Role_Outcome_FeedbackAt";
DROP INDEX IF EXISTS "IX_AI_Recommendations_SuggestedParameter_Created";
DROP INDEX IF EXISTS "IX_AI_Recommendations_Practical_Feedback_Created";

ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "StoredForLearning";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "OutcomeSuccess";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "ValueAfter";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "ValueBefore";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "OutcomeMetricCode";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "FeedbackOutcome";
ALTER TABLE "AI_RecommendationFeedback" DROP COLUMN IF EXISTS "SpecialistRole";

ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "TrustExplanation";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "TrustLabel";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "TrustRate";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "MeasureUnit";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "MaxAllowedValue";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "MinAllowedValue";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "TargetValue";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "CurrentValue";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "SuggestedParameter";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "PracticalMeasureJson";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "PracticalAdviceReason";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "FeedbackAllowed";
ALTER TABLE "AI_Recommendations" DROP COLUMN IF EXISTS "PracticalAdviceAvailable";
