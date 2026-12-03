# Step 3.1 - Trust rate and specialist feedback update

This update adds a clearer trust/probability-style indicator for AI Advisor recommendations and improves the specialist feedback flow.

## Added

- Visible **Trust rate** for each recommendation.
- Trust labels: **High trust**, **Medium trust**, **Low trust**.
- Trust explanation text for the user.
- Trust rate is shown as an evidence-confidence score, not a guaranteed success probability.
- Specialist feedback choices:
  - Useful advice
  - Not useful
  - False alarm / wrong signal
  - Action done and worked
  - Custom comment
- Feedback is stored in the existing AI recommendation feedback table for future review and tuning.

## Important

The AI Advisor still does not automatically change machines or settings. It provides advice, a trust rate, and stores specialist feedback.
