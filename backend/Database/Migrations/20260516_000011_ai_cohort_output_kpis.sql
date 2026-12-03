-- Split AI cohort output/sellable KPIs so downstream inferred output is not confused with final packed output.

ALTER TABLE "AI_CohortFlowWindows"
  ADD COLUMN IF NOT EXISTS "ProducedProductsPerHour" numeric NULL,
  ADD COLUMN IF NOT EXISTS "P2ConfirmedProductsPerHour" numeric NULL,
  ADD COLUMN IF NOT EXISTS "VisInspectedProductsPerHour" numeric NULL,
  ADD COLUMN IF NOT EXISTS "PreManualSortSellableProductsPerHour" numeric NULL,
  ADD COLUMN IF NOT EXISTS "ManualSortLossEstimate" integer NULL,
  ADD COLUMN IF NOT EXISTS "ManualSortLossPct" numeric NULL,
  ADD COLUMN IF NOT EXISTS "InferredP3OutputPerHour" numeric NULL,
  ADD COLUMN IF NOT EXISTS "InferredPackagedSellableProductsPerHour" numeric NULL;

UPDATE "AI_CohortFlowWindows"
SET
  "ProducedProductsPerHour" = COALESCE("ProducedProductsPerHour", "ProductsPerHour"),
  "PreManualSortSellableProductsPerHour" = COALESCE("PreManualSortSellableProductsPerHour", "SellableProductsPerHour")
WHERE "ProducedProductsPerHour" IS NULL OR "PreManualSortSellableProductsPerHour" IS NULL;

CREATE INDEX IF NOT EXISTS "IX_AI_CohortFlowWindows_Product_PackagedSellable"
  ON "AI_CohortFlowWindows" ("ProductId", "InferredPackagedSellableProductsPerHour", "BucketEndUtc");
