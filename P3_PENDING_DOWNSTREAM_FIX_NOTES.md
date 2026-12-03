# P3 pending downstream evidence fix

## Problem

A fresh P1-anchored learning cohort can have valid P1/P2/VIS evidence while the same product flow has not reached P3 yet. The old logic treated `VISCount > 0` and `P3Count = 0` as full VIS-to-P3/manual-sort loss, which produced misleading messages such as:

> High VIS to P3 manual sort loss is dominant; solve sorting/quality loss before packaging target changes.

That is wrong for live/fresh cohorts. Missing P3 before downstream arrival is not a production loss; it is pending downstream evidence.

## Change

`AIHistoricalLearningServices` now distinguishes:

- `P3ArrivalPending` - computed P3 arrival window is still in the future;
- `P3NotObservedYet` - computed P3 window exists but no P3 samples are available;
- `P3WindowMissing` - no reliable P3 arrival window can be computed;
- `P3Observed` - P3 samples exist and downstream metrics can be evaluated.

Manual sort loss, P3 pieces/hour, P3 out-of-spec, packaging boxes, box weights, underweight and giveaway are evaluated only when actual P3 samples are observed.

When P3 is pending/unobserved:

- `ManualSortLossCount = 0`
- `ManualSortLossPct = null`
- `P3ProductsPerHour = null`
- `PackagedProductEquivalent = null`
- packaging completeness status records the P3 evidence status
- evidence JSON explicitly says missing P3 must not be interpreted as loss

## Llama / UI interpretation

`AILlamaReasoningServices` now reports pending P3 as missing downstream evidence, not as a safety or sorting failure. Safety gates treat `ManualSortLossPct = null` as not evaluated/clear, so the fallback wording does not blame manual sorting when P3 has not arrived.

## Safety boundary

The system remains advisory-only. This change does not write to PLC, SCADA, HMI, recipes, machine settings, line settings, proofer settings, oven settings, cooler/freezer settings, packaging settings or production controls.
