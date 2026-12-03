# Deprecated rollback mirror

Runnable rollback SQL is canonical under `backend/Database/Rollbacks` and should only be used through the DBA-approved rollback procedure.
This folder is intentionally kept free of runnable `*.sql` files so tooling cannot apply a divergent inventory.
Historical SQL that previously lived here is preserved under `db/deprecated_inventory_snapshot/rollbacks` for audit traceability.
