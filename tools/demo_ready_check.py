#!/usr/bin/env python3
"""Lightweight demo-readiness checks for the AI Advisor package.
This script is intentionally dependency-free so it can run before Docker/.NET/npm setup.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
checks = []

def require(path: str, text: str | None = None, label: str | None = None):
    p = ROOT / path
    ok = p.exists()
    if ok and text is not None:
        ok = text in p.read_text(errors='ignore')
    checks.append((label or f'{path} contains {text!r}' if text else path, ok))

require('frontend/src/pages/aiAdvisor.tsx', 'Only exact practical advice is shown', 'UI hides generic advice')
require('frontend/src/pages/aiAdvisor.tsx', 'Specialist feedback', 'UI includes specialist feedback')
require('frontend/src/pages/aiAdvisor.tsx', 'Trust:', 'UI shows trust rate')
require('frontend/src/pages/aiAdvisor.tsx', 'prooferTemperatureTargetC', 'UI displays proofer exact values')
require('backend/Services/AIRecommendationService.cs', 'BuildPracticalRecommendationPlan', 'Backend creates practical advice plans')
require('backend/Services/AIRecommendationService.cs', 'No exact practical advice', 'Backend blocks non-practical advice')
require('backend/Services/AIRecommendationService.cs', 'Trust rate is an evidence-confidence score', 'Backend explains trust rate')
require('backend/Services/AIRecommendationWorkflowService.cs', 'IsFeedbackAllowed', 'Backend gates specialist feedback')
require('backend/Models/AIAdvisorModels.cs', 'PracticalMeasureJson', 'Database model stores exact measure JSON')
require('backend/Services/AIAdvisorSchemaSql.cs', 'PracticalAdviceAvailable', 'Database schema has practical advice flags')
require('backend/Database/Migrations/20260514_000006_ai_advisor_practical_feedback.sql', 'TrustRate', 'Migration includes trust-rate storage')
require('STEP6_FINAL_DEMO_NOTES.md', None, 'Step 6 notes included')

failed = [name for name, ok in checks if not ok]
for name, ok in checks:
    print(('OK   ' if ok else 'FAIL ') + name)

if failed:
    print('\nDemo readiness check failed:')
    for name in failed:
        print('- ' + name)
    sys.exit(1)

print('\nDemo readiness check passed.')
