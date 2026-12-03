-- Step 5: persist exact practical advice, trust rate, and specialist feedback details.
-- Safe to run repeatedly on existing demo databases.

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

CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Practical_Feedback_Created" ON "AI_Recommendations" ("PracticalAdviceAvailable", "FeedbackAllowed", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_SuggestedParameter_Created" ON "AI_Recommendations" ("SuggestedParameter", "RecommendationCreatedAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Role_Outcome_FeedbackAt" ON "AI_RecommendationFeedback" ("SpecialistRole", "FeedbackOutcome", "FeedbackAtUtc");
CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Type_FeedbackAt" ON "AI_RecommendationFeedback" ("FeedbackType", "FeedbackAtUtc");
