#!/usr/bin/env python3
"""Enforce a Cobertura line-rate floor for release evidence.

The initial Step 8 floor is intentionally modest and configurable. Raise
MIN_LINE_COVERAGE toward 0.70 as the AI service suite grows.
"""
from __future__ import annotations

import os
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

pattern_root = Path(os.environ.get("COVERAGE_ROOT", "artifacts/test-results/backend"))
minimum = float(os.environ.get("MIN_LINE_COVERAGE", "0.20"))
files = list(pattern_root.glob("**/coverage.cobertura.xml"))
if not files:
    print(f"No coverage.cobertura.xml files found under {pattern_root}", file=sys.stderr)
    sys.exit(1)

best = max(files, key=lambda p: p.stat().st_mtime)
root = ET.parse(best).getroot()
line_rate = float(root.attrib.get("line-rate", "0"))
print(f"Cobertura line-rate={line_rate:.4f}; required floor={minimum:.4f}; file={best}")
if line_rate < minimum:
    print("Coverage floor failed. Add tests or lower MIN_LINE_COVERAGE only with release-manager approval.", file=sys.stderr)
    sys.exit(1)
