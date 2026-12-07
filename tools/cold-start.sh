#!/usr/bin/env bash
# =============================================================================
# Measures what a reviewer waits for after the apps have been idle (README "Cloud (Azure)", ADR 0009 amendment 3):
#
#   DEMO_USER_PASSWORD=... tools/cold-start.sh <resource-group> <gateway-url> [user] [pause-seconds] [typing-seconds]
#
# 1. Records every app's replica count and refuses to measure unless all six services are at zero (the gateway and
#    Identity may be running in an always-on window).
# 2. Times the first page (GET /) and, as the web app does when the sign-in page loads, GET /bff/me, which wakes the services
#    (ADR 0009 amendment 5); waits typing-seconds (default 8: the user types the name and password); then times the sign-in
#    (POST /bff/login) as the demo user (default tomas.radzevicius, who sees every area).
# 3. Waits pause-seconds (default 10: the user looks at the start page), then times the first request of each module page
#    in the order a reviewer opens them: Parts, Stock, Purchase orders, Service orders, Forecasting; then each again, warm.
# Prints a Markdown table. The password comes from the environment and is never printed.
# =============================================================================
set -euo pipefail

if [ $# -lt 2 ]; then
  echo "usage: DEMO_USER_PASSWORD=... $0 <resource-group> <gateway-url> [user] [pause-seconds] [typing-seconds]" >&2
  exit 2
fi
GROUP="$1"
URL="${2%/}"
USER_NAME="${3:-tomas.radzevicius}"
PAUSE="${4:-10}"
TYPING="${5:-8}"
[ -n "${DEMO_USER_PASSWORD:-}" ] || { echo "DEMO_USER_PASSWORD is not set" >&2; exit 2; }

jar="$(mktemp)"
body="$(mktemp)"
trap 'rm -f "$jar" "$body"' EXIT

echo "== replicas before the measurement"
busy=""
for app in gateway identity inventory fleet procurement forecasting reporting; do
  count="$(az containerapp replica list --name "$app" --resource-group "$GROUP" --query "length(@)" --output tsv)"
  echo "   $app: $count"
  case "$app" in gateway | identity) ;; *) [ "$count" = 0 ] || busy="$busy $app" ;; esac
done
if [ -n "$busy" ]; then
  echo "== not idle:$busy still running; measure after 40 minutes without traffic" >&2
  exit 3
fi

# time_request <label> <curl arguments...>: one request, prints "| label | status | seconds |".
time_request() {
  local label="$1"
  shift
  local result
  result="$(curl --silent --output "$body" --cookie "$jar" --cookie-jar "$jar" --max-time 120 \
    --write-out '%{http_code} %{time_total}' "$@" || echo "000 0")"
  printf '| %s | %s | %.1f s |\n' "$label" "${result% *}" "${result#* }"
}

echo
echo "| Step | Status | Time |"
echo "|---|---|---|"
time_request "First page (GET /)" "$URL/"
time_request "The app asks who is signed in (GET /bff/me)" "$URL/bff/me"
sleep "$TYPING"
token="$(curl --silent --cookie "$jar" --cookie-jar "$jar" --max-time 120 "$URL/bff/antiforgery" | jq -r .requestToken)"
login="$(jq -n --arg u "$USER_NAME" --arg p "$DEMO_USER_PASSWORD" '{userName: $u, password: $p, rememberMe: false}')"
time_request "Sign-in (POST /bff/login)" -X POST -H "Content-Type: application/json" -H "X-XSRF-TOKEN: $token" \
  --data "$login" "$URL/bff/login"
unset login
sleep "$PAUSE"

pages=(
  "Parts|/api/v1/inventory/parts"
  "Stock|/api/v1/inventory/stock"
  "Purchase orders|/api/v1/procurement/purchase-orders"
  "Service orders|/api/v1/fleet/service-orders"
  "Forecasting|/api/v1/forecasting/models"
)
for page in "${pages[@]}"; do
  time_request "${page%%|*}, first visit" "$URL${page#*|}"
done
for page in "${pages[@]}"; do
  time_request "${page%%|*}, warm" "$URL${page#*|}"
done
