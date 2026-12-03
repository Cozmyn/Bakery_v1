# Docker Desktop BuildKit metadata I/O error

If Docker fails with:

```text
write /var/lib/docker/buildkit/containerd-overlayfs/metadata_v2.db: input/output error
```

this usually means Docker Desktop / WSL could not write to its internal BuildKit metadata store. In the observed build, backend images published successfully and frontend `npm install` completed; the failure occurred at a Docker metadata write during `COPY`.

## Safe recovery

From PowerShell:

```powershell
docker system df
docker builder prune --filter "until=24h" -f
docker system prune --filter "until=24h" -f
wsl --shutdown
```

Then wait until Docker Desktop is running again and rebuild only frontend:

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml build --no-cache frontend
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d
```

This does not remove named volumes. Do not run `docker compose down -v` unless you intentionally want to reset demo database volumes.

## Package mitigation

The frontend Dockerfile now avoids broad `COPY . .` and copies only build-relevant files:

- `index.html`
- `tsconfig.json`
- `vite.config.ts`
- `src/`
- `public/`

This reduces BuildKit metadata writes and keeps the build deterministic.
