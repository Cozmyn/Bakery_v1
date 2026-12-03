# Step 2 - Production Frontend and Docker Baseline

Date: 2026-05-14
Base package: Step 1 production seed hardening

## Purpose

Replace the frontend development-server container with a production static web container and improve the Docker Compose runtime baseline.

## Changes

### Frontend Docker image

`frontend/Dockerfile` is now a multi-stage production build:

1. `node:22-bookworm` build stage
   - copies `package.json`, `package-lock.json`, and `.npmrc`
   - runs `npm install --no-audit --no-fund`
   - runs `npm run build`
2. `nginx:1.27-alpine` runtime stage
   - copies only `dist/` into `/usr/share/nginx/html`
   - serves static files on container port `8080`
   - runs as the non-root `nginx` user
   - includes a Docker `HEALTHCHECK` against `/healthz`

### Nginx runtime config

Added `frontend/nginx.conf` with:

- SPA fallback to `index.html`
- `/healthz` endpoint returning `200 ok`
- gzip compression
- immutable caching for `/assets/`
- no-cache policy for the SPA shell
- security headers:
  - `X-Content-Type-Options: nosniff`
  - `X-Frame-Options: DENY`
  - `Referrer-Policy: strict-origin-when-cross-origin`
  - `Permissions-Policy`
  - baseline `Content-Security-Policy`

### Docker Compose

Updated `docker-compose.yml`:

- added `restart: unless-stopped` to `db`, `redis`, and `frontend`
- frontend now maps host `5173` to container `8080`
- frontend build arg uses `${VITE_API_BASE_URL:-http://localhost:8081}`
- added frontend Compose healthcheck

### Dependency-audit visibility

`frontend/.npmrc` no longer disables audit globally. The Docker build still uses `--no-audit` to avoid network-dependent audit checks during image construction; CI should run audit explicitly in a later step.

## Operator impact

Local access remains:

- Frontend: `http://localhost:5173`
- Backend API/Swagger in development: `http://localhost:8081/swagger`

## Deployment note

`VITE_API_BASE_URL` is embedded at build time by Vite. If the backend public URL changes, rebuild the frontend image.

## Deferred to later steps

This step does not yet implement:

- full HTTPS/TLS reverse proxy
- backend `/health/live` and `/health/ready`
- dependency vulnerability remediation
- CI audit gates
- production secrets hardening
