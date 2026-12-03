# Superseded note — fine-tuning policy default is review-only

This earlier note has been superseded by the accepted line model and guardrail package.

## Current approved policy

Default:

```text
Advisor:FineTune:P3InferredAdvicePolicy = ReviewOnlyWhenP3Inferred
```

This means:

- AI review is allowed.
- Fine-tuning advice is blocked by default when downstream evidence is inferred.
- Conservative advice may only be enabled by explicit configuration/signoff.
- The UI should show `Review-ready only` unless inferred downstream advice is explicitly enabled.

See:

- `IMPORTANT_AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`
- `docs/AI_COHORT_FLOW_LINE_MODEL_DO_NOT_CHANGE.md`
- `ACCEPTED_MODEL_STEP3_GUARDRAILS_DELIVERY.md`
