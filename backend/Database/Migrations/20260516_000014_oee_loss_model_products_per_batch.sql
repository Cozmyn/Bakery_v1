-- OEE loss model masterdata: products per dough batch for virtual units when a full dough batch is discarded.
ALTER TABLE IF EXISTS "ProductRecipes" ADD COLUMN IF NOT EXISTS "ProductsPerBatch" integer NULL;

COMMENT ON COLUMN "ProductRecipes"."ProductsPerBatch" IS 'Expected sellable/virtual product count from one full dough batch. Used by OEE when a dough batch is discarded before the line.';
