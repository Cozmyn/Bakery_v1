#!/usr/bin/env bash
set -euo pipefail

read_demo_env() {
  local key="$1"
  if [ -f .env.demo ]; then
    grep -E "^${key}=" .env.demo | tail -n 1 | cut -d= -f2- || true
  fi
}

API_BASE="${API_BASE:-https://localhost:6443}"
EMAIL="${DEMO_ADMIN_EMAIL:-admin@local}"
PASSWORD="${DEMO_ADMIN_PASSWORD:-Admin}"
PRODUCT_CODE="${DEMO_SIM_PRODUCT_CODE:-$(read_demo_env DEMO_SIM_PRODUCT_CODE)}"
PRODUCT_CODE="${PRODUCT_CODE:-BRD-WHT-500}"
export EMAIL PASSWORD PRODUCT_CODE
COOKIE_JAR="$(mktemp)"
trap 'rm -f "$COOKIE_JAR"' EXIT

curl_args=(-fsS)
case "$API_BASE" in
  https://*) curl_args=(-k -fsS) ;;
esac

csrf_json="$(curl "${curl_args[@]}" -c "$COOKIE_JAR" "$API_BASE/auth/csrf")"
csrf_token="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("token", ""))' <<< "$csrf_json")"
csrf_header="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("headerName", "X-CSRF-Token"))' <<< "$csrf_json")"

login_json="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -c "$COOKIE_JAR" \
  -H "Content-Type: application/json" \
  -H "$csrf_header: $csrf_token" \
  -d "$(python3 -c 'import json,os; print(json.dumps({"email":os.environ["EMAIL"],"password":os.environ["PASSWORD"]}))')" \
  "$API_BASE/auth/login")"

token="$(python3 -c 'import json,sys; print(json.load(sys.stdin).get("token", ""))' <<< "$login_json")"
if [ -z "$token" ]; then
  echo "[demo] Login did not return an access token."
  echo "$login_json"
  exit 1
fi

products_json="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -H "Authorization: Bearer $token" "$API_BASE/products")"
product_id="$(python3 -c 'import json,os,sys; data=json.load(sys.stdin); code=os.environ["PRODUCT_CODE"].lower(); match=next((p for p in data if str(p.get("code","")).lower()==code), data[0] if data else None); print(match.get("id", "") if match else "")' <<< "$products_json")"
product_label="$(python3 -c 'import json,os,sys; data=json.load(sys.stdin); code=os.environ["PRODUCT_CODE"].lower(); match=next((p for p in data if str(p.get("code","")).lower()==code), data[0] if data else None); print((match.get("code", "")+" - "+match.get("name", "")).strip(" -") if match else "")' <<< "$products_json")"
if [ -z "$product_id" ]; then
  echo "[demo] No demo product found. Check that Seed__EnableDemoSeed=true and migrations/seed completed."
  exit 1
fi

status_json="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -H "Authorization: Bearer $token" "$API_BASE/sim/status" || true)"
if python3 -c 'import json,sys; data=json.load(sys.stdin); raise SystemExit(0 if data.get("running") else 1)' <<< "$status_json" >/dev/null 2>&1; then
  echo "[demo] Simulator is already running."
  echo "$status_json"
  exit 0
fi

start_json="$(curl "${curl_args[@]}" -b "$COOKIE_JAR" -c "$COOKIE_JAR" \
  -H "Authorization: Bearer $token" \
  -H "Content-Type: application/json" \
  -H "$csrf_header: $csrf_token" \
  -d "$(PRODUCT_ID="$product_id" python3 -c 'import json,os; print(json.dumps({"productId":os.environ["PRODUCT_ID"]}))')" \
  "$API_BASE/sim/start")"

echo "$start_json"
echo "[demo] Simulator requested for $product_label."
echo "[demo] Open $API_BASE/live for live production and $API_BASE/ai-advisor for AI Advisor."
