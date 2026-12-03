# AI Advisor implementation plan

This project will be implemented in approved stages. No stage should be started until the previous stage has been reviewed and approved.

## Step 1 - Project preparation and integration cleanup

Status in this ZIP: implemented.

Scope:
- Add a safe AI Advisor navigation shell in the frontend.
- Add a read-only backend readiness endpoint.
- Add disabled-by-default configuration switches.
- Document project integration findings and guardrails.
- Do not add runtime AI services, database tables, or autonomous recommendations yet.

## Step 2 - Database AI foundation

Status in this ZIP: implemented.

Add AI-owned tables and EF models:
- AI_RunFeatureSnapshots
- AI_LiveWindowFeatures
- AI_ProductBenchmarks
- AI_DeviationEvents
- AI_RootCauseCandidates
- AI_Recommendations
- AI_RecommendationFeedback
- AI_RecommendationOutcomes
- AI_DataQualityIssues

## Step 3 - Historical run feature snapshots

Status in this ZIP: implemented.

Build a backend service to turn completed runs into clean AI-ready feature rows. Step 3 adds manual/admin recalculation endpoints and data-quality issue generation, but it does not generate live deviations or recommendations.

## Step 4 - Product benchmark engine

Status in this ZIP: implemented.

Calculate trusted product, recipe, line, and shift benchmarks with sample counts, percentiles, and confidence.

## Step 5 - Live feature windows and deviation detection

Status in this ZIP: implemented.

Calculate 5-minute live production windows and detect underperformance compared with targets and historical benchmarks.

## Step 6 - Root-cause scoring engine

Status in this ZIP: implemented.

Generate deterministic root-cause candidates and evidence before using any LLM-generated text.

## Step 7 - Safe recommendation engine

Status in this ZIP: implemented.

Generate recommendation records from approved templates with risk level, approval requirement, confidence, and follow-up KPI. Step 7 remains text-only and advisory-only; it cannot modify machines or production equipment.

## Step 8 - Backend API workflow endpoints

Status in this ZIP: implemented.

Expose recommendation lifecycle endpoints: acknowledge, approve, reject, implemented, feedback, and close. These endpoints record human decisions only and do not modify machines or production controls.

## Step 9 - Frontend AI Advisor page and final integration

Status in this ZIP: implemented.

Finalizes the AI Advisor page wording, documentation, validation checklist, operator runbook, and final ZIP package notes.

## Non-negotiable guardrails

- No automatic PLC or machine-setting changes.
- Human approval is required for operational actions.
- LLM output is explanatory only; backend calculations decide deviations and evidence.
- Material-lot and operator-specific root causes must not be claimed unless those data fields are collected.
- Every recommendation must have evidence, confidence, risk level, approval requirement, and follow-up KPI.


## Step 4 implementation status

Status: implemented and retained in this final Step 9 ZIP.

Step 4 adds the product benchmark engine. It computes current historical benchmarks from `AI_RunFeatureSnapshots` and stores them in `AI_ProductBenchmarks`. It adds benchmark summary and recalculation endpoints and extends the AI Advisor frontend page with benchmark status and admin recalculation controls.

Later steps add live deviation detection, root-cause scoring, recommendations, workflow, and final validation packaging.


## Step 5 implementation status

Status: implemented and retained in this final Step 9 ZIP.

Step 5 adds live feature-window creation, live deviation detection, a disabled-by-default background worker, manual admin endpoints, and frontend monitoring sections. It still does not generate root causes, recommendations, LLM output, or machine-control actions.


## Step 6 implementation note

Step 6 has been implemented as an advisory-only deterministic root-cause scoring engine. It creates ranked evidence records in `AI_RootCauseCandidates` and explicitly does not control machines, change equipment settings, write to PLC/SCADA, or generate final recommendations.


## Step 7 implementation note

Step 7 has been implemented as an advisory-only text recommendation engine. It converts deterministic Step 6 root-cause candidates into safe recommendation records in `AI_Recommendations`. Every recommendation includes evidence, confidence, risk level, approval requirement, follow-up KPI, and explicit safety notes. It does not call an LLM and does not include any machine-control capability.


## Step 8 implementation note

Step 8 has been implemented as an advisory-only recommendation workflow layer. It adds recommendation detail, acknowledgement, admin approval, rejection, implementation recording, feedback, and closing endpoints. Implementation recording only means that a human reports an external/manual action was performed outside the AI Advisor. The AI Advisor still cannot modify machines, equipment settings, recipes, PLCs, SCADA, HMIs, or production controls.

## Step 9 implementation note

Status in this ZIP: implemented.

Step 9 finalizes the AI Advisor MVP package. It updates the frontend wording, readiness endpoint, final documentation, validation checklist, operator runbook, and package notes. The final package remains advisory-only and text-only. It is ready for local build validation and controlled pilot testing, not automatic machine control.
