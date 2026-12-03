#!/usr/bin/env bash
set -euo pipefail
required=(
  "backend/Services/AIEvidenceGovernanceService.cs"
  "backend/Database/Migrations/20260607_000025_ai_llm_market_phase2_evidence_governance.sql"
  "backend/Database/Rollbacks/20260607_000025_ai_llm_market_phase2_evidence_governance.rollback.sql"
  "backend.Tests/AILlamaMarketPhase2EvidenceGovernanceTests.cs"
  "docs/AI_LLM_MARKET_PHASE2_EVIDENCE_GOVERNANCE.md"
)
for f in "${required[@]}"; do
  if [[ ! -f "$f" ]]; then
    echo "Missing AI/LLM Phase 2 asset: $f" >&2
    exit 1
  fi
done

grep -R "OperatorSummarySource" backend/Models backend/Services >/dev/null
grep -R "AIEvidenceGovernanceAssessment" backend backend.Tests >/dev/null
grep -R "approve-evidence-summary" backend/Controllers >/dev/null

echo "AI/LLM Phase 2 assets present."
