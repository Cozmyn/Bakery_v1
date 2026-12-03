# Step 1 - Cohort identity P0 fixes

This step addresses the second external review finding that the AI cohort engine still treated the P1 physical cohort as a `PieceSeqIndex` min/max range.

## Implemented

- Replaced strict downstream matching by `seqStart <= PieceSeqIndex <= seqEnd` with exact P1 `PieceSeqIndex` set matching.
- P2 and P3 strict datasets are now restricted to the distinct validated P1 sequence set.
- P1/P2/P3 duplicate `PieceSeqIndex` rows are collapsed before product-level metrics are calculated.
- Duplicate P1/P2/P3 sequence rows are recorded as data-quality warnings and penalize trust/partial status.
- P1 sequence gaps no longer cause downstream range contamination; downstream events inside the gap are excluded.
- VIS/VIES defect counts are now aggregated at product level by distinct `PieceSeqIndex`, so one bread with multiple defect event rows counts as one defective product.
- Evidence JSON now discloses product-level VIS aggregation and exact P1 sequence-set matching.
- PieceLink P1 -> P3 matching now requires `FromPoint == P1`, `ToPoint == P3`, and confidence >= 0.50.

## Tests added

- `Latest20_UsesExactP1PieceSeqSet_NotMinMaxRange`
- `Latest20_AggregatesMultipleVisDefectRows_PerPhysicalProduct`
- `Latest20_CollapsesDuplicateSequenceRows_AndPenalizesDataQuality`

## Validation in this sandbox

- Frontend `npm install`: OK
- Frontend `npm run typecheck`: OK
- Frontend `npm run build`: OK
- Frontend `npm run test:ci`: OK, 11 passed
- Backend `dotnet build` / `dotnet test`: not run because the sandbox does not have the .NET SDK installed.

## Remaining risk

Packaging matching is still intentionally inferred by time/count and remains scheduled for the next step. This step only fixes physical cohort identity through P1/P2/VIS/P3 sequence matching and VIS product-level aggregation.
