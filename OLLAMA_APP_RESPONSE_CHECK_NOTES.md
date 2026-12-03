# Ollama / Llama app wiring update

This package includes the live 20-minute bucket fixes, SQL migrator view fix, and demo Llama reasoning configuration.

## What changed

- `docker-compose.demo.yml` now passes `Llama__...` environment variables into both `backend` and `backend-worker`.
- `.env.demo` now contains `LLAMA__...` defaults for the AI Advisor Llama reasoning layer.
- `.env.example` documents the optional `LLAMA__...` settings with production default disabled.

## Why

The project has two LLM-related configuration sections:

- `Llm__...` is the local OpenAI-compatible explanation configuration.
- `Llama__...` is the AI Advisor learning/reasoning service configuration.

The app endpoint `/ai-advisor/learning/llama/status` reads `Llama__...`, so the demo must provide those values explicitly.

## Expected demo values

```text
Llama__Enabled=true
Llama__Provider=Ollama
Llama__Endpoint=http://host.docker.internal:11434
Llama__Model=gemma3:270m
Llama__StoreReasoningTrace=true
```

## Check from PowerShell

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d --build
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml exec backend sh -lc "printenv | sort | grep -Ei '^Llama__'"
```

## See the raw Ollama reply saved by the app

After triggering AI Advisor learning reasoning from the UI/API:

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml exec db psql -U demo_app -d bakery_demo -x -c 'SELECT "ReasonedAtUtc", "LlamaEnabled", "ProviderCallAttempted", "Provider", "Model", "ValidationStatus", "FallbackUsed", "RejectionReason", left("RawResponseJson"::text, 2000) AS raw_ollama_response, left("ParsedResponseJson"::text, 2000) AS parsed_app_response FROM "AI_LlamaReasoningTraces" ORDER BY "ReasonedAtUtc" DESC LIMIT 3;'
```

## Safety

This remains advisory/reporting-only. The app does not write to PLC, SCADA, HMI, recipes, machine settings, line settings, proofer settings, oven settings, packaging settings, or production control systems.
