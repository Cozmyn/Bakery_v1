-- Rollback explicit output KPI split. Legacy ProductsPerHour and SellableProductsPerHour remain.
DROP INDEX IF EXISTS "IX_AI_CohortFlowWindows_Product_PackagedSellable";
ALTER TABLE "AI_CohortFlowWindows"
  DROP COLUMN IF EXISTS "ProducedProductsPerHour",
  DROP COLUMN IF EXISTS "P2ConfirmedProductsPerHour",
  DROP COLUMN IF EXISTS "VisInspectedProductsPerHour",
  DROP COLUMN IF EXISTS "PreManualSortSellableProductsPerHour",
  DROP COLUMN IF EXISTS "ManualSortLossEstimate",
  DROP COLUMN IF EXISTS "ManualSortLossPct",
  DROP COLUMN IF EXISTS "InferredP3OutputPerHour",
  DROP COLUMN IF EXISTS "InferredPackagedSellableProductsPerHour";
