# AI Advisor UI guide

## Purpose

This guide describes the current AI Advisor page after the frontend layout update. It is intended to keep operators, engineers, auditors, and future developers aligned with what the UI actually shows.

## Safety boundary shown in the UI

The AI Advisor is advisory-only. The UI must make this visible before any recommendation detail:

- no machine control,
- no PLC / SCADA / HMI writes,
- no automatic recipe or setting changes,
- human approval required for any operational follow-up,
- external/manual implementation only.

## Page structure

### 1. Readiness ribbon

The readiness ribbon is the first high-level trust summary. It should show:

| Item | Meaning |
|---|---|
| Control mode | Advisory only |
| AI wording | Whether deterministic text or configured LLM wording is being used |
| Machine control | Whether machine-control language is blocked by policy |
| Governance gate | Step 10 production-release state |
| Selected evidence | Whether the currently selected cohort is mature/trustworthy enough |

The ribbon uses `GET /ai-advisor/readiness` and selected cohort information. It must not imply that production enablement is approved by the UI alone.

### 2. Main decision card

The main decision card answers the first operator question: what should I pay attention to now?

It should summarize:

- main production priority,
- reason / evidence summary,
- human check to perform,
- explicit do-not-do safety note,
- confidence/trust where available.

This card is not a command. It is an investigation aid.

### 3. Process-stage causal map

The process-stage causal map is a visual summary of the production flow:

`P1 dough -> Proofer -> P2/Oven -> VIS -> Cooler/Freezer -> P3 weight -> Packaging`

The map highlights likely affected stages using existing cohort, decision-priority, and process-context evidence. A highlighted stage is not proof of root cause. It only shows where the available evidence points.

### 4. What the AI cannot see

This card lists important missing or limited inputs. It should remain visible near the top because missing inputs directly limit AI confidence.

Typical unavailable or limited inputs:

| Missing input | Why it matters |
|---|---|
| Material lot | Cannot separate raw-material issue from process issue |
| Operator identity | Cannot compare by operator/shift responsibility |
| PLC / SCADA / HMI fault codes | Cannot confirm equipment fault causes |
| Checkweigher evidence | Cannot prove per-piece or legal-metrology compliance |
| Water temperature | Cannot explain dough-temperature or hydration variation |
| Equipment state | Cannot prove whether equipment mode/state caused the issue |

### 5. Operator view

Use Operator view for normal daily use. It contains:

- selected evidence summary,
- alerts,
- no-advice explanation when the system blocks advice,
- advice readiness review,
- advice draft when available,
- recent cohort history.

Operator view should avoid raw JSON and excessive technical explanation.

### 6. Engineer view

Use Engineer view to understand the evidence behind the decision. It contains:

- data quality,
- process and environment context,
- decision priority detail,
- output breakdown,
- row/lane balance,
- packaging match,
- benchmark and prediction cards.

Engineer view may contain more technical wording, but it must still preserve advisory-only language.

### 7. Audit view

Use Audit view for governance, traceability, and release review. It contains:

- Step 8 recommendation workflow audit,
- Step 9 controlled expert pilot summary,
- Step 10 production governance gate,
- governance signoffs,
- raw JSON evidence.

Raw JSON belongs here, not in the default operator flow.

## Current action buttons

| Button | Meaning |
|---|---|
| Analyze latest 10-minute cohort | Create or load the latest advisory evidence window |
| Update completed windows | Refresh windows after downstream P3/packaging evidence arrives |
| Check advice readiness | Verify whether selected evidence is safe enough for an advice draft |
| Request advice draft | Create a text-only advice draft when gates allow it |

Avoid labels such as "apply", "optimize automatically", or "change setting" unless the action is truly external/manual and human-approved.

## Empty and no-advice states

A no-advice state is a valid safe result. The UI should clearly explain whether advice is blocked because of:

- immature cohort,
- missing downstream evidence,
- weak benchmark,
- missing data domain,
- restricted causal claim,
- policy gate,
- governance gate.

The user should understand the next safe step: wait for mature data, review missing inputs, or use the evidence for human investigation only.

## What the UI must not claim

The UI must not claim:

- exact material-lot cause without material-lot data,
- operator-specific cause without operator identity,
- PLC/equipment fault cause without fault-code data,
- legal-metrology compliance without approved weighing and calibration evidence,
- automatic machine optimization,
- automatic implementation of AI advice.

Current AI learning base: 10-minute P1-anchored cohorts. Legacy 20-minute analytics/reporting buckets may remain for historical dashboards, but AI learning and numeric recommendations must use the P1-anchored 10-minute flow model.
