# DBA Rollback Approval Template

Use this template in the change or incident ticket before running `scripts/db/rollback_migration.sh`.

## Change / incident reference

- Ticket ID:
- Environment:
- Requested by:
- Requested at UTC:

## Migration to roll back

- Migration ID:
- Migration description:
- Applied at UTC:
- Failure symptom:
- User/business impact:

## Backup evidence

- Pre-rollback backup file:
- Backup SHA-256:
- Backup manifest file:
- Restore rehearsal evidence:

## Rollback file

- Rollback file path:
- Rollback file SHA-256:
- Rollback dry-run evidence:

## Risk review

- Expected data loss: none / known / unknown
- New writes since migration: none / known / unknown
- Application rollback attempted first: yes / no
- Reason database rollback is required:

## Approval

- DBA approver name/email:
- Application owner name/email:
- Change manager name/email:
- Approved execution window UTC:
- Communication plan complete: yes / no

## Post-rollback validation checklist

- Backend health green:
- Frontend reachable:
- Login works:
- Core read APIs work:
- Audit write works:
- AI Advisor remains advisory-only:
- Ticket updated with evidence:
