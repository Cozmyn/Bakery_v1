#!/usr/bin/env bash
set -euo pipefail

backend_test_count=$(find backend.Tests -maxdepth 1 -name '*Tests.cs' | wc -l | tr -d ' ')
frontend_test_count=$(find frontend/src -name '*.test.mjs' | wc -l | tr -d ' ')
golden_case_count=$(python3 - <<'PY'
import json
from pathlib import Path
p = Path('backend.Tests/TestData/ai_advisor_golden_cases.json')
if not p.exists():
    print(0)
else:
    print(len(json.loads(p.read_text()).get('cases', [])))
PY
)

min_backend=${MIN_BACKEND_TEST_FILES:-10}
min_frontend=${MIN_FRONTEND_TEST_FILES:-2}
min_golden=${MIN_AI_GOLDEN_CASES:-3}

if [ "$backend_test_count" -lt "$min_backend" ]; then
  echo "Expected at least $min_backend backend test files, found $backend_test_count" >&2
  exit 1
fi

if [ "$frontend_test_count" -lt "$min_frontend" ]; then
  echo "Expected at least $min_frontend frontend test files, found $frontend_test_count" >&2
  exit 1
fi

if [ "$golden_case_count" -lt "$min_golden" ]; then
  echo "Expected at least $min_golden AI golden replay cases, found $golden_case_count" >&2
  exit 1
fi

echo "Test inventory OK: backend_test_files=$backend_test_count frontend_test_files=$frontend_test_count ai_golden_cases=$golden_case_count"
