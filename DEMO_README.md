# Bakery AI Advisor - Client Demo Package

Start the isolated demo:

```bash
./scripts/demo/demo_up.sh
```

Open:

```text
https://localhost:6443
```

Demo accounts:

```text
Admin:    admin@local / Admin
Operator: operator@local / Operator
```

Start the live simulator:

```bash
./scripts/demo/start_demo_simulator.sh
```

Reset demo data only:

```bash
./scripts/demo/demo_reset.sh
```

Read the full guide:

```text
docs/CLIENT_DEMO_ENVIRONMENT.md
```

## Realistic production simulator and demo data

This package includes a richer demo seed and live simulator. See:

- `docs/CLIENT_DEMO_REALISTIC_SIMULATOR.md`

Key tuning locations:

- Bread count per row: `.env.demo` -> `DEMOSIMULATOR__PIECESPERROW`
- Simulator row speed: `.env.demo` -> `DEMOSIMULATOR__LOOPDELAYSECONDS`
- Stop frequency: `.env.demo` -> `DEMOSIMULATOR__STOPEVERYMINUTES`
- Product dimensions P1/P2/P3: `backend/appsettings.json` -> `DemoSimulator:Products`
- Default live product: `.env.demo` -> `DEMO_SIM_PRODUCT_CODE`

The seeded products are `BRD-WHT-500`, `BRD-RYE-750`, and `BRD-BAG-350`, with different historical run counts so the AI Advisor shows different confidence levels.

## Docker Desktop BuildKit metadata I/O error

If the frontend build fails with `metadata_v2.db: input/output error`, this is usually Docker Desktop/WSL build-cache or disk metadata corruption, not an application compile error. See:

```text
docs/DOCKER_DESKTOP_METADATA_IO_ERROR.md
```

A helper script is available:

```powershell
.\scripts\demo\docker_desktop_repair_windows.ps1
```

## Runtime schema fix note

If a backend log reports `column "AmbientHumidityPct" of relation "LineTelemetryEvents" does not exist`, use this package version or newer. It includes migration `20260514_000005_process_telemetry_columns.sql`, which repairs existing demo databases without deleting volumes.

## Default local LLM / Ollama configuration

This package is preconfigured for a local Ollama model running on the Windows host:

```text
LLM__BASEURL=http://host.docker.internal:11434/v1
LLM__MODEL=gemma3:270m
```

Before starting the demo, confirm Ollama is running:

```powershell
ollama list
curl.exe http://localhost:11434/api/tags
```

The backend runs inside Docker, so it must use `host.docker.internal`, not `localhost`, to reach Ollama on the host laptop.

## Frontend Docker build note

The package includes an empty `frontend/public/.keep` file so the targeted frontend Docker build can copy Vite's optional `public/` directory reliably. Do not delete the `frontend/public` folder.

## Migration checksum recovery

If you see a checksum mismatch for `20260514_000001_baseline_schema`, use this package version. The baseline migration is immutable again and runtime telemetry columns are added through forward migration `20260514_000005_process_telemetry_columns.sql`. See `docs/DEMO_MIGRATION_CHECKSUM_FIX.md`.
