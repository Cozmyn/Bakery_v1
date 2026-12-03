# Security review checklist

Complete this checklist before production deployment and after any major auth/session, deployment, database, or AI Advisor change.

## Authentication and sessions

- [ ] `ASPNETCORE_ENVIRONMENT=Production` in production.
- [ ] `Jwt__Secret` is unique, randomly generated, and at least 32 characters.
- [ ] Refresh cookies require HTTPS in production.
- [ ] CSRF protection is enabled and secure cookies are required in production.
- [ ] Default/demo seed users are disabled in production.
- [ ] Password reset tokens are not exposed in production responses.
- [ ] MFA/OIDC settings are reviewed for the deployment environment.
- [ ] Admin user creation/removal follows the approved process.

## Network and TLS

- [ ] Public access is through HTTPS only.
- [ ] Allowed hosts and allowed origins are exact production hostnames.
- [ ] Metrics and health endpoints are exposed only according to the network/security model.
- [ ] Redis and database ports are not publicly exposed.
- [ ] Proxy/TLS configuration is reviewed before go-live.

## Secrets

- [ ] No `.env.production` file is committed.
- [ ] No secrets are stored in documentation, screenshots, or release evidence.
- [ ] Diagnostics bundles are reviewed before external sharing.
- [ ] Database backup files are encrypted or stored in a protected location.

## Database and migrations

- [ ] A pre-release backup and checksum exist.
- [ ] Restore rehearsal evidence exists for database-changing releases.
- [ ] TimescaleDB validation SQL passes.
- [ ] Retention/compression policies are not enabled unless approved.
- [ ] Rollback uses tested restore/blue-green failback, not ad-hoc destructive SQL.

## AI Advisor boundaries

- [ ] AI Advisor is clearly advisory-only.
- [ ] Human review/signoff workflow is preserved.
- [ ] Missing data and trust boundaries remain visible.
- [ ] No recommendation can directly control equipment or recipes.
- [ ] Audit history is retained according to the approved policy.

## Industrial integration

- [ ] Real hardware adapters are not marked implemented until SDK/hardware validation is complete.
- [ ] Acquisition health/status is visible to operators/engineers.
- [ ] Timestamp, sequence, dropped-frame, and buffer behavior are validated per source.
- [ ] Legal-metrology and food-safety validation boundaries remain documented.
