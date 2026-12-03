# Step 6.2 startup hotfix

## Fixed

The backend crashed during demo seed because it wrote workflow audit rows, but the database did not have the `AI_RecommendationWorkflowAudit` table.

This package adds migration:

- `20260514_000008_ai_advisor_workflow_audit_table.sql`

It creates the missing table and indexes safely with `IF NOT EXISTS`.

## Expected result

After rebuilding, startup should apply 8 migrations and the backend should continue past demo seeding.

## Run

```bash
docker compose down
docker compose up --build
```

If you want a completely clean demo database:

```bash
docker compose down -v
docker compose up --build
```
