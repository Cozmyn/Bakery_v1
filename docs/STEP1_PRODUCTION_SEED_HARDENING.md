# Step 1 - Production Seed Hardening

## Purpose

This step removes the highest-risk production behavior identified in the professional reviews: fixed demo credentials, automatic password resets, and destructive user deletion during startup.

## What changed

- Demo seed logic is now development/demo-only.
- `Production` fails closed if `Seed:EnableDemoSeed` is enabled.
- `Production` fails closed if demo accounts (`admin@local`, `operator@local`) exist in the database.
- Existing users are never reset, reactivated, or deleted by seed logic.
- Empty production databases require a one-time bootstrap admin configured through:
  - `Seed:BootstrapAdminEmail`
  - `Seed:BootstrapAdminPassword`
- The bootstrap admin password must be non-default and at least 14 characters.
- After the first production login, remove `Seed:BootstrapAdminPassword` from the runtime environment.

## Development behavior

In `Development`, the app still creates the demo admin and operator accounts if they are missing, together with demo/reference data. If those accounts already exist, the seed service leaves their password, role, and active state unchanged.

## Production first-start procedure

1. Set `ASPNETCORE_ENVIRONMENT=Production`.
2. Ensure `Seed:EnableDemoSeed=false`.
3. Ensure the database does not contain demo accounts.
4. If the `Users` table is empty, set:
   - `SEED__BOOTSTRAPADMINEMAIL=<real admin email>`
   - `SEED__BOOTSTRAPADMINPASSWORD=<strong temporary password>`
5. Start the backend once.
6. Log in with the bootstrap admin and create named admin/operator accounts.
7. Remove `SEED__BOOTSTRAPADMINPASSWORD` from the runtime environment.
8. Restart and verify startup succeeds without creating or changing users.

## Manual verification checklist

- Start in `Development`: demo users are created only if missing.
- Change the demo admin password, restart in `Development`: password is not reset.
- Add a custom user, restart in `Development`: user is not deleted.
- Start in `Production` with `SEED__ENABLEDEMOSEED=true`: startup fails.
- Start in `Production` with `admin@local` or `operator@local` present: startup fails.
- Start in `Production` with an empty `Users` table and no bootstrap admin variables: startup fails.
- Start in `Production` with a valid bootstrap admin: one admin is created once.
