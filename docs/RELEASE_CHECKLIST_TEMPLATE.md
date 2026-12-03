# Bakery AI Advisor Release Checklist Template

Release version: ____________________  
Release date UTC: ___________________  
Target environment: _________________  
Release manager: ____________________  
Change ticket: ______________________

## 1. Source and build evidence

- [ ] Release commit SHA recorded.
- [ ] Source archive checksum recorded.
- [ ] Backend restored from clean checkout.
- [ ] Backend built in Release configuration.
- [ ] Backend tests passed.
- [ ] Backend coverage artifact attached.
- [ ] Coverage floor result recorded.
- [ ] AI Advisor golden replay tests passed.
- [ ] Frontend dependencies installed from public npm registry; use `npm ci` when a public package-lock is committed.
- [ ] Frontend security audit passed or risk exception approved.
- [ ] Frontend typecheck passed.
- [ ] Frontend automated/static tests passed.
- [ ] Frontend production build passed.
- [ ] Backend Docker image built.
- [ ] Frontend Docker image built.
- [ ] Image digests recorded.

## 2. Database evidence

- [ ] Production backup completed before migration.
- [ ] Backup checksum recorded.
- [ ] Restore rehearsal completed.
- [ ] Migration dry-run completed against restored production clone.
- [ ] Pending migrations reviewed.
- [ ] Rollback/forward-fix plan reviewed.
- [ ] DBA approval attached.

## 3. Security evidence

- [ ] Production secrets supplied through approved secret store or environment injection.
- [ ] No default JWT secret/issuer/audience.
- [ ] Redis password configured.
- [ ] HTTPS/TLS termination configured.
- [ ] Allowed hosts and allowed origins configured.
- [ ] Demo seed disabled.
- [ ] Production startup validation passed.
- [ ] MFA/SSO/session policy confirmed.
- [ ] Password reset token exposure disabled.

## 4. Deployment evidence

- [ ] Rendered deployment configuration archived.
- [ ] Migrator job completed successfully.
- [ ] Backend started after migration verification.
- [ ] Frontend started successfully.
- [ ] TLS proxy started successfully.
- [ ] Backend smoke check passed.
- [ ] Frontend smoke check passed.
- [ ] Logs inspected for startup errors.
- [ ] Rollback window confirmed.

## 5. Operations evidence

- [ ] Monitoring owner assigned.
- [ ] Alert routing confirmed.
- [ ] On-call/support contact confirmed.
- [ ] Backup schedule confirmed.
- [ ] Restore owner confirmed.
- [ ] Incident response procedure attached.

## 6. Approval

Engineering approver: _______________  
QA approver: ________________________  
DBA approver: _______________________  
Security approver: __________________  
Operations approver: ________________  
Business owner: _____________________

Final approval timestamp UTC: _______

## Step 10 enterprise release evidence

- [ ] Governance release version recorded (`Advisor:ProductionReleaseVersion`).
- [ ] Required sign-offs recorded in `AIGovernanceSignoffs` by named approvers.
- [ ] `/ai-advisor/governance/summary` returns `readyForProductionEnablement=true`.
- [ ] `/audit/integrity` passes for current audit window.
- [ ] GDPR/DPIA template reviewed by customer DPO.
- [ ] Food-safety validation package reviewed by QA / food-safety owner.
- [ ] LLM remains disabled unless JSON schema validation, blocked-language validation, cost tracking, and deterministic fallback are proven in CI.
- [ ] Audit export to append-only storage configured or formally risk-accepted.
