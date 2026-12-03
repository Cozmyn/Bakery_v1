# OEE Production Loss Implementation Notes

This update aligns OEE and non-AI production reports with the accepted line model.

## Implemented rules

- Manual sorting loss is counted as `VISCount - P3Count` when positive and is included in downstream OEE quality loss.
- Packaging giveaway is measured from actual box weights above `PackAverageWeightMinG`, not from estimated P3 product weight.
- Underweight boxes are counted as full-box loss: `underweightBoxCount * PackProductsPerBoxTarget`.
- Discarded dough batches use `ProductRecipes.ProductsPerBatch` as virtual lost products for OEE. Recipe kg remains stored for material reporting.
- OEE/report payloads now expose manual sort loss, packaging giveaway, and underweight full-box loss in `oee.totals.extras` and run report `waste`.

## Required masterdata

- Product recipe must include `ProductsPerBatch`.
- Product process limits must include `PackProductsPerBoxTarget` and `PackAverageWeightMinG`.

## Safety rule

Do not use estimated product density to calculate packaging giveaway. Use actual box weights and the minimum box weight limit.
