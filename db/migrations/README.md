# Deprecated migration mirror

Runnable PostgreSQL migrations are canonical under `backend/Database/Migrations`.
This folder is intentionally kept free of runnable `*.sql` files so tooling cannot apply a divergent inventory.
Historical SQL that previously lived here is preserved under `db/deprecated_inventory_snapshot/migrations` for audit traceability.
