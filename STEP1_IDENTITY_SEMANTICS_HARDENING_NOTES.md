# Superseded note — do not use identity-semantics model for VIS on this line

This earlier step has been superseded by the accepted line model.

The current and approved logic is documented in:

- `IMPORTANT_AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`
- `docs/AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`

## Current approved rule

- P1 → P2: strict one-to-one.
- VIS/VIES: same 20-minute cohort by count/time after P2; order may be shuffled by seconds; do not require carried identity for the current line.
- P3: count/time after VIS/manual sorting; products may be removed.
- Packaging: count-based from `P3Count / ProductsPerBox`.

Do not reintroduce `VisIdentityMode`, `CarriedPieceSeqVerified`, or VIS carried-identity requirements unless the physical line and data contract are changed and approved by process engineering/QA.
