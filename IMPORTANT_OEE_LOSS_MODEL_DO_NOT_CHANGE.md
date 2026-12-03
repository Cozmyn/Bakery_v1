# IMPORTANT — OEE and Production Loss Model (Do Not Change Without Process Approval)

This project uses the accepted 10-minute P1-anchored production model for both AI Advisor and production reports/OEE. Do not reintroduce identity-based downstream logic or time-only packaging logic.

## OEE loss rules

1. P1/P2 are the strict upstream production count.
2. VIS is the same production flow by count/time; VIS defects reduce quality.
3. Manual sorting loss is the difference between VIS cohort count and P3 count. This must be counted as quality loss in OEE because these products were made/inspected but did not reach downstream output.
4. Packaging giveaway is measured from actual box weights above the configured minimum box weight, not from estimated P3 product weight.
5. Underweight boxes are never acceptable. Each underweight box is treated as full-box loss in OEE.
6. If a full dough batch is discarded before the line, OEE uses recipe masterdata `ProductsPerBatch` as virtual lost products. The kg amount is retained for material reporting, but OEE unit loss uses products per batch.

## Required masterdata

- Current recipe ingredients.
- `ProductRecipes.ProductsPerBatch`: expected virtual product count from one full dough batch.
- Product process limits: `PackProductsPerBoxTarget`, `PackAverageWeightMinG`.

## Reporting semantics

- Mix scrap units = discarded batch virtual products.
- Manual sort loss units = VIS count - P3 count when positive.
- Packaging giveaway kg = sum(boxWeight - minimumBoxWeight) for selected full boxes when positive.
- Underweight full-box loss units = underweightBoxCount × ProductsPerBox.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
