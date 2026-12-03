# Step 5 update - practical advice database and specialist feedback memory

This update makes the AI Advisor store practical recommendation data directly in the database instead of only keeping it hidden inside evidence JSON. The runnable migration/rollback files are now maintained in the canonical backend database tree; legacy `db/` folders are deprecated audit snapshots only.

## What changed

- Stored exact practical advice fields on each recommendation:
  - practical advice available
  - feedback allowed
  - suggested parameter
  - current value
  - target value
  - minimum allowed value
  - maximum allowed value
  - unit
  - trust rate
  - trust label
  - trust explanation
- Stored specialist feedback in more useful form:
  - specialist role
  - feedback outcome
  - KPI / metric reviewed
  - value before action
  - value after action
  - whether the action worked
  - stored for future learning
- Added database migration:
  - `backend/Database/Migrations/20260515_000006_ai_advisor_practical_advice_feedback.sql`
- Added rollback:
  - `backend/Database/Rollbacks/20260515_000006_ai_advisor_practical_advice_feedback.rollback.sql`
- Updated the AI Advisor page to show the exact measure when available.
- Specialist feedback now records more useful information for future analysis.

## User effect

The AI Advisor should now behave closer to a professional bread technologist assistant:

- show exact values when advice is available
- keep generic advice hidden
- show trust rate
- store specialist judgement for future reference
- store whether the suggested action worked

## Important note

The AI Advisor still does not control machines. It stores advice and feedback only.
