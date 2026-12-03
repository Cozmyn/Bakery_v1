# Legal metrology scope - current system boundary

## Purpose

This document defines what the current Bakery Line / AI Advisor package can and cannot support for legal metrology. It prevents the UI and documentation from overstating compliance capabilities.

## Current position

The current system provides operational production visibility, weight/tolerance configuration, packaging indicators, and advisory analysis. It does not by itself prove legal metrology compliance.

Do not describe the current system as a certified legal-metrology system unless the required external weighing, tare, calibration, batch-verification, and approval evidence has been integrated and validated.

## What the current system can support

| Capability | Current support |
|---|---|
| Product weight/tolerance master data | Supported as operational configuration |
| P3 / post-freeze weight visibility | Supported where measurement events exist |
| Underweight-risk indicators | Supported as operational risk indicators |
| Packaging average / sellable-output indicators | Supported as production visibility |
| Audit trail for AI recommendation workflow | Supported through AI workflow audit |
| Advisory text explaining limitations | Supported |

## What the current system cannot prove alone

| Compliance claim | Why it cannot be claimed yet |
|---|---|
| Per-piece legal compliance | Requires approved checkweigher/per-piece evidence |
| Average-weight legal compliance | Requires nominal declaration, sample rules, tare handling, batch evidence, and approved process |
| e-mark compliance | Requires verified legal-metrology procedure and records |
| Tare-corrected net weight compliance | Tare data and validation are not established as legal evidence here |
| Certified weighing-device evidence | Calibration and device-certification evidence are not included |
| Automatic legal release decision | The AI Advisor is advisory-only and not a legal-release authority |

## Required external evidence before making stronger claims

Before the product can claim legal-metrology compliance support, release owners must define and validate:

1. approved weighing device(s),
2. device calibration and verification records,
3. checkweigher or sample-weighing data model,
4. tare definition and tare-change workflow,
5. nominal weight declaration workflow,
6. batch/lot/legal-sample relationship,
7. reject handling and rework traceability,
8. legal report format and approval workflow,
9. retention requirements,
10. responsible QA/legal-metrology owner signoff.

## Required UI wording

Recommended UI disclaimer:

> This system provides operational weight and packaging visibility. It does not by itself prove legal metrology compliance unless approved checkweigher, tare, calibration, and batch-verification evidence are connected and validated.

## AI Advisor rule

The AI Advisor may highlight weight risk or packaging inconsistency as an operational signal. It must not state that a batch is legally compliant or legally non-compliant unless a validated legal-metrology workflow exists and is explicitly approved.

## Production release implication

For Step 10 governance, legal-metrology claims should remain out of scope unless a signed compliance package exists. If legal-metrology support is sold or demonstrated, this document must be replaced or extended by a customer-approved compliance specification.
