# Demo AI Advisor workflow policy null-safety fix

## Issue

The AI Advisor page could render the fallback card with:

```text
Cannot read properties of undefined (reading 'actorTimestampRule')
```

This happened when the backend response had `workflowAuditSummary` but did not include the nested `policy` object yet, or when the response was still being populated during demo startup.

## Fix

`frontend/src/pages/aiAdvisor.tsx` now normalizes the workflow audit policy before rendering:

- missing `workflowAuditSummary.policy` now displays a pending/loading message
- `actorTimestampRule` and `implementationRule` are no longer read from an undefined object
- the nearby pilot summary metrics/rates/policy are also defaulted defensively

This keeps the AI Advisor page usable while backend demo data is still loading or partially populated.

## Browser note

After rebuilding, use `Ctrl + F5` or clear site data for `https://localhost:6443` to avoid loading an older JavaScript bundle from cache.
