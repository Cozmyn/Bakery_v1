-- AI Cohort Flow critical integrity fixes. Non-destructive.
-- IMPORTANT: do not delete historical packaging-match attempts.
-- Versioning/current-row handling is introduced by migration 000012.
-- This migration keeps all rows and only ensures helpful non-unique lookup indexes.

DROP INDEX IF EXISTS "UX_AI_CohortPackagingMatches_Cohort";
DROP INDEX IF EXISTS "IX_AI_CohortPackagingMatches_Cohort";
CREATE INDEX IF NOT EXISTS "IX_AI_CohortPackagingMatches_Cohort"
  ON "AI_CohortPackagingMatches" ("CohortFlowWindowId");

CREATE INDEX IF NOT EXISTS "IX_AI_CohortPackagingMatches_Run_Start"
  ON "AI_CohortPackagingMatches" ("RunId", "EstimatedPackagingStartUtc");
