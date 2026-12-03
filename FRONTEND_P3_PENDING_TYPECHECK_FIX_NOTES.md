# Frontend P3 pending typecheck fix

## Problem

Docker frontend build failed at TypeScript typecheck:

```text
src/pages/aiAdvisor.tsx(819,53): error TS2339: Property 'visCount' does not exist on type 'Cohort'.
```

The P3-pending UI logic referenced `cohort.visCount`, while the older AI Advisor cohort type exposed VIS count as `visTotalCount`.

## Fix

- Added optional `visCount?: number` to the `Cohort` TypeScript type for compatibility with newer backend payloads.
- Updated P3-pending detection to use:

```ts
const observedVisCount = cohort.visTotalCount ?? cohort.visCount ?? 0
const p3Pending = (cohort.p3Count ?? 0) === 0 && observedVisCount > 0
```

This preserves the intended behavior:

- If VIS has observed products but P3 has not received them yet, the UI treats P3 as pending downstream data.
- It does not infer manual-sort loss from missing P3.
- It does not change safety gates, database schema, or simulator behavior.
