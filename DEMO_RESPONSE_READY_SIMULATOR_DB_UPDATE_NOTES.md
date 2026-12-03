# Demo response-ready simulator / DB update

This update adjusts the demo simulator and demo seed data so the AI Advisor has enough deterministic evidence to produce a useful advisory response during a client demo on a slower laptop.

## What changed

- Added demo-owned response-ready AI learning rows through `DemoProductionSeeder`.
- The seed creates mature, P1-anchored 10-minute cohorts for `BRD-WHT-500`.
- The seed creates more than 30 comparable approved cohorts, so the sensitivity gate for `LINE_SPEED_MPS -> PRODUCED_PRODUCTS_PER_HOUR` can pass.
- The seed creates a current demo cohort with a draft numeric recommendation candidate for line-speed review.
- The seed creates row/position and process-stage feature vectors so the Llama evidence packet is not empty.
- The seed creates a simulation row for the candidate.
- The simulator defaults were softened for laptop demos:
  - fewer planned stops;
  - shorter stop duration;
  - fewer process alert spikes;
  - lower normal defect rate;
  - fewer defect spike periods.

## Safety boundaries

This remains advisory-only.

The update does not write to PLC, SCADA, HMI, recipes, machine settings, line speed settings, proofer settings, oven settings, cooler/freezer settings, packaging settings, or production controls.

All inserted rows are demo-owned with source `demo-ai-learning-evidence` and are refreshed only inside that demo source. Existing live/operator data is not modified.

## Expected demo result

After restarting the stack, the AI Advisor should have:

- a selectable latest approved cohort;
- >=30 comparable historical cohorts;
- a high-confidence sensitivity model for line speed and throughput;
- a draft advisory numeric candidate;
- no underweight, P3 out-of-spec, VIS-defect, or manual-sort hard block for the seeded current cohort.

A small local model can still be rejected if it returns invalid JSON. In that case the deterministic fallback should now include a numeric candidate instead of saying no recommendation was available.
