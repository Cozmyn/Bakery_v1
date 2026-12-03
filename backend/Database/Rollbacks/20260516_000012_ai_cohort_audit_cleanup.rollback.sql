-- Rollback AI Cohort Flow audit/value-completeness cleanup.
-- Note: superseded/current packaging match attempt state is not reconstructed after dropping columns.

DROP INDEX IF EXISTS "IX_AI_CohortFlowWindows_Product_KnownPackagingLoss";
DROP INDEX IF EXISTS "UX_AI_CohortPackagingMatches_Attempt";
DROP INDEX IF EXISTS "UX_AI_CohortPackagingMatches_Current";

CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_CohortPackagingMatches_Cohort"
  ON "AI_CohortPackagingMatches" ("CohortFlowWindowId");

ALTER TABLE "AI_CohortPackagingMatches"
  DROP COLUMN IF EXISTS "SupersededAtUtc",
  DROP COLUMN IF EXISTS "IsCurrent",
  DROP COLUMN IF EXISTS "AttemptNo";

ALTER TABLE "AI_CohortFlowWindows"
  DROP COLUMN IF EXISTS "PackagingLossValueCompleteness",
  DROP COLUMN IF EXISTS "KnownPackagingLossValue";
