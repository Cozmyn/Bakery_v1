# Backend preferred cohort query build fix

This package fixes a backend build error introduced while adding the response-ready demo cohort preference.

## Symptom

Docker build failed during `dotnet publish` with:

```text
error CS0117: 'AIHistoricalLearningService' does not contain a definition for 'PreferredLearningCohortQuery'
```

## Root cause

`PreferredLearningCohortQuery` was implemented as an internal static helper on `AICohortFeatureVectorService`, but two downstream services referenced it through `AIHistoricalLearningService`.

## Fix

Updated references in:

- `backend/Services/AIHistoricalLearningServices.cs`
- `backend/Services/AILlamaReasoningServices.cs`

to call:

```csharp
AICohortFeatureVectorService.PreferredLearningCohortQuery(...)
```

No database schema, simulator behavior, safety gates, or production-control boundaries were changed.
