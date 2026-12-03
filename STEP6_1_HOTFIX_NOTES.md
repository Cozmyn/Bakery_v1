# Step 6.1 hotfix

Fixed the startup error:

`column "StoredForLearning" of relation "AI_RecommendationFeedback" does not exist`

What changed:
- Added database migration `20260514_000007_ai_advisor_feedback_learning_flag.sql`.
- The migration adds the missing `StoredForLearning` column used by the AI Advisor feedback model.
- Added rollback for the same migration.

After applying this ZIP, restart the demo with rebuild so the db migrator applies 7 migrations instead of 6.
