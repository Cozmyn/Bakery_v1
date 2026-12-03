# AI Cohort Flow Review Fixes - Pilot Checklist

Use this checklist before any supervised factory pilot.

## 1. Build and migration gate

- [ ] `dotnet build` passes for backend.
- [ ] `dotnet test` passes for backend tests.
- [ ] `npm run typecheck` passes for frontend.
- [ ] `npm run build` passes for frontend.
- [ ] `npm run test:ci` passes for frontend.
- [ ] PostgreSQL migration dry-run passes on a cloned database.
- [ ] Rollback script is verified on the cloned database.

## 2. Advisory-only gate

- [ ] No endpoint writes to PLC, SCADA, HMI, recipes, machines, line speed, temperature, proofing time, packaging settings, or production equipment.
- [ ] Every advice response includes advisory-only and approval-required semantics.
- [ ] UI copy clearly says advice requires human approval.
- [ ] Operators understand that AI output is not an instruction to change production automatically.

## 3. Data-quality gate

- [ ] P1 PieceSeqIndex coverage is monitored.
- [ ] P2 PieceSeqIndex coverage is monitored.
- [ ] VIS/VIES PieceSeqIndex coverage is monitored.
- [ ] P3 PieceSeqIndex / PieceUid linkage quality is monitored.
- [ ] Packaging matching is clearly labeled as inferred time + count.
- [ ] Sequence gaps are flagged.
- [ ] Out-of-order timestamps are flagged.
- [ ] Partial cohorts are not treated as mature.

## 4. Statistical validity gate

- [ ] Low sample sizes produce low trust.
- [ ] Cp/Cpk is computed only from raw observations and valid limits.
- [ ] Benchmarks exclude partial and low-trust cohorts.
- [ ] Best stable cohort is not selected from unstable or low-quality windows.
- [ ] Predictions include low-trust messaging when packaging is incomplete or inferred.

## 5. Operator workflow gate

- [ ] Latest partial and latest mature cohorts are visually distinct.
- [ ] Trust meter is visible and understandable.
- [ ] Packaging inferred matching warning is visible.
- [ ] No-advice reasons are explicit.
- [ ] Expected output after adjustment is shown when advice is available.
- [ ] Masterdata override requires specialist / QA / Production Manager approval.

## 6. Pilot operating procedure

- [ ] Run in shadow mode first: AI advice is observed but not acted upon.
- [ ] Compare AI predictions to the next 2-3 mature cohorts.
- [ ] Track false positives, false negatives, no-advice reasons, and operator feedback.
- [ ] Review underweight risk and legal metrology implications daily.
- [ ] Review data-quality warnings per shift.
- [ ] Stop pilot if AI advice is unclear, unsafe, or repeatedly wrong.
