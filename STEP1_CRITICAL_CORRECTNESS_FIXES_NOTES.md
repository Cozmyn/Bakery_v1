# Step 1 - Critical correctness and data-integrity fixes

This step implements the first remediation batch from the independent AI Advisor review. The goal is to remove failure modes that can silently produce wrong cohorts, wrong trust, wrong packaging loss, or duplicate audit rows.

## Implemented fixes

1. **Deduplicated `AI_CohortPackagingMatches` on refresh**
   - Before inserting a packaging-match row for a recalculated cohort, existing rows for the same `CohortFlowWindowId` are removed.
   - Added EF unique index configuration for `AICohortPackagingMatch.CohortFlowWindowId`.
   - Added migration `20260516_000010_ai_cohort_flow_integrity_fixes.sql` to clean duplicate historical rows and enforce one current row per cohort.

2. **Guarded against `PieceSeqIndex = 0` false strict matching**
   - P1 sequence linkage is considered usable only when at least 80% of P1 cohort events have `PieceSeqIndex > 0`.
   - If sequence is not usable, P2/VIS/P3 are not matched by the default zero sequence range.
   - The cohort is marked partial and trust is penalized.

3. **Fixed underweight full-box loss semantics**
   - `UnderweightFullBoxLossKg` now uses `underweight box count * target box weight / 1000` when target exists.
   - This models full-box exposure rather than the actual measured underweight grams.

4. **Removed silent zero for unavailable packaging reject value**
   - `PackagingRejectValue` is now `null` when the schema has no reliable reject-count/value source.
   - `PackagingMatchJson` explicitly documents this data gap.

5. **Made early-signal trust reachable**
   - Trust maturity is now based on the first actual P1 event timestamp in the cohort, not the bucket start timestamp.
   - This allows early-run or partial-window review to be capped as low-trust early signal.

6. **Fixed inferred-P3 throughput inflation**
   - When P3 is inferred by time, `ProductsPerHour` and `SellableProductsPerHour` use the P1 cohort count as the denominator/source count.
   - This avoids inflating sellable output when the inferred P3 window captures pieces from adjacent cohorts.

7. **Stored `MatchingMode` as the weakest flow link**
   - Cohort-level `MatchingMode` now reflects the weakest stage between P3 matching and packaging matching.
   - Example: strict P3 + inferred packaging => cohort matching mode is `Inferred`, not `Strict`.

8. **Operator-facing trust explanation language cleanup**
   - Trust explanation text was converted to English to avoid mixed-language audit trails.

## Tests added or updated

- `Latest20_DoesNotUsePieceSeqZero_AsStrictCohortLink`
- `Latest20_UsesFirstP1Timestamp_ForEarlySignalTrustTier`
- `Latest20_DoesNotInflateThroughput_WhenP3IsInferredAndCapturesMorePieces`
- `Latest20_ReplacesPackagingMatchAuditRow_OnRefresh`
- Updated packaging-loss expected full-box kg from measured underweight weight to target full-box weight.
- Updated matching-mode expectations to reflect weakest-link semantics.

## Validation

Frontend validation completed successfully:

```bash
cd frontend
npm install
npm run typecheck
npm run build
npm run test:ci
```

Result: 8/8 frontend tests passed.

Backend validation could not be executed in this environment because the .NET SDK is not installed (`dotnet: command not found`). The backend test code has been updated but must be run in a .NET 8 environment before production or pilot use.

## Advisory-only boundary

No code was added that writes to PLC, SCADA, HMI, recipes, machines, line speed, temperature, proofing time, packaging settings, or production equipment. All changes remain deterministic analysis and text-only advisory logic.
