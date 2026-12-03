# AI Advisor production Step 7 - prompt and terminology control

## Objective

Step 7 controls any present or future explanation wording path. The production rule is conservative: the AI Advisor may only generate advisory text from deterministic templates today. If an LLM is introduced later, it is limited to explanation wording, must receive structured evidence only, must return schema-constrained output, and must pass a blocked-language validator before anything is stored.

## Implemented changes

### Backend readiness and policy visibility

The readiness response now exposes:

- `productionAiPolicy`, including evidence-first mode, deterministic recommendation generation, human authority, no machine control, and the mandatory background prompt.
- `promptAndTerminologyPolicy`, including LLM mode, schema requirement, approved terms, restricted terms, machine-control blocked phrases, validation scope, and fallback behavior.

A direct policy endpoint was also added:

- `GET /ai-advisor/prompt-policy`

### Recommendation language validation

`AIRecommendationService` now validates generated recommendation text before storage. Validation covers:

- title,
- summary,
- recommended action,
- expected impact.

The validator blocks restricted causal claims and direct machine-control wording such as:

- `root cause is`,
- `caused by`,
- `material lot caused`,
- `operator caused`,
- `PLC fault caused`,
- `AI will automatically adjust`,
- `set/change/increase/decrease machine value`,
- PLC/SCADA/HMI write wording.

If validation fails, the recommendation is downgraded to inspect-only guidance:

- `reliabilityStatus=NeedsMoreEvidence`,
- `ActionType=InspectOnly`,
- `RiskLevel=Low`,
- `ApprovalRequired=false`,
- `safeToSuggest=false`,
- `approvalAllowed=false`.

The original language-validation result is stored in `EvidenceJson` and in structured actions for auditability.

### Deterministic wording hardening

Current deterministic recommendation wording was adjusted to use evidence-first language. For example, summary text now says:

- `Evidence suggests this possible contributor...`

rather than implying a confirmed cause.

### Frontend visibility

The AI Advisor page now shows a Step 7 panel with:

- current LLM mode,
- structured-evidence-only requirement,
- JSON schema output requirement,
- language validation state,
- failure fallback,
- machine-control status,
- mandatory background prompt,
- approved and blocked terminology examples.

Recommendation summary also explains that Step 7 validation runs before recommendation text remains operationally visible.

## Configuration

These settings are now exposed in `backend/appsettings.json` and `.env.example`:

```text
Advisor:ExplanationLlmEnabled=false
Advisor:ExplanationLlmMode=DisabledDeterministicTemplatesOnly
Advisor:ExplanationLlmStructuredEvidenceOnly=true
Advisor:ExplanationLlmRequireJsonSchemaOutput=true
Advisor:ValidateRecommendationLanguage=true
Advisor:FallbackToInspectOnlyOnLanguageViolation=true
```

## Acceptance criteria

| Criterion | Status | Evidence |
|---|---|---|
| LLM can never create new facts | Complete | LLM remains disabled and policy requires structured evidence only if enabled later. |
| LLM output cannot include direct machine-control instructions | Complete | Blocked terminology validator checks recommendation title, summary, action, and expected impact before storage. |
| Failed validation falls back to deterministic inspect-only text | Complete | Failed wording validation changes the recommendation to `NeedsMoreEvidence` inspect-only guidance and blocks approval. |

## Safety boundary

Step 7 does not add an LLM integration. It adds controls so that if explanation-only LLM wording is introduced later, it remains outside the control path and cannot create unsupported facts or machine-control instructions.

The AI Advisor still cannot call or write to PLC, SCADA, HMI, recipes, machine settings, or production-control systems.
