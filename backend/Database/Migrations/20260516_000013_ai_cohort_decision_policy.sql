-- Adds explicit AI Advisor decision-priority fields for the accepted 20-minute count-based line model.
ALTER TABLE "AI_CohortFlowWindows"
    ADD COLUMN IF NOT EXISTS "DominantProblemCode" character varying(80) NULL,
    ADD COLUMN IF NOT EXISTS "DominantProblemSummary" character varying(220) NULL,
    ADD COLUMN IF NOT EXISTS "DecisionPriorityJson" jsonb NOT NULL DEFAULT '{}'::jsonb;

CREATE INDEX IF NOT EXISTS "IX_AI_CohortFlowWindows_Product_DominantProblem_BucketEnd"
    ON "AI_CohortFlowWindows" ("ProductId", "DominantProblemCode", "BucketEndUtc");
