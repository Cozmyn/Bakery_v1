# Demo Local Ollama LLM Configuration

This demo package is preconfigured to use a local Ollama model on the host laptop.

## Default model

```text
gemma3:270m
```

This model is selected because it is small enough for modest laptops while still being useful for short advisory explanations.

## Required host check

Run these commands on Windows before starting the demo:

```powershell
ollama list
curl.exe http://localhost:11434/api/tags
```

If `gemma3:270m` is missing, install it:

```powershell
ollama pull gemma3:270m
```

## Docker URL

The backend runs inside Docker. Therefore, it reaches Ollama through:

```text
http://host.docker.internal:11434/v1
```

Do not change this to `localhost` when running the Docker Compose demo.

## Demo `.env.demo` defaults

```env
AIADVISOR__EXPLANATIONLLMENABLED=true
AIADVISOR__EXPLANATIONLLMMODE=LocalOpenAiCompatible
AIADVISOR__EXPLANATIONLLMREQUIREJSONSCHEMAOUTPUT=true
AIADVISOR__EXPLANATIONLLMFALLBACKTODETERMINISTIC=true

ADVISOR__EXPLANATIONLLMENABLED=true
ADVISOR__EXPLANATIONLLMMODE=LocalOpenAiCompatible
ADVISOR__EXPLANATIONLLMREQUIREJSONSCHEMAOUTPUT=true
ADVISOR__EXPLANATIONLLMFALLBACKTODETERMINISTIC=true

LLM__PROVIDER=OpenAICompatible
LLM__BASEURL=http://host.docker.internal:11434/v1
LLM__MODEL=gemma3:270m
LLM__APIKEY=demo-local-not-used
LLM__TEMPERATURE=0.1
LLM__MAXTOKENS=500
```

## Safety rule

The LLM is configured for explanation wording only. Deterministic database evidence, benchmarks, deviations, and safety validation remain the source of truth. The LLM must not control equipment or recommend PLC/SCADA/HMI changes.
