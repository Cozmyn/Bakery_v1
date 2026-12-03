# Accepted line limitation: 20-minute cohort/count model for VIS, P3, and packaging

## Operator/domain decision

The line model is now intentionally simple and conservative:

- P1 -> P2 is the only strict one-to-one physical alignment.
- VIS/VIES is evaluated as a delayed 20-minute time/count cohort after P2.
- VIS order can shuffle by seconds, but no product loss is expected before VIS.
- P3 is evaluated as a delayed time/count cohort after VIS/manual sorting.
- The difference between VIS count and P3 count is the manual-sort removal estimate when the P3 window is plausible.
- Packaging is inferred by time + count using masterdata products-per-box and paired box weights.

The system no longer tries to solve a physical identity limitation at VIS. It does not require a carried identity mode for VIS and does not invent one-to-one lineage after P2.

## Implementation changes

- Removed VIS carried-identity gating as the default operational model.
- VIS matching mode is now `time_count_cohort_fast_flow`.
- VIS counts are selected by delayed cohort window `[P1Start + P1ToVisDelay, P1End + P1ToVisDelay + VisSearchWindow)`.
- VIS defect rows remain aggregated by distinct `PieceSeqIndex` when present, but only to avoid double-counting multiple defect events for one observed product. This is not treated as a one-to-one lineage claim.
- Fine-tuning gates now require sufficient VIS time/count cohort coverage rather than verified VIS physical identity.
- UI banner now explains the accepted line limitation instead of warning that VIS identity is missing.

## Still advisory-only

No endpoint or service writes PLC, SCADA, HMI, recipes, machine settings, line speed, temperature, proofing time, packaging settings, or other production-control values.

## Remaining caution

P3 and packaging remain inferred. Fine-tuning advice still requires mature evidence, good P3 inference quality, good packaging quality, stable recent cohorts, safe underweight prediction, and human approval.
