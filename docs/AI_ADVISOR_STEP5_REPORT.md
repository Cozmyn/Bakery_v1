# AI Advisor Step 5 Report - Live Feature Windows and Deviation Detection

## Scope implemented

Step 5 adds the first live runtime layer of the AI Advisor. It still does not generate root causes, recommendations, LLM output, or machine-setting changes.

Implemented components:

- `AILiveFeatureWindowService`
- `AILiveDeviationMonitorService`
- `AIAdvisorLiveMonitorHostedService`
- live-window API endpoints
- deviation summary/list/detection API endpoints
- frontend AI Advisor live-window and deviation sections
- runtime configuration for live window size and minimum data completeness

## Backend files added

- `backend/Services/AILiveFeatureWindowService.cs`
- `backend/Services/AILiveDeviationMonitorService.cs`
- `backend/Services/AIAdvisorLiveMonitorHostedService.cs`

## Backend files updated

- `backend/Program.cs`
- `backend/Controllers/AIAdvisorController.cs`
- `backend/appsettings.json`

## Frontend files updated

- `frontend/src/pages/aiAdvisor.tsx`

## Environment/configuration updated

- `.env.example`

New configuration keys:

```text
Advisor:LiveWindowMinutes = 5
Advisor:MinDataCompletenessForDeviation = 0.40
```

Environment equivalents:

```text
ADVISOR__LIVEWINDOWMINUTES=5
ADVISOR__MINDATACOMPLETENESSFORDEVIATION=0.40
```

## New endpoints

```text
GET  /ai-advisor/live/summary
POST /ai-advisor/live/windows/latest
GET  /ai-advisor/deviations/summary
GET  /ai-advisor/deviations
POST /ai-advisor/detect-deviations
```

Admin-only endpoints:

```text
POST /ai-advisor/live/windows/latest
POST /ai-advisor/detect-deviations
```

## What live windows calculate

For the active run, the live window service summarizes the latest configurable window, default 5 minutes:

- products per hour
- OEE total / availability / performance / quality
- defect rate
- reject rate
- downtime minutes
- downtime event count
- average line speed
- average encoder speed
- speed stability score
- P1/P2/P3 average length
- estimated product weight
- average box weight
- packaging reject rate
- proofer temperature and time
- oven zone temperatures
- cooler/freezer temperatures
- data completeness score

Environmental fields remain reserved because this project does not yet have a concrete environmental sensor table in the base schema.

## What deviation detection does

The deviation monitor compares the latest live feature window against:

1. current `AI_ProductBenchmarks`, preferring the most specific available context;
2. product process limits from `ProductProcessLimits`;
3. P3 product weight tolerance where applicable;
4. live-window data completeness.

It creates `AI_DeviationEvents` only. Root-cause candidates and recommendations are intentionally deferred to Steps 6 and 7.

## Safety behavior

- The hosted background worker is fail-safe.
- If `Advisor:Enabled=false`, it does not create live windows or deviations automatically.
- Admins can still run live-window creation and deviation detection manually from the AI Advisor page.
- No PLC or machine settings are changed.
- No LLM calls are made.
- Duplicate deviation events are suppressed by cooldown using `Advisor:CooldownMinutes`.

## Validation performed

Frontend validation:

```text
npm ci
npm run typecheck
npm run build
```

Result: passed.

Backend validation:

The .NET SDK is not installed in this execution environment, so backend build could not be run here. Validate locally with:

```bash
cd backend
dotnet restore
dotnet build
```

## Next approved step

Step 6 should add deterministic root-cause scoring for open deviation events. It should populate `AI_RootCauseCandidates` from evidence such as speed deviation, downtime area, proofer/oven deviation, packaging signals, maintenance context, and environmental fields where available.
