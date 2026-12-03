DROP INDEX IF EXISTS "IX_AI_CohortFlowWindows_Product_DominantProblem_BucketEnd";
ALTER TABLE "AI_CohortFlowWindows"
    DROP COLUMN IF EXISTS "DecisionPriorityJson",
    DROP COLUMN IF EXISTS "DominantProblemSummary",
    DROP COLUMN IF EXISTS "DominantProblemCode";
