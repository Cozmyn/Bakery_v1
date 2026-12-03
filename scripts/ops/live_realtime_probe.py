#!/usr/bin/env python3
"""Probe the Phase 2 live realtime endpoints from an operator workstation or CI runner.

The live endpoints are authenticated in production. Provide either --bearer-token or --cookie
when probing a secured environment. The script performs only GET requests and does not
modify production data.
"""

from __future__ import annotations

import argparse
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from typing import Dict, List, Tuple


def build_headers(args: argparse.Namespace) -> Dict[str, str]:
    headers: Dict[str, str] = {"Accept": "application/json"}
    if args.bearer_token:
        headers["Authorization"] = f"Bearer {args.bearer_token}"
    if args.cookie:
        headers["Cookie"] = args.cookie
    return headers


def get_json(url: str, headers: Dict[str, str], timeout: float) -> Tuple[int, object]:
    request = urllib.request.Request(url, headers=headers, method="GET")
    with urllib.request.urlopen(request, timeout=timeout) as response:
        payload = response.read().decode("utf-8")
        return response.status, json.loads(payload) if payload else None


def read_sse(url: str, headers: Dict[str, str], timeout: float, max_events: int) -> List[str]:
    sse_headers = dict(headers)
    sse_headers["Accept"] = "text/event-stream"
    request = urllib.request.Request(url, headers=sse_headers, method="GET")
    deadline = time.monotonic() + timeout
    events: List[str] = []
    current: List[str] = []

    with urllib.request.urlopen(request, timeout=timeout) as response:
        while time.monotonic() < deadline and len(events) < max_events:
            line = response.readline()
            if not line:
                break
            decoded = line.decode("utf-8", errors="replace").rstrip("\r\n")
            if decoded == "":
                if current:
                    events.append("\n".join(current))
                    current = []
                continue
            if decoded.startswith(":"):
                continue
            current.append(decoded)

    return events


def main() -> int:
    parser = argparse.ArgumentParser(description="Probe Bakery AI Advisor live realtime endpoints.")
    parser.add_argument("--base-url", required=True, help="Backend base URL, for example https://bakery.example.com")
    parser.add_argument("--bearer-token", default="", help="Optional bearer token for authenticated environments")
    parser.add_argument("--cookie", default="", help="Optional Cookie header value for authenticated browser-session probing")
    parser.add_argument("--last-event-id", default="", help="Optional last event id to test bounded replay")
    parser.add_argument("--timeout", type=float, default=10.0, help="Timeout in seconds for each request")
    parser.add_argument("--max-stream-events", type=int, default=3, help="Maximum SSE events to read before exiting")
    parser.add_argument("--output", default="", help="Optional JSON output report path")
    args = parser.parse_args()

    base_url = args.base_url.rstrip("/")
    headers = build_headers(args)
    report: Dict[str, object] = {
        "baseUrl": base_url,
        "checkedAtUtc": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
        "snapshot": None,
        "replay": None,
        "stream": None,
        "errors": [],
    }

    try:
        status, snapshot = get_json(f"{base_url}/live/realtime/snapshot", headers, args.timeout)
        report["snapshot"] = {"status": status, "hasPayload": snapshot is not None}
    except (urllib.error.URLError, urllib.error.HTTPError, TimeoutError, json.JSONDecodeError) as exc:
        report["errors"].append({"step": "snapshot", "error": str(exc)})

    replay_query = {"count": "5"}
    if args.last_event_id:
        replay_query["afterEventId"] = args.last_event_id
    replay_url = f"{base_url}/live/realtime/replay?{urllib.parse.urlencode(replay_query)}"
    try:
        status, replay = get_json(replay_url, headers, args.timeout)
        count = replay.get("count") if isinstance(replay, dict) else None
        report["replay"] = {"status": status, "count": count}
    except (urllib.error.URLError, urllib.error.HTTPError, TimeoutError, json.JSONDecodeError) as exc:
        report["errors"].append({"step": "replay", "error": str(exc)})

    stream_query = {}
    if args.last_event_id:
        stream_query["lastEventId"] = args.last_event_id
    stream_url = f"{base_url}/live/realtime/stream"
    if stream_query:
        stream_url = f"{stream_url}?{urllib.parse.urlencode(stream_query)}"
    try:
        events = read_sse(stream_url, headers, args.timeout, args.max_stream_events)
        report["stream"] = {"eventBlocksRead": len(events), "samples": events[:2]}
    except (urllib.error.URLError, urllib.error.HTTPError, TimeoutError) as exc:
        report["errors"].append({"step": "stream", "error": str(exc)})

    output = json.dumps(report, indent=2, sort_keys=True)
    if args.output:
        with open(args.output, "w", encoding="utf-8") as handle:
            handle.write(output + "\n")
    else:
        print(output)

    return 1 if report["errors"] else 0


if __name__ == "__main__":
    sys.exit(main())
