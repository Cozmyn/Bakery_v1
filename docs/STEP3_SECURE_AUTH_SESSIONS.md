# Step 3 - Secure Auth and Sessions

## Purpose

This step removes browser-persisted access and refresh tokens and hardens the local-auth session flow before deeper enterprise SSO work.

## What changed

### Backend

- `AuthController` now writes the refresh token to an HttpOnly cookie instead of returning it to JavaScript.
- Refresh and logout read the refresh token from the cookie.
- The refresh cookie is:
  - `HttpOnly`
  - `SameSite=Strict`
  - `Secure` automatically in Production
  - scoped to `/auth`
- Refresh tokens are no longer stored in Redis using the raw token as the key. Redis keys now use `SHA-256(refreshToken)`.
- Refresh-token rotation leaves a short-lived rotated-token marker for replay visibility.
- Failed login attempts are tracked in Redis and temporarily locked after repeated failures.
- Admin-created or admin-reset local passwords must meet a minimum complexity policy.

### Frontend

- Access tokens are kept in React memory only.
- Refresh tokens are no longer stored in `localStorage`.
- `localStorage` is cleared of legacy `token`, `refreshToken`, and `role` values on app start.
- API calls use `credentials: 'include'` so the browser can send the HttpOnly refresh cookie to `/auth/refresh` and `/auth/logout`.
- On page reload, the app calls `/auth/refresh` once to restore an in-memory access token from the cookie.

## Configuration

New/updated settings:

```json
"Jwt": {
  "RefreshCookieName": "bakery_refresh",
  "RequireSecureRefreshCookie": false
},
"AuthSecurity": {
  "MaxFailedLoginAttempts": 5,
  "FailedLoginWindowMinutes": 15,
  "LockoutMinutes": 15
}
```

In Production, the backend always emits the refresh cookie with `Secure=true` even when `RequireSecureRefreshCookie=false` is present in a development-oriented config file.

## Deferred items

This step does not yet implement:

- SAML/OIDC SSO
- MFA
- admin session management UI
- refresh-token family revocation UI
- formal CSRF token support
- full enterprise password reset workflow

Those belong in later security/enterprise-readiness work.

## Validation performed in this package

- Frontend `npm run typecheck` passed.
- Frontend `npm run build` passed.
- Static scan confirms the frontend no longer reads/writes `token`, `refreshToken`, or `role` auth values in `localStorage`; only theme preference remains in `localStorage`.

Backend build/tests were not run in this environment because the .NET SDK is not installed.
