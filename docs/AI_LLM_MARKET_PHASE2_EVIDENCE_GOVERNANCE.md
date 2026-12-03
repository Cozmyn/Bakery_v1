# AI/LLM Market Phase 2 - Evidence Governance and Anti-Poisoning

## Purpose

This phase hardens the AI Advisor so LLM text can never silently become trusted production evidence. The LLM remains advisory-only. Sensor, deterministic model and human-approved evidence are treated as primary evidence; LLM-generated narrative is tagged, downgraded and excluded unless explicitly approved by an authorized human.

## Implemented controls

### Evidence source tagging

The recommendation candidate now records summary provenance:

- `OperatorSummarySource`
- `OperatorSummaryLlamaTraceId`
- `EngineerAuditSummarySource`
- `EngineerAuditSummaryLlamaTraceId`
- `LlmGeneratedTextApprovedForEvidence`

Allowed source classes are:

- `Sensor`
- `DeterministicModel`
- `HumanApproved`
- `Review`
- `LlmGenerated`
- `ImportedManual`

### Evidence governance assessment

Every reasoning run writes an `AI_EvidenceGovernanceAssessments` row with:

- evidence quality score
- poisoning risk score
- total evidence item count
- approved evidence count
- review evidence count
- LLM-derived evidence count
- source breakdown JSON
- warnings JSON
- primary evidence eligibility flag

The same governance metadata is also copied to `AI_LlamaReasoningTraces` for audit and UI use.

### Review cohort governance

Approved historical cohorts are preferred. Review-status cohorts are allowed only through explicit fallback and always create a confidence downgrade warning.

### LLM-derived evidence isolation

Historical recommendation summaries with LLM-derived source are counted as poisoning risk and excluded from primary evidence unless `LlmGeneratedTextApprovedForEvidence` is true.

### Human approval endpoint

Admins can explicitly approve an LLM-generated summary for future display/evidence-context use:

```http
POST /ai-advisor/learning/reasoning/{traceId}/approve-evidence-summary
Content-Type: application/json

{ "reason": "Reviewed by process engineer after confirming supporting evidence." }
```

Approval does not turn LLM text into numeric sensor evidence. It only marks the narrative as human-reviewed and suitable for future explanatory context.

### Operator/API behavior

Normal operator responses now include evidence governance scores but still hide full prompts and raw responses. Admin audit endpoint remains the place for full trace inspection.

## Market-grade acceptance criteria

- LLM-generated text is tagged on write.
- LLM-generated text is not primary evidence by default.
- Review evidence lowers the evidence quality score.
- Poisoning risk is visible in API/UI.
- Reasoning can fall back deterministically when evidence governance is not strong enough.
- Human approval of LLM-derived narratives is explicit and audited.
