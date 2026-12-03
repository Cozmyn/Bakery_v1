#!/usr/bin/env bash
set -euo pipefail
API_BASE="${API_BASE:-https://localhost:6443}"
curl_args=(-fsS)
case "$API_BASE" in
  https://*) curl_args=(-k -fsS) ;;
esac

echo "[demo-smoke] live health"
curl "${curl_args[@]}" "$API_BASE/health/live" >/dev/null

echo "[demo-smoke] ready health"
curl "${curl_args[@]}" "$API_BASE/health/ready" >/dev/null

echo "[demo-smoke] csrf + login + products + simulator status"
COOKIE_JAR="$(mktemp)"
trap 'rm -f "$COOKIE_JAR"' EXIT
csrf_json="$(curl "${curl_args[@]}" -c "$COOKIE_JAR" "$API_BASE/auth/csrf")"
csrf_token="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("token", ""))' <<< "$csrf_json")"
csrf_header="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("headerName", "X-CSRF-Token"))' <<< "$csrf_json")"
login_json="$(EMAIL='admin@local' PASSWORD='Admin' curl "${curl_args[@]}" -b "$COOKIE_JAR" -c "$COOKIE_JAR" \
  -H "Content-Type: application/json" \
  -H "$csrf_header: $csrf_token" \
  -d '{"email":"admin@local","password":"Admin"}' \
  "$API_BASE/auth/login")"
token="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("token", ""))' <<< "$login_json")"
[ -n "$token" ] || { echo "[demo-smoke] login failed"; exit 1; }
products_count="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -H "Authorization: Bearer $token" "$API_BASE/products" | python3 -c 'import json,sys; print(len(json.load(sys.stdin)))')"
[ "$products_count" -ge 1 ] || { echo "[demo-smoke] no products found"; exit 1; }
curl "${curl_args[@]}" -b "$COOKIE_JAR" -H "Authorization: Bearer $token" "$API_BASE/sim/status" >/dev/null

echo "[demo-smoke] browser navigation and acquisition API routing"
for page in /login /live /products /acquisition /ai-advisor /analytics /alerts /audit /oee /reports /dashboard /sessions /users; do
  curl "${curl_args[@]}" -H 'Accept: text/html' "$API_BASE$page" | python3 -c 'import sys; s=sys.stdin.read().lower(); assert "<html" in s and "</html>" in s, "Expected SPA HTML"'
done
for endpoint in /acquisition/devices /acquisition/encoders /products; do
  curl "${curl_args[@]}" -b "$COOKIE_JAR" -H "Authorization: Bearer $token" -H 'Accept: application/json' "$API_BASE$endpoint" | python3 -c 'import json,sys; assert isinstance(json.load(sys.stdin), list), "Expected API array"'
done
echo "[demo-smoke] SignalR negotiation"
# Refresh CSRF after login, in case the server rotated the cookie.
csrf_json="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -c "$COOKIE_JAR" "$API_BASE/auth/csrf")"
csrf_token="$(python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])' <<< "$csrf_json")"
csrf_header="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("headerName", "X-CSRF-Token"))' <<< "$csrf_json")"
curl "${curl_args[@]}" -X POST -b "$COOKIE_JAR" -H "Authorization: Bearer $token" -H "$csrf_header: $csrf_token" "$API_BASE/live/hub/negotiate?negotiateVersion=1" | python3 -c 'import json,sys; assert json.load(sys.stdin).get("connectionToken"), "Expected SignalR connection token"'

echo "[demo-smoke] passed"
