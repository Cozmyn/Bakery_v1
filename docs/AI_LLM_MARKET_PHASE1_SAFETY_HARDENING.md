# AI/LLM Market Phase 1 Safety Hardening

## Scope

This phase hardens the AI/LLM layer for market-grade deployment. It addresses the expert AI/LLM audit findings around context overflow, unsafe control-language bypass, missing output limits, rate limiting, validator confusion, non-reproducible reasoning, prompt exposure, and oversized provider responses.

## Implemented changes

### 1. Token and evidence budget guard

The Llama reasoning flow now computes a safe context budget before calling the provider. The configured context window is not used at 100%; the safe budget is controlled by `Llama:ContextSafetyMarginPct` and defaults to 70% of `Llama:MaxContextTokens`.

If the evidence packet is too large, the service rebuilds the evidence packet in reduced mode. If the reduced evidence packet is still too large, the LLM call is skipped and deterministic fallback is persisted with `ValidationStatus=EvidenceOverflowFallback`.

Every evidence packet now contains an `evidenceManifest` with included/excluded counts for row features, process-stage features, historical cohorts, and sensitivity models.

### 2. Provider output limits and deterministic seed

Ollama requests now include:

- `num_ctx`
- `num_predict`
- `seed`

llama.cpp requests now include:

- `n_predict`
- `seed`

The seed is derived from the SHA-256 hash of the evidence packet. This gives stable, audit-friendly behavior for the same evidence and model settings.

### 3. Safe HTTP response handling

Provider error responses are checked before loading full content. Error bodies are capped by `Llama:MaxErrorResponseBytes`; normal provider responses are capped by `Llama:MaxProviderResponseBytes`.

Oversized LLM responses are rejected and deterministic fallback is used.

### 4. Machine-control policy validator

A new `AiMachineControlPolicyValidator` rejects direct and paraphrased machine-control language such as:

- send setpoint
- configure PLC/SCADA/HMI
- execute adjustment
- deploy configuration
- trigger change
- bypass approval
- apply changes to the system

The LLM must remain advisory-only and must contain human-review / approval language.

### 5. Llama output validator split

A new `LlamaReasoningOutputValidator` validates the Llama reasoning schema separately from the existing recommendation-output validator. This prevents confusion between the two schemas and gives clear reason codes for rejected LLM outputs.

### 6. Prompt externalization and trace metadata

The system prompt is now loaded from:

`backend/Prompts/ai_llama_system_prompt.md`

Reasoning traces now store:

- prompt version
- validator version
- system prompt hash
- evidence packet hash
- context budget
- whether evidence was reduced for token budget

A database migration was added:

`20260606_000024_ai_llm_market_phase1_safety.sql`

### 7. Operator API no longer exposes sensitive prompt data

`GET /ai-advisor/learning/reasoning/latest` returns a sanitized view with parsed reasoning and validation metadata only. It does not expose `PromptJson`, `RawResponseJson`, or `EvidencePacketJson`.

A new admin-only endpoint provides full audit trace access:

`GET /ai-advisor/learning/reasoning/latest/audit`

### 8. Rate limiting for LLM calls

`POST /ai-advisor/learning/reasoning/generate` now uses `LlamaReasoningCalls` concurrency limiting:

- 1 active LLM call per limiter partition
- 2 queued calls

This prevents accidental GPU/CPU saturation from repeated operator clicks or scripts.

### 9. Summary field truncation

LLM-written candidate summaries are bounded before persistence:

- Operator summary: 500 characters
- Engineer audit summary: 1200 characters

This prevents oversized LLM content from filling DB fields or UI responses.

## Main configuration

```json
"Llama": {
  "Enabled": false,
  "Provider": "Ollama",
  "Endpoint": "http://localhost:11434",
  "Model": "llama3.1",
  "MaxContextTokens": 32768,
  "MaxOutputTokens": 1200,
  "ContextSafetyMarginPct": 70,
  "MaxEvidenceCohorts": 40,
  "MaxRowFeatures": 40,
  "MaxStageFeatures": 75,
  "MaxSensitivityModels": 20,
  "MaxProviderResponseBytes": 262144,
  "MaxErrorResponseBytes": 2048,
  "SystemPromptFile": "Prompts/ai_llama_system_prompt.md",
  "PromptVersion": "ai_llama_system_prompt.v2"
}
```

## Acceptance checks

- LLM output cannot assert machine control.
- LLM output cannot bypass human approval.
- LLM output cannot propose numeric values different from deterministic candidate values.
- Oversized provider bodies are rejected.
- Full prompt/evidence/raw response are hidden from normal operator API.
- Admin audit endpoint remains available for controlled forensic review.
- Deterministic fallback remains available when LLM is disabled, unavailable, oversized, unsafe, invalid, or over budget.

## Known limitation

This phase does not add cloud LLM providers or AI feedback-loop poisoning controls. Those are planned for later AI governance phases because they require customer-level deployment decisions and evidence lineage changes.
