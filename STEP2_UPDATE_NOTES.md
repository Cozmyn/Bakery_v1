# Step 2 update - demo database quality

This package updates the demo dataset so AI Advisor can show realistic benchmark and pilot results.

What changed:
- Demo seed is enabled by default for local/demo use.
- Demo line is aligned to `DEMO-LINE-1`.
- Demo history now has 36, 24 and 12 runs across the three products.
- Demo snapshots are repaired to high quality if old/low-quality snapshots already exist.
- Benchmark-ready metrics now include dimensions, product weight, box weight, proofer, oven, cooler, freezer, dough and water temperature.
- Demo pilot evidence now includes at least 24 reviewed recommendations with feedback and outcomes.
- The demo pilot line filter is empty by default, so demo recommendations are not hidden by a line mismatch.

How to use:
1. Rebuild and restart the app.
2. Log in as usual.
3. Run benchmark recalculation again.

If you already have an old database volume and still see old results, recreate the database volume once for a clean demo dataset.
