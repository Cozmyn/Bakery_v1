# Step 6.3 - Advice flow hotfix

This hotfix fixes the situation where the page shows many open signals but no advice.

## What changed

- The **Create exact advice** button now runs the full flow automatically:
  1. score root-cause candidates
  2. generate exact practical recommendations
- The flow now processes up to 150 signals by default instead of only 50.
- The backend allows up to 250 deviations per request.
- The page text now explains that exact advice requires product targets and approved process ranges.

## Why this was needed

The page had 106 open signals, but 0 root-cause candidates and 0 recommendations. The old button only tried to create recommendations. It did not automatically score causes first, so it could return no advice even though signals existed.

## Expected result

After rebuild, press **Create exact advice**. If exact product/process values exist, recommendation cards should appear with:

- exact target value
- allowed range
- trust rate
- professional explanation
- feedback buttons

Generic advice remains hidden.
