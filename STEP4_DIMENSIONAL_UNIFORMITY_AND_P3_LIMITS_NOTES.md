# Step 4 — Dimensional Uniformity and P3 Masterdata Limits

Implemented the user-confirmed requirement that row/lane dimensional uniformity at P1/P2 must be evaluated together with the 20-minute yield/packaging cohort.

Key points:
- Row/lane balance now treats dimensions/volume as the primary signal, not estimated weight.
- P3 out-of-spec count is based on masterdata dimensional tolerances only; estimated weight is not used because density can be wrong.
- EvidenceJson now includes P3 dimensional compliance and P3 dimensional masterdata limits.
- Alerts now surface row/lane dimensional imbalance and P3 dimensional out-of-masterdata conditions.
- Added root/docs guardrails so future reviews do not remove this logic.

Backend build/tests were not run in this environment because dotnet is unavailable.
