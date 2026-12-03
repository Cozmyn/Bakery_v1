# Demo AI Advisor array null-safety fix

## Problem

During demo startup, the AI Advisor page could crash with:

```text
TypeError: Cannot read properties of undefined (reading 'length')
```

The page assumed several backend arrays were always present in the readiness response. During demo seeding, schema upgrades, or partial backend responses, some arrays can be omitted or returned as null.

## Fix

`frontend/src/pages/aiAdvisor.tsx` now normalizes all optional array fields with a safe `asArray(...)` helper before using `.length`, `.map(...)`, or `.slice(...)`.

This covers governance, data-contract, prompt policy, benchmark, deviation, root-cause, workflow, pilot, recommendation, and action-result arrays.

## Expected behavior

If a backend section is temporarily missing data, the page shows empty tables/cards or pending states instead of crashing.

The `POST /auth/refresh 401` console entry is still expected before login when no refresh cookie exists.
