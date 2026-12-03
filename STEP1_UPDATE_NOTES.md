# Step 1 update

This version improves the benchmark recalculation flow.

What changed:
- When the user clicks benchmark recalculation, the backend now checks whether usable historical snapshots exist.
- If snapshots are missing or too low quality, it automatically rebuilds historical snapshots first.
- If `force=true`, it rebuilds the historical snapshot inputs before trying benchmarks again.
- The response message is clearer when benchmarks still cannot be created.

Expected result:
- The benchmark recalculation button should no longer stop immediately with `productsRequested: 0` just because low-quality snapshots already exist.
- If benchmarks still show `0`, it means the demo data itself does not yet contain enough usable measurements. That will be handled in Step 2.
