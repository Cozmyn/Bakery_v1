# IMPORTANT - AI Process Stage Causal Map

This file documents the physical process map that AI Advisor must use. Do not replace it with generic process-correlation logic.

## Accepted stage map

1. **P1 -> Proofer -> P2**
   - The proofer is between P1 and P2.
   - Proofer temperature, proofer humidity if available, proofer time, ambient context, and dough temperature can directly influence product growth observed at P2.
   - These factors are relevant for P1-to-P2 dimensional growth, row/lane dimensional uniformity, and position imbalance.

2. **P2 -> Oven -> VIS/VIES**
   - The oven is after P2 and before VIS.
   - Oven zone temperatures and line speed can influence bake quality and VIS/VIES defects.
   - Do not use oven data as the first explanation for P1/P2 proofing growth; use it mainly for bake/VIS-related defects and post-bake dimensions.

3. **VIS/VIES -> Cooler/Freezer -> P3**
   - Cooler/freezer equipment is after VIS and before P3 when present.
   - Cooler/freezer temperature and line timing can influence stabilized dimensions observed at P3.
   - These factors are relevant for P3 dimensional compliance and handling before packaging.

4. **P3 -> Packaging**
   - Packaging is based on P3Count / ProductsPerBox from masterdata.
   - Packaging weight/giveaway/underweight analysis must not be used to invent upstream causes.

## AI decision rule

Process telemetry is not proof by itself. A process factor can be used as possible root-cause evidence only when:

- real telemetry values exist;
- the factor is out of range or unstable;
- the factor belongs to the physical stage where the observed issue appears;
- the same 10-minute P1-anchored cohort shows actual loss or dimensional variation.

Examples:

- Proofer temperature/time out of range + P1/P2 dimensional growth or row/lane imbalance -> possible proofer root cause.
- Oven zone out of range + elevated VIS defects -> possible oven root cause.
- Cooler/freezer out of range + P3 dimensions out of masterdata -> possible cooler/freezer root cause.

Never claim process causality when telemetry is missing, in range, or physically belongs to a different stage.

The system remains advisory-only and must never change PLC, SCADA, HMI, recipes, temperatures, speeds, proofing time, packaging settings, or machine settings automatically.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
