# Process Stage Causal Map - Implementation Notes

This update adds explicit stage-specific process context to AI Cohort Flow.

## Physical map implemented

- **P1 -> Proofer -> P2**: proofer temperature, proofer time, dough temperature, and ambient context can influence P2 dimensional growth and P1/P2 row-lane uniformity.
- **P2 -> Oven -> VIS/VIES**: oven zone temperatures and line speed can influence bake quality and VIS/VIES defects.
- **VIS/VIES -> Cooler/Freezer -> P3**: cooler/freezer temperature and timing can influence P3 dimensional compliance/stabilization.
- **P3 -> Packaging**: packaging remains count-based from P3Count / ProductsPerBox and is not used to invent upstream causes.

## AI rule

Telemetry is only possible root-cause context when it is:

1. Real telemetry in the same cohort process window.
2. Out of range or unstable.
3. Physically located before the affected station.
4. Aligned with observed loss or dimensional variation in that stage.

The AI remains advisory-only and must never change line settings automatically.
