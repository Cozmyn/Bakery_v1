# Bakery AI Advisor - Enterprise user manual

## Audience

Operators, production managers, QA, engineering, maintenance, auditors, and IT administrators.

## Safety boundary

The AI Advisor is advisory-only. It cannot control machines, PLCs, SCADA, HMI, line speed, oven/proofer settings, recipes, or production records. All suggested actions require human review.


## AI Advisor screen layout

The AI Advisor page is intentionally split into simple daily-use information and deeper evidence.

| Area | What it is for | Main users |
|---|---|---|
| Readiness ribbon | Confirms advisory-only mode, AI wording state, machine-control block, governance gate, and selected evidence quality | Everyone |
| Main decision card | Summarizes the current priority, why it matters, what to check, and what not to do | Operators, managers |
| Process-stage causal map | Visualizes P1 -> Proofer -> P2/Oven -> VIS -> Cooler/Freezer -> P3 -> Packaging evidence | Operators, engineers |
| What the AI cannot see | Lists missing/limited inputs that reduce confidence | Everyone |
| Operator view | Normal use: advice/no-advice state, review readiness, advice draft, recent cohorts | Operators, managers |
| Engineer view | Technical evidence: data quality, process context, decision priority, benchmarks, prediction | Engineers, QA |
| Audit view | Step 8 workflow audit, Step 9 pilot, Step 10 governance/signoffs, raw JSON | Auditors, release owners |

Raw JSON should be reviewed in Audit view only. It is not required for normal operator decisions.

## AI Advisor action buttons

| Button | Meaning | Safety note |
|---|---|---|
| Analyze latest 10-minute cohort | Load or create the latest advisory evidence window | Does not control equipment |
| Update completed windows | Refresh completed windows after downstream evidence arrives | Data refresh only |
| Check advice readiness | Check whether selected evidence can support an advice draft | May return safe no-advice |
| Request advice draft | Create a text-only recommendation draft when gates allow | Requires human review |

## Daily operator workflow

1. Open **Live Cockpit** and confirm the active line/run.
2. Review alerts and AI Advisor cards.
3. Treat low-confidence or NeedsMoreEvidence items as inspection/data-quality prompts only.
4. Never treat AI text as automatic process-control instruction.
5. Record feedback after a human-approved action is completed externally.

## QA / process engineer workflow

1. Review deviations and evidence references.
2. Validate root-cause candidates against production records.
3. Reject recommendations that rely on missing evidence.
4. Use feedback forms to improve thresholds and template usefulness.
5. Record pilot/production validation evidence before sign-off.

## Admin / IT workflow

1. Manage users and sessions.
2. Verify audit integrity regularly.
3. Review `/health/ready`, `/metrics`, and dashboard alerts.
4. Record governance sign-offs only after evidence review.
5. Keep production secrets and identity-provider settings outside source control.

## Incident response triggers

- Audit integrity failure.
- Any machine-control language in a recommendation.
- Repeated high rejection rate.
- Critical data-quality issue remaining open.
- Auth/session anomaly.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
