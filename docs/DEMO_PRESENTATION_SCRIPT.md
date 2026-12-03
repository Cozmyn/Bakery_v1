# Bakery AI Advisor Demo Presentation Script

Use this flow for a 20-30 minute client demonstration.

## 1. Positioning

Open `https://localhost:6443` and point out the banner:

> CLIENT DEMO - ISOLATED FROM PRODUCTION

Explain that the demo stack uses separate Docker volumes, ports, cookies, database, Redis, and environment settings.

## 2. Login and roles

Login as admin:

```text
admin@local / Admin
```

Show role-based access:

- Admin can access Products, Users, Audit, and Security & Sessions.
- Operator can use line-side workflow without admin screens.

## 3. Live cockpit

Run:

```bash
./scripts/demo/start_demo_simulator.sh
```

Open the Live page. Show:

- current run
- selected product
- batch timeline
- live telemetry
- measurement and defect flow
- operator actions such as downtime and batch events

## 4. Analytics and OEE

Open Analytics and OEE. Explain that these views use the same event model as the live line and can be validated against simulator-generated data.

## 5. AI Advisor

Open AI Advisor. Explain the safety posture:

- advisory-only
- does not control PLC, SCADA, HMI, recipe, oven, proofer, or line speed
- recommendations require evidence and confidence gates
- unsafe machine-control language is blocked
- human review remains required for risk-bearing actions

## 6. Security and sessions

Open Security & Sessions. Show:

- current session
- session revocation
- MFA setup path
- CSRF-protected cookie session model

## 7. Audit and governance

Open Audit and AI Advisor governance pages. Explain:

- audit trail
- tamper-evidence support
- governance sign-off model
- validation evidence records

## 8. Close with deployment path

Explain the difference between demo, pilot, and production:

- Demo: isolated stack for presentation and workshop testing.
- Pilot: customer-specific OIDC/SAML, real TLS, staging/prod secrets, DBA migration rehearsal, QA validation.
- Production: signed release checklist, monitoring, backup/restore evidence, penetration test, customer governance approval.

## Realistic AI Advisor demo flow

1. Start the isolated demo stack with `./scripts/demo/demo_up.sh`.
2. Confirm the banner says `CLIENT DEMO - ISOLATED FROM PRODUCTION`.
3. Login as `admin@local / Admin`.
4. Open **Products** and show three bread SKUs:
   - `BRD-WHT-500` has many historical runs.
   - `BRD-RYE-750` has a medium amount of history.
   - `BRD-BAG-350` is intentionally a newer SKU with limited history.
5. Open **Live** and show P1/P2/P3 behavior:
   - P2 dimensions are larger than P1 after proofing.
   - P3 is slightly smaller than P2 after bake/freeze.
6. Open **AI Advisor** and compare baseline confidence by product.
7. To make alerts easier to show, temporarily set `DEMOSIMULATOR__DIMENSIONDRIFTHEIGHTOFFSETMM=5` in `.env.demo`, restart the demo, and rerun the simulator.
8. Reset `DEMOSIMULATOR__DIMENSIONDRIFTHEIGHTOFFSETMM=0` before a realistic production-like demo.
