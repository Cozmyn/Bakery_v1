# Step 4 - Production Configuration, Secrets, Host, Origin, and TLS Hardening

## Goal

Step 4 closes the production-configuration gap identified in the external reviews: the app should not be able to start in `Production` while still using development defaults, wildcard host settings, insecure origins, default secrets, or password-reset testing behavior.

## Implemented changes

### 1. Fail-fast production validator

Added:

- `backend/Services/ProductionConfigurationValidator.cs`

Called at the top of `Program.cs`, before Redis/database services are connected.

In `Production`, startup now fails if any of these are unsafe:

- missing or non-HTTPS public base URL
- `AllowedHosts="*"`, localhost, or wildcard hosts
- missing, HTTP, localhost, or wildcard `ALLOWED_ORIGINS`
- PostgreSQL connection string with default/placeholder password
- Redis connection string without `password=` or with placeholder password
- JWT issuer/audience left at default local values
- JWT secret missing, too short, or placeholder-like
- secure refresh cookie disabled
- CSRF secure cookie disabled while CSRF is enabled
- password-reset token exposure enabled
- demo seed enabled
- OIDC enabled without HTTPS metadata, Authority, ClientId, and ClientSecret

### 2. Host and public URL configuration

Added/updated:

- `App:PublicBaseUrl` in `backend/appsettings.json`
- `APP_PUBLIC_BASE_URL` in `.env.example`
- `APP_ALLOWED_HOSTS` in `.env.example`
- backend Compose variables for `App__PublicBaseUrl` and `AllowedHosts`

Development defaults remain local. Production must override them.

### 3. Production environment template

Added:

- `.env.production.example`

This file intentionally uses placeholder values. Real deployments must replace every placeholder with customer/site-specific values from a secure secret source.

### 4. Strict production Compose overlay

Added:

- `docker-compose.prod.yml`

This overlay uses Compose required-variable syntax such as `${JWT_SECRET:?Set JWT_SECRET}` so deployments fail early if critical values are missing.

### 5. Forwarded headers and HSTS

Updated:

- `backend/Program.cs`

The API now enables forwarded header processing and HSTS in production. The Caddy TLS proxy still remains the public TLS termination layer.

### 6. Tests added

Added:

- `backend.Tests/ProductionConfigurationValidatorTests.cs`

These tests cover:

- development allowing local defaults
- production blocking wildcard/local/insecure defaults
- production accepting explicit HTTPS/non-default configuration

## Deployment checklist

Before running in production:

1. Copy `.env.production.example` to a secure `.env.production`.
2. Replace all placeholder passwords/secrets.
3. Set `APP_PUBLIC_BASE_URL` to the final HTTPS URL.
4. Set `APP_ALLOWED_HOSTS` to the production hostname(s).
5. Set `ALLOWED_ORIGINS` to the HTTPS frontend origin(s).
6. Set `JWT_ISSUER` and `JWT_AUDIENCE` to production-specific values.
7. Set `JWT_SECRET` to a random secret, preferably 64+ characters.
8. Keep `JWT_REQUIRE_SECURE_REFRESH_COOKIE=true`.
9. Keep `CSRF__REQUIRESECURECOOKIE=true`.
10. Keep `PASSWORDRESET__EXPOSETOKENINDEVELOPMENTRESPONSE=false`.
11. Keep `SEED__ENABLEDEMOSEED=false`.
12. Use a secrets manager or protected deployment variable system for real environments.

## Example command

```bash
docker compose --env-file .env.production \
  -f docker-compose.yml \
  -f docker-compose.prod.yml \
  -f docker-compose.tls.yml \
  --profile tls up -d --build
```

## Still not solved in Step 4

This step does not implement:

- formal secrets-manager integration with Vault/AWS/Azure APIs
- external certificate lifecycle management beyond the provided Caddy profile
- CI/CD secret scanning gates
- full production Kubernetes/Helm manifests
- versioned database migrations

Those belong to later hardening steps.
