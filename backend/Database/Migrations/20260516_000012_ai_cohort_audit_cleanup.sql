-- AI Cohort Flow audit/value-completeness cleanup.
-- Adds explicit known-loss semantics and preserves versioned packaging match attempts.

ALTER TABLE "AI_CohortFlowWindows"
  ADD COLUMN IF NOT EXISTS "KnownPackagingLossValue" numeric NULL,
  ADD COLUMN IF NOT EXISTS "PackagingLossValueCompleteness" character varying(40) NOT NULL DEFAULT 'unknown';

UPDATE "AI_CohortFlowWindows"
SET "KnownPackagingLossValue" = COALESCE("KnownPackagingLossValue", "NetPackagingLossValue"),
    "PackagingLossValueCompleteness" = CASE
      WHEN "PackagingRejectValue" IS NULL AND "NetPackagingLossValue" IS NOT NULL THEN 'partial_known_components_only'
      WHEN "NetPackagingLossValue" IS NOT NULL THEN 'full'
      ELSE COALESCE(NULLIF("PackagingLossValueCompleteness", ''), 'unknown')
    END;

ALTER TABLE "AI_CohortPackagingMatches"
  ADD COLUMN IF NOT EXISTS "AttemptNo" integer NOT NULL DEFAULT 1,
  ADD COLUMN IF NOT EXISTS "IsCurrent" boolean NOT NULL DEFAULT true,
  ADD COLUMN IF NOT EXISTS "SupersededAtUtc" timestamp with time zone NULL;

WITH ranked AS (
  SELECT "Id",
         ROW_NUMBER() OVER (
           PARTITION BY "CohortFlowWindowId"
           ORDER BY "CreatedAtUtc" DESC, "Id" DESC
         ) AS rn
  FROM "AI_CohortPackagingMatches"
)
UPDATE "AI_CohortPackagingMatches" m
SET "AttemptNo" = r.rn,
    "IsCurrent" = (r.rn = 1),
    "SupersededAtUtc" = CASE WHEN r.rn = 1 THEN NULL ELSE COALESCE(m."SupersededAtUtc", now()) END
FROM ranked r
WHERE m."Id" = r."Id";

DROP INDEX IF EXISTS "UX_AI_CohortPackagingMatches_Cohort";
CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_CohortPackagingMatches_Current"
  ON "AI_CohortPackagingMatches" ("CohortFlowWindowId")
  WHERE "IsCurrent" = true;

CREATE UNIQUE INDEX IF NOT EXISTS "UX_AI_CohortPackagingMatches_Attempt"
  ON "AI_CohortPackagingMatches" ("CohortFlowWindowId", "AttemptNo");

CREATE INDEX IF NOT EXISTS "IX_AI_CohortFlowWindows_Product_KnownPackagingLoss"
  ON "AI_CohortFlowWindows" ("ProductId", "KnownPackagingLossValue", "BucketEndUtc");
