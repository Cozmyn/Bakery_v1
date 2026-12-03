# Step 1 redo - corrected physical flow identity model

This step replaces the previous assumption that VIS/VIES and P3 can be matched strictly to the P1 cohort by `PieceSeqIndex`.

## Operational clarification implemented

The real line behavior is:

- P1 -> P2 preserves product layout, so one-to-one physical alignment is valid.
- VIS/VIES receives the downstream flow in randomized order, so it must be matched by time window, not physical layout.
- Manual sorting happens immediately after VIS/VIES, so not every product reaches P3.
- P3 is therefore a downstream observed subset/output and must be matched by time window, not by P1 sequence or PieceUid.
- Packaging remains inferred by time + count because there is no bread-to-box identity.

## Backend changes

- P2 matching remains strict using the exact validated P1 `PieceSeqIndex` set.
- VIS/VIES matching is now a configurable delayed time window:
  - `Advisor:Cohort:P1ToVisDelayMinutes`, default `7`
  - `Advisor:Cohort:VisSearchWindowMinutes`, default `10`
- P3 matching is always time-window inferred when data is present.
- PieceUid/PieceLink are no longer used to claim P3 identity because P3 order is randomized and products can be removed by manual sorting.
- `ProductsPerHour` remains anchored to the P1 20-minute cohort window.
- P3 observed throughput is exposed as informational downstream output in `EvidenceJson`.
- `Completeness` no longer requires P3 count to equal P1 count.
- `TrustExplanation` now states that only P1->P2 is strict and VIS/P3 are inferred by time windows.
- `EvidenceJson.stageMatching` explicitly documents the per-stage linkage model.

## Tests updated

- `Latest20_CreatesPhysicalCohort_MapsP2Strict_AndVisP3ByTime`
- `Latest20_DoesNotUsePieceUidOrPieceLink_ForP3AfterManualSorting`
- `Latest20_UsesExactP1PieceSeqSet_ForP2Only_AndTimeWindowForP3`
- `Latest20_AggregatesMultipleVisDefectRows_PerPhysicalProduct`
- `Latest20_CollapsesDuplicateSequenceRows_AndPenalizesDataQuality`

## Remaining work

The next step should focus on conservative packaging matching:

- one-to-one load/weight pairing;
- weights-only and load-only partial states;
- ambiguous/unpaired load/weight evidence;
- packaging quality score;
- stronger advice gates when packaging evidence is weak.
