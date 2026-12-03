# Demo response-ready cohort selection fix

This package keeps the simulator and database evidence safe/advisory-only, but makes the demo UI pick the response-ready seeded learning cohort when no specific cohort is selected.

## Why

The demo seeder already creates mature historical learning evidence for:

- `LINE_SPEED_MPS -> PRODUCED_PRODUCTS_PER_HOUR`
- >= 30 comparable approved cohorts
- a safe draft numeric candidate requiring human approval

However, the live simulator can create newer 10-minute learning rows after startup. The AI learning UI loaded the most recent row by `P1EndUtc`, which could be a live simulator row without enough comparable historical sensitivity evidence. That caused the operator message:

`Not enough historical sensitivity evidence for LINE_SPEED_MPS -> PRODUCED_PRODUCTS_PER_HOUR. Numeric adjustment is blocked.`

## Fix

When no explicit cohort is selected, learning/latest, numeric recommendation generation, and Llama reasoning now prefer the demo-owned response-ready cohort:

- `Source = demo-ai-learning-evidence`
- `RecommendationAllowed = true`
- `ActionReadinessStatus = EvidenceReadyForHumanReviewedNumericRecommendation`

If the user explicitly selects a cohort, that selection is still respected.

## Safety

This does not relax safety gates. The existing hard gates still run before a recommendation is allowed:

- underweight boxes block action;
- P3 dimensional out-of-spec blocks action;
- high manual sort loss blocks packaging optimization;
- high VIS/VIES defect rate blocks packaging optimization;
- model confidence and historical sample checks still run.

The system remains advisory-only and does not write PLC, SCADA, HMI, recipes, machine settings, line speed, temperatures, proofing, oven, cooler/freezer, packaging settings, or production controls.
