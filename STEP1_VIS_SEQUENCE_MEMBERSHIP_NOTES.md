# Step 1 - VIS sequence membership matching

This patch updates the AI Cohort Flow model to match the confirmed physical line behavior:

- P1 -> P2 remains strict one-to-one while product layout is preserved.
- VIS/VIES order can be random, but VIS still carries the same per-run piece sequence numbers when available.
- P3 remains time-window inferred only after manual sorting; no product identity is claimed after VIS/manual sorting.
- Packaging remains time + count inferred only; no bread-to-box identity is claimed.

## Implemented changes

1. VIS matching now uses sequence membership when available.
   - The service builds the validated P1 PieceSeqIndex set.
   - VIS rows are first queried by `PieceSeqIndex IN P1 set`, ignoring physical order.
   - Adjacent VIS rows inside the same delayed time window are excluded when their sequence is outside the P1 set.

2. VIS falls back to delayed time-window matching only when sequence evidence is missing or below threshold.
   - Config: `Advisor:Cohort:VisSequenceCoverageThresholdPct`, default `50`.
   - Fallback adds a data-quality warning and reduces trust through the existing data-quality mechanism.

3. EvidenceJson now exposes:
   - `vis.matching = sequence_membership_random_order` when VIS sequence membership is used.
   - `vis.matching = time_window_inferred_sequence_missing_or_incomplete` when falling back.
   - `vis.sequenceCoveragePct`.
   - operator/audit wording clarifying that VIS order is random but sequence membership is valid evidence.

4. VIS duplicate defect rows are no longer treated as a severe duplicate identity fault.
   - Multiple VIS defect rows for one product are aggregated at product level.
   - They remain visible as audit evidence, but do not by themselves make the cohort partial.

## Tests added

- `Latest20_MatchesVisBySequenceMembership_WhenRandomOrderAndExtraWindowRowsExist`
- `Latest20_FallsBackToVisTimeWindow_WhenVisSequenceNumbersAreMissing`

## Not changed in this step

- P3 remains time-window inferred only.
- Packaging remains time + count inferred only.
- Fine-tuning gates from the prior step remain in place.
- No production-control endpoint, job, recipe write, PLC/SCADA/HMI integration, or automatic setting change was added.
