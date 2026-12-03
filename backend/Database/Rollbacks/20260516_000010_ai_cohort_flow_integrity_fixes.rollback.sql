-- Rollback for AI Cohort Flow critical integrity index changes.
-- Non-destructive: no packaging-match rows are deleted or restored here.

DROP INDEX IF EXISTS "IX_AI_CohortPackagingMatches_Cohort";
DROP INDEX IF EXISTS "IX_AI_CohortPackagingMatches_Run_Start";
