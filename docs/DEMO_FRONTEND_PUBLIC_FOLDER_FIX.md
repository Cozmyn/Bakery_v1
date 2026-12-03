# Demo frontend Docker public folder fix

The frontend Dockerfile performs a targeted Vite build and copies only build-relevant inputs:

```dockerfile
COPY index.html tsconfig.json vite.config.ts ./
COPY src ./src
COPY public ./public
```

Vite projects may or may not contain a `public/` folder. Docker `COPY public ./public` fails if the source folder is missing, even though Vite itself does not require the folder.

This demo package now includes:

```text
frontend/public/.keep
```

This keeps the Dockerfile deterministic and avoids returning to a broad `COPY . .`, which previously increased Docker Desktop/BuildKit metadata writes on Windows/WSL.

No public assets are required by the current frontend; the folder is present only to make the Docker build stable and future-safe.
