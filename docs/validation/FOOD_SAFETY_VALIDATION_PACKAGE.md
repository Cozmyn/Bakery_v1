# Food-safety validation package - Bakery AI Advisor

## Purpose

This package supports customer QA / food-safety review for an advisory AI system used on bakery production lines. It does not replace HACCP, BRCGS, IFS, SQF, FSSC 22000, or customer quality systems.

## System boundary

- Read-only/advisory-only AI recommendations.
- No PLC, SCADA, HMI, recipe, line-speed, oven, proofer, or equipment write path.
- All actions require human review and external/manual implementation.

## Validation evidence required

| Evidence | Owner | Required before pilot | Required before production |
|---|---|---:|---:|
| Backend/frontend CI build evidence | IT/Engineering | Yes | Yes |
| Database migration dry run | DBA | Yes | Yes |
| Backup/restore rehearsal | DBA/SRE | Yes | Yes |
| AI golden replay tests | QA/Process | Yes | Yes |
| Recommendation language safety tests | QA/Safety | Yes | Yes |
| Deviation precision/false-positive review | QA/Production | Pilot | Yes |
| Root-cause usefulness review | Process/Engineering | Pilot | Yes |
| Governance sign-offs | Engineering/QA/Safety/IT | Yes | Yes |
| Audit integrity verification | IT/Security | Yes | Yes |

## Pilot validation workflow

1. Select product/line scope.
2. Replay historical runs and record deviations/recommendations.
3. QA and process experts classify each recommendation as useful, neutral, or misleading.
4. Measure false positives and false negatives.
5. Validate that no recommendation includes machine-control instructions.
6. Record final go/no-go in `AIGovernanceSignoffs`.

## Production monitoring KPIs

- Low-confidence recommendation rate.
- NeedsMoreEvidence rate.
- Rejection rate.
- Open critical data-quality issues.
- Machine-control audit rows; expected value: zero.
- Audit integrity verification status.
