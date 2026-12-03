# Step 4 - Output / sellable KPI split

Implemented explicit output KPI fields so operators do not interpret upstream P1 production as final sellable output after manual sorting.

Rules preserved:
- P1 -> P2 remains strict one-to-one.
- VIS/VIES uses sequence membership when available; otherwise delayed time fallback.
- P3 remains time-window inferred after manual sorting.
- Packaging remains time + count inferred with load/weight pairing; no bread-to-box identity is claimed.

New DB fields on AI_CohortFlowWindows:
- ProducedProductsPerHour
- P2ConfirmedProductsPerHour
- VisInspectedProductsPerHour
- PreManualSortSellableProductsPerHour
- ManualSortLossEstimate
- ManualSortLossPct
- InferredP3OutputPerHour
- InferredPackagedSellableProductsPerHour

The legacy ProductsPerHour and SellableProductsPerHour fields remain for compatibility. SellableProductsPerHour now uses the most downstream available estimate, while EvidenceJson.output contains the full interpretation and warning that final sellable output is inferred downstream.

Frontend changes:
- Added Output / sellable breakdown panel.
- Replaced packaging selectedWeights count with backend pairs count.
- Renamed history column to packaged sellable/hour.
