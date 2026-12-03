-- 20260514_000006_ai_advisor_practical_feedback.sql
-- Stores exact practical AI Advisor measures, trust rate, and richer specialist feedback.
-- Idempotent for demo databases that already have some of these columns.

ALTER TABLE IF EXISTS "AI_Recommendations"
  ADD COLUMN IF NOT EXISTS "PracticalAdviceAvailable" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "FeedbackAllowed" boolean NOT NULL DEFAULT false,
  ADD COLUMN IF NOT EXISTS "PracticalAdviceReason" varchar(300) NULL,
  ADD COLUMN IF NOT EXISTS "PracticalMeasureJson" jsonb NOT NULL DEFAULT '{}'::jsonb,
  ADD COLUMN IF NOT EXISTS "SuggestedParameter" varchar(120) NULL,
  ADD COLUMN IF NOT EXISTS "CurrentValue" numeric NULL,
  ADD COLUMN IF NOT EXISTS "TargetValue" numeric NULL,
  ADD COLUMN IF NOT EXISTS "MinAllowedValue" numeric NULL,
  ADD COLUMN IF NOT EXISTS "MaxAllowedValue" numeric NULL,
  ADD COLUMN IF NOT EXISTS "MeasureUnit" varchar(30) NULL,
  ADD COLUMN IF NOT EXISTS "TrustRate" numeric NOT NULL DEFAULT 0,
  ADD COLUMN IF NOT EXISTS "TrustLabel" varchar(40) NULL,
  ADD COLUMN IF NOT EXISTS "TrustExplanation" text NULL;

ALTER TABLE IF EXISTS "AI_RecommendationFeedback"
  ADD COLUMN IF NOT EXISTS "FeedbackType" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "FeedbackOutcome" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "SpecialistRole" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "ActionImplemented" boolean NULL,
  ADD COLUMN IF NOT EXISTS "OutcomeSuccess" boolean NULL,
  ADD COLUMN IF NOT EXISTS "OutcomeMetricCode" varchar(80) NULL,
  ADD COLUMN IF NOT EXISTS "ValueBefore" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ValueAfter" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ResultAfterAction" text NULL;

CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_Practical_Feedback_Created"
  ON "AI_Recommendations" ("PracticalAdviceAvailable", "FeedbackAllowed", "RecommendationCreatedAtUtc");

CREATE INDEX IF NOT EXISTS "IX_AI_Recommendations_SuggestedParameter_Created"
  ON "AI_Recommendations" ("SuggestedParameter", "RecommendationCreatedAtUtc");

CREATE INDEX IF NOT EXISTS "IX_AI_RecommendationFeedback_Type_Outcome"
  ON "AI_RecommendationFeedback" ("FeedbackType", "FeedbackOutcome");
