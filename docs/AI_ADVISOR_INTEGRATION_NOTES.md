# AI Advisor integration notes

## Existing project contracts that later steps must respect

### API helper

Frontend calls must use:

```ts
api<T>(path, token, init)
```

Do not use `api.get()` or `api.post()` unless the API helper is deliberately changed.

### Existing backend routes

The backend currently uses simple routes such as `/live`, `/alerts`, and `/products`, not `/api/live`.

AI Advisor routes should follow the same pattern:

```text
/ai-advisor/readiness
/ai-advisor/status
/ai-advisor/recommendations
```

### Measurement model

Use:

```csharp
MeasurementEvent.EstimatedWeightG
```

Do not use `WeightG`.

### Operator event model

Use:

```csharp
OperatorEvent.Type
OperatorEvent.ReasonCode
OperatorEvent.Comment
```

Do not use `EventType` or `Payload`.

### Product tolerance model

Use min/max fields:

```csharp
WeightMinG
WeightMaxG
WidthMinMm
WidthMaxMm
LengthMinMm
LengthMaxMm
HeightMinMm
HeightMaxMm
```

Do not use nominal/tolerance-plus/tolerance-minus fields unless those are added later.

### Enum serialization

Recommendation APIs should return status strings in DTOs, not raw enum values.

### Safety model

The AI Advisor must be advisory:

```text
Detect -> Explain -> Recommend -> Human approval -> Action -> Outcome measurement
```

No automatic machine setting changes should be implemented in the MVP.

## Step 6 advisory-only limitation

The AI Advisor must remain a read-only production intelligence layer from the perspective of the manufacturing equipment. It may read production data and write AI analysis records into AI-owned tables, but it must not include machine-control endpoints or code paths.

Allowed writes:

- `AI_LiveWindowFeatures`
- `AI_DeviationEvents`
- `AI_RootCauseCandidates`
- future AI recommendation/feedback/outcome tables

Forbidden behavior:

- changing line speed automatically,
- changing oven/proofer/cooler/freezer parameters automatically,
- starting/stopping equipment,
- sending commands to PLC/SCADA/machine HMIs,
- implying that the AI has rights to modify production equipment.

Preferred wording:

```text
The AI Advisor reads database information and provides text-based insights and recommendations only. Any machine or process change must be performed manually by authorized personnel outside the AI system.
```


## Step 7 recommendation limitation

Recommendations are text-only decision support. They may tell a manager what to review, inspect, or consider under normal plant procedures, but they must not be represented as commands to equipment.

Allowed recommendation wording examples:

```text
Review the proofer temperature/time records and ask authorized personnel to verify the proofer condition.
Review whether a temporary manual line-speed adjustment is appropriate under normal production procedures. The AI Advisor cannot and will not change line speed.
Manually check recent ingredient or packaging material changes outside the AI system. Material lot data is not available, so this cannot be confirmed automatically.
```

Forbidden recommendation wording examples:

```text
Set oven zone 2 to 195 C.
Reduce the conveyor speed now.
Stop the machine.
Change the proofer setpoint automatically.
The flour lot caused the issue.
```

## Step 8 workflow integration note

Step 8 adds recommendation workflow actions. These are database workflow actions only:

- acknowledge
- approve
- reject
- mark implemented
- feedback
- close

`Implemented` means a human manually performed or reviewed an action outside the AI Advisor and recorded the result. It does not trigger any equipment command or process change.

The AI Advisor writes only to AI-owned records and never modifies machine settings, production recipes, PLCs, SCADA, HMIs, or equipment-control systems.

## Step 9 final integration note

The final MVP package is now organized for pilot validation. Use `docs/AI_ADVISOR_VALIDATION_CHECKLIST.md` before enabling runtime monitoring. Keep `Advisor:Enabled=false` during initial tests and use the manual Admin controls in the AI Advisor page.

The advisory-only boundary is final for this implementation:

- AI reads production data.
- AI writes only AI-owned analysis/workflow records.
- AI provides text insight and text recommendations.
- AI cannot modify machines, equipment settings, recipes, PLCs, SCADA, HMIs, or production controls.
