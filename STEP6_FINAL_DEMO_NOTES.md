# Step 6 final demo notes

This package is prepared for the client demo flow.

## What Step 6 finalises

- The AI Advisor page is focused on useful production advice.
- Generic advice is hidden from the main page.
- Recommendations are shown only when the system has exact practical measures.
- Exact values are displayed clearly for dimensions, proofer, oven, cooler/freezer, product weight and box weight.
- Trust rate is shown for each recommendation.
- Specialist feedback is available only for practical recommendations.
- Technical/IT details remain available only under Advanced diagnostics.

## Expected demo flow

1. Start the demo stack.
2. Open the AI Advisor tab.
3. Click Refresh.
4. Use Update benchmarks if needed.
5. Use Create advice.
6. Review only advice with exact values and trust rate.
7. Give specialist feedback after review or after action.

## Important product rule

The AI Advisor is advisory only. It proposes exact measures for a specialist to review. It does not automatically change machine settings.

## Verification included

A lightweight readiness check is included:

```bash
python3 tools/demo_ready_check.py
```

Frontend unit tests were run successfully with:

```bash
cd frontend && npm test
```

Full .NET build could not be run in this environment because .NET is not installed here.
