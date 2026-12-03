# Demo Frontend Docker Build Fix

## Root cause

The previous demo archive contained a generated `frontend/package-lock.json` with tarball URLs pointing to an internal/private npm mirror. On a normal client laptop Docker could not reliably install from that lock file. The visible symptom could be an npm internal error such as:

```text
npm error Exit handler never called!
```

The prebuilt-frontend image avoided the symptom by serving `dist/` directly, but that was only a workaround.

## Correct fix applied

The demo frontend image is now a proper multi-stage Docker build again:

1. `node:22-bookworm-slim` build stage
2. public npm registry forced via `npm_config_registry=https://registry.npmjs.org/`
3. npm pinned to `10.8.3` to avoid the npm `10.9.8` exit-handler failure observed on the laptop
4. exact package versions in `package.json`
5. if a valid public `package-lock.json` exists, Docker uses `npm ci`
6. if no lock file exists, Docker uses `npm install` from the exact package versions
7. runs frontend tests, TypeScript typecheck, and Vite production build inside Docker
8. serves the generated `dist/` from Nginx runtime

## Optional: create a local public lock file

After the first successful local install, you may create and commit a clean public lock file:

```powershell
cd frontend
npm install --package-lock-only --registry=https://registry.npmjs.org/
```

Then future Docker builds will automatically use `npm ci`.

## Demo build command

From the project root:

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d --build
```
