# Step 3 Extension - Enterprise Auth, MFA, CSRF, TLS, Redis Password

This package stays inside Step 3 and extends secure authentication/session work instead of moving to the next roadmap step.

## Implemented

### Enterprise SSO scaffold

- Added optional OpenID Connect login using ASP.NET Core OpenID Connect middleware.
- Added `/auth/oidc/login` and `/auth/oidc/complete`.
- Added external-user linking by provider/subject and optional controlled auto-provisioning.
- Added environment/config keys under `EnterpriseAuth`.
- Added frontend Enterprise SSO login button controlled by `VITE_ENABLE_ENTERPRISE_SSO=true`.

Native SAML is not fully implemented in this zip because SAML requires a customer identity provider, metadata XML, signing certificates, ACS URL registration, and usually a dedicated SAML library or a SAML-to-OIDC broker. The production path recommended here is either direct OIDC or a SAML-to-OIDC bridge such as the customer's IdP/broker.

### MFA

- Added TOTP-based MFA without a third-party runtime dependency.
- Added MFA challenge flow during login.
- Added authenticated setup/confirm/disable endpoints:
  - `GET /auth/mfa/status`
  - `POST /auth/mfa/setup/start`
  - `POST /auth/mfa/setup/confirm`
  - `POST /auth/mfa/disable`
- Added a frontend Security page for MFA setup and disable.

### Session management UI

- Added Redis-backed session records for refresh-token sessions.
- Access tokens now carry a `sid` session claim.
- Added endpoints:
  - `GET /auth/sessions`
  - `DELETE /auth/sessions/{sessionId}`
- Added frontend page `/sessions` to list and revoke sessions.
- Admin password reset/deactivation now revokes affected user sessions.

### Password reset workflow

- Added password reset request and confirm endpoints:
  - `POST /auth/password-reset/request`
  - `POST /auth/password-reset/confirm`
- Reset tokens are random, single-use, stored hashed in Redis, and expire.
- Password reset revokes all active sessions for the user.
- In Development only, reset tokens can be returned in the API response for local testing.

Production still needs real email/notification delivery integration. Until SMTP/SendGrid/Graph/enterprise messaging is configured, the backend can create and validate reset tokens but cannot deliver them to users automatically.

### CSRF

- Added double-submit CSRF protection middleware.
- Added `GET /auth/csrf` to issue a CSRF token.
- Frontend now sends `X-CSRF-Token` on unsafe requests.
- CSRF cookie is JavaScript-readable by design because this is double-submit protection; refresh tokens remain HttpOnly.

### Redis password

- Redis now starts with `--requirepass` in Compose.
- Backend Redis connection string now includes `password=`.
- Production startup refuses Redis connection strings without `password=`.

### HTTPS/TLS reverse proxy

- Added Caddy TLS reverse-proxy config:
  - `infra/caddy/Caddyfile`
  - `docker-compose.tls.yml`
- Local/staging can use `tls internal`.
- Production should mount real certificates or configure ACME according to the customer environment.

Run with the TLS profile, for example:

```bash
docker compose -f docker-compose.yml -f docker-compose.tls.yml --profile tls up --build
```

## Still not complete without customer/environment inputs

- Native SAML: requires IdP metadata, certificates, ACS registration, and a supported SAML library or broker.
- OIDC production activation: requires real Authority, ClientId, ClientSecret, redirect URI registration, and customer role-mapping rules.
- Password reset delivery: requires an email/notification provider and templates.
- MFA recovery codes/admin recovery process: not implemented yet.
- Backend build/test validation: not executed in this container because the .NET SDK is unavailable.
