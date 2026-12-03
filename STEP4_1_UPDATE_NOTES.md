# Step 4.1 update - exact practical advice only

This update changes the AI Advisor behavior for demo and user-facing recommendations.

## What changed

- The Advisor now shows recommendations only when it can calculate an exact practical measure from approved product data.
- Generic advice is hidden from the user-facing recommendation cards.
- Each practical recommendation now includes exact values where available, such as:
  - P1/P2/P3 target dimension in mm
  - proofer temperature target and approved range
  - proofer time target and approved range
  - oven zone temperature target and approved range
  - cooler/freezer temperature target and approved range
  - box/package weight target and minimum weight
  - product estimated weight target
- Recommendation wording is written more like a professional bakery technologist: current value, target value, allowed range, expected benefit, and follow-up KPI.
- Specialist feedback is available only for exact practical recommendations.
- If the Advisor cannot calculate an exact measure, it records the item as non-practical/needs-more-evidence and does not show it as useful advice.

## Important behavior

The AI Advisor remains advisory-only. It does not change equipment, PLC, SCADA, HMI, recipes, or production records. A specialist must review and perform any real-world action manually.
