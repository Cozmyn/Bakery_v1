# Bakery AI Advisor - Second Review Final Delivery

## Summary

This delivery incorporates the second audit feedback and the user's operational clarification:

- P1 -> P2 is strict one-to-one.
- VIS/VIES and P3 are time-window inferred because order is randomized and manual sorting removes products before P3.
- Packaging remains inferred by time + count with no bread-to-box identity.

## Steps delivered

1. Corrected physical-flow identity model.
2. Conservative P3 -> packaging matcher.
3. Strict fine-tuning advice gates.
4. API/UI evidence selection by `cohortFlowWindowId` and server-side maturity state.
5. Explicit data quality, no-advice analytics, and pilot-readiness documentation.

## Final validation in sandbox

Frontend:

- `npm install`: OK
- `npm run typecheck`: OK
- `npm run build`: OK
- `npm run test:ci`: OK, 15 passed / 0 failed

Backend:

- Not executed in this sandbox because `dotnet` is unavailable.

## Remaining must-run checks

Run in a .NET 8 environment:

```bash
cd backend
dotnet build

cd ../backend.Tests
dotnet test
```

Then run migration dry-run on PostgreSQL clone.

## Honest remaining limitations

- P3 and packaging are inferred; no direct product identity exists after P2.
- Packaging mechanical reject value remains null unless a real schema source is added.
- Golden replay tests should be upgraded to execute full service logic against realistic fixtures.
- Pilot should start in shadow-mode with operator review and no automatic production action.
