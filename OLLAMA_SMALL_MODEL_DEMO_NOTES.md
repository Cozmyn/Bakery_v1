# Ollama small-model demo profile

This package is configured for older demo laptops.

## Default local model

- `gemma3:270m`

The demo keeps Ollama enabled but reduces the evidence/context payload so the local model has a better chance of responding before the HTTP timeout.

## Changed settings

`.env.demo` now uses:

```env
LLAMA__MODEL=gemma3:270m
LLAMA__TIMEOUTSECONDS=180
LLAMA__MAXCONTEXTTOKENS=1024
LLAMA__MAXEVIDENCECOHORTS=5
LLM__MODEL=gemma3:270m
```

`docker-compose.demo.yml` has matching fallback defaults for `backend` and `backend-worker`.

## Before starting the demo

Install the model on the Windows host running Ollama:

```powershell
ollama pull gemma3:270m
ollama run gemma3:270m "Reply only with: GEMMA_OK"
```

## Validate inside Docker

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml exec backend sh -lc "printenv | sort | grep -Ei '^Llama__Model|^Llama__TimeoutSeconds|^Llama__MaxContextTokens|^Llama__MaxEvidenceCohorts|^Llm__Model'"
```

Expected values include `gemma3:270m`, `1024`, `5`, and `180`.

## Safety boundary

The system remains advisory/reporting-only. The Llama model only reasons over deterministic evidence and does not write to PLC, SCADA, HMI, recipes, line settings, machine settings, or production controls.
