# P3 pending and numeric gate wording fix

This update prevents the AI Advisor demo from describing missing downstream P3/packaging evidence as if it were a confirmed manual-sort or packaging problem.

Changes:
- Severe productivity loss no longer sets `blocksPackagingOptimization=true` in the demo learning priority payload.
- Historical priority blocking now returns specific observed-stage reasons instead of the generic `Packaging target/giveaway optimization is blocked...` text.
- Manual-sort blocking requires an observed `ManualSortLossPct` value. Pending P3 arrival remains pending evidence, not loss.
- Llama deterministic fallback wording now says to use currently observed stage evidence and wait for downstream data.
- UI decision priority card now says P3/packaging is pending when no P3 has arrived, and avoids implying packaging loss.

Safety boundary unchanged:
- The system remains advisory-only.
- No PLC/SCADA/HMI/recipe/machine/line-speed/proofer/oven/cooler/freezer/packaging writes are introduced.
- Human approval remains required for any recommendation.
