# Ollama provider timeout fix

The AI Advisor Llama reasoning endpoint was reaching Ollama but falling back with:

```text
The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.
```

The root cause was that the typed `HttpClient` used by `LlamaHttpInferenceClient` still had the .NET default 100 second timeout. The provider already applies `Llama__TimeoutSeconds` with its own cancellation token, so the `HttpClient` timeout must not pre-empt the configured Llama timeout.

## Changes

- `backend/Program.cs`
  - Configures `AddHttpClient<LlamaHttpInferenceClient>` with `Timeout.InfiniteTimeSpan`.
  - The effective provider timeout is now controlled by `Llama__TimeoutSeconds`.
- `.env.demo`
  - `LLAMA__TIMEOUTSECONDS=180`
  - `LLAMA__MAXCONTEXTTOKENS=1024`
  - `LLAMA__MAXEVIDENCECOHORTS=5`
- `docker-compose.demo.yml`
  - Updated the same defaults for backend and backend-worker.
- `backend/Services/AILlamaReasoningServices.cs`
  - Removed duplicate `timeoutSeconds` field from the status payload.

## Validation commands

```powershell
docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml up -d --build

docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml exec backend sh -lc "printenv | sort | grep -Ei '^Llama__TimeoutSeconds|^Llama__MaxContextTokens|^Llama__MaxEvidenceCohorts'"
```

Expected:

```text
Llama__TimeoutSeconds=180
Llama__MaxContextTokens=4096
Llama__MaxEvidenceCohorts=20
```

After triggering `/ai-advisor/learning/reasoning/generate`, inspect:

```powershell
Get-Content .\llama_trace.sql | docker compose -p bakery_demo --env-file .env.demo -f docker-compose.demo.yml exec -T db psql -U demo_app -d bakery_demo -x
```

Success means `AI_LlamaReasoningTraces` contains a row with `ProviderCallAttempted = t` and a non-empty `RawResponseJson`. If schema validation fails, that is a model-output issue rather than a provider timeout/network issue.

The system remains advisory/reporting-only. This change does not write to PLC, SCADA, HMI, recipes, machine settings, line settings, oven/proofer/cooler/freezer settings, packaging settings, or production control systems.
