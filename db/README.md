# Database migration source of truth

The canonical migration inventory for the application is now:

- `backend/Database/Migrations`
- `backend/Database/Rollbacks`

The legacy `db/migrations` and `db/rollbacks` folders are intentionally kept for compatibility with older documentation, but they must not contain live `.sql` migration files. Historical files that used to live there were moved to `db/deprecated_inventory_snapshot` to preserve audit history without letting runtime and DBA tooling operate on different inventories.

Packaging match history must remain versioned/audit-preserving. Do not create rollback or cleanup scripts that delete `AI_CohortPackagingMatches` history.
