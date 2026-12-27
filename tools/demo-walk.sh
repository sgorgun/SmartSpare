#!/usr/bin/env bash
# =============================================================================
# Read-only walk of the reviewers' demo (docs/demo/DEMO_SCRIPT.md) against a deployment:
#
#   DEMO_USER_PASSWORD=... tools/demo-walk.sh <gateway-url>
#
# Signs in as each demo user of the script, as the browser does (antiforgery token, then POST /bff/login), and reads
# what each step of the script shows: the services waking, the fleet's walkthrough machine, the forecast runs and models,
# the CP-4821 transfer story, the purchase orders, the stock at KLP, the KPI dashboard and the audit ledger. It changes
# nothing: no decision, order, sale or forecast run, so the showcase stays as the reviewers will find it. Prints one
# Markdown table row per check and exits 1 if any check fails. Run by demo-walk.yml; never prints the password.
# =============================================================================
set -euo pipefail

if [ $# -ne 1 ]; then
  echo "usage: DEMO_USER_PASSWORD=... $0 <gateway-url>" >&2
  exit 2
fi
URL="${1%/}"
[ -n "${DEMO_USER_PASSWORD:-}" ] || { echo "DEMO_USER_PASSWORD is not set" >&2; exit 2; }

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
jar="$work/cookies"
failed=0

row() { echo "| $1 | $2 | $3 | $4 |"; }
check() { # check <step> <user> <what> <condition result> <detail>
  if [ "$4" = ok ]; then row "$1" "$2" "$3" "ok: $5"; else row "$1" "$2" "$3" "**FAILED**: $5"; failed=1; fi
}

# get <path>: the status code; the body goes to $work/body.
get() { curl --silent --output "$work/body" --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' "$URL$1" || echo 000; }

sign_in() { # sign_in <user>: a fresh session for that user; the status of POST /bff/login.
  local token login
  rm -f "$jar"
  curl --silent --output /dev/null --cookie-jar "$jar" --max-time 120 "$URL/" || true
  token="$(curl --silent --cookie "$jar" --cookie-jar "$jar" --max-time 120 "$URL/bff/antiforgery" | jq -r .requestToken)"
  login="$(jq -n --arg u "$1" --arg p "$DEMO_USER_PASSWORD" '{userName: $u, password: $p, rememberMe: false}')"
  curl --silent --output /dev/null --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' \
    -X POST -H "Content-Type: application/json" -H "X-XSRF-TOKEN: $token" --data "$login" "$URL/bff/login" || echo 000
}

as() { # as <step> <user>: signs in and records the result.
  local status
  status="$(sign_in "$2")"
  [ "$status" = 204 ] && [ "$(get /bff/me)" = 200 ] && [ "$(jq -r .isAuthenticated "$work/body")" = true ] \
    && check "$1" "$2" "sign-in" ok "roles $(jq -r '[.roles[]?] | join(", ")' "$work/body")" \
    || check "$1" "$2" "sign-in" failed "POST /bff/login answered $status"
}

ok_if() { if eval "$1"; then echo ok; else echo failed; fi; }

echo "| Step | User | Check | Result |"
echo "|---|---|---|---|"

# 1. The version and the services waking (anonymous).
status="$(get /bff/version)"
check 1 "(anonymous)" "GET /bff/version" "$(ok_if '[ "$status" = 200 ]')" "$(jq -r '"\(.version) (\(.commit // "no commit"))"' "$work/body" 2>/dev/null || echo "$status")"
status="$(get /warmup)"
check 1 "(anonymous)" "GET /warmup" "$(ok_if '[ "$status" = 200 ] && [ "$(jq "[.[] | select(.status != 200)] | length" "$work/body")" = 0 ]')" \
  "$(jq -r 'map("\(.service) \(.status) in \(.milliseconds) ms") | join("; ")' "$work/body" 2>/dev/null || echo "$status")"

# 2. Fleet: the walkthrough machine and the maintenance due list.
as 2 mantas.petrauskas
status="$(get '/api/v1/fleet/machines?search=FT724KLP2024DEMO')"
check 2 mantas.petrauskas "machine FT724KLP2024DEMO" "$(ok_if '[ "$status" = 200 ] && grep -q FT724KLP2024DEMO "$work/body"')" "answered $status"
status="$(get '/api/v1/fleet/maintenance/due')"
check 2 mantas.petrauskas "maintenance due" "$(ok_if '[ "$status" = 200 ]')" "answered $status, $(jq -r '(.items // .) | length' "$work/body" 2>/dev/null) machine plans due"

# 3. Forecast runs and the model screen.
as 3 ignas.zukauskas
status="$(get '/api/v1/forecasting/runs?take=10')"
check 3 ignas.zukauskas "a succeeded forecast run" "$(ok_if '[ "$status" = 200 ] && [ "$(jq "[.[] | select(.status == \"Succeeded\")] | length" "$work/body")" -gt 0 ]')" \
  "$(jq -r '[.[] | select(.status == "Succeeded")][0] | "run \(.id), \(.seriesCount) series, \(.recommendations) proposals, finished \(.finishedAt)"' "$work/body" 2>/dev/null || echo "$status")"
status="$(get /api/v1/forecasting/models)"
check 3 ignas.zukauskas "models" "$(ok_if '[ "$status" = 200 ] && [ "$(jq length "$work/body")" -gt 0 ]')" "answered $status, $(jq length "$work/body" 2>/dev/null) model versions"
status="$(get /api/v1/forecasting/policy)"
check 3 ignas.zukauskas "served policy" "$(ok_if '[ "$status" = 200 ]')" "answered $status"

# 4. The decision card and the CP-4821 transfer KLP -> PNV.
as 4 tomas.radzevicius
status="$(get '/api/v1/inventory/warehouses?search=PNV')"
pnv="$(jq -r '[(.items // .)[] | select(.code == "PNV")][0].id // empty' "$work/body" 2>/dev/null || true)"
check 4 tomas.radzevicius "hub PNV" "$(ok_if '[ -n "$pnv" ]')" "id ${pnv:-not found} (answered $status)"
counts=""
for s in open accepted overridden rejected expired; do
  get "/api/v1/forecasting/recommendations?status=$s&take=500" > /dev/null
  counts="$counts$s $(jq length "$work/body" 2>/dev/null || echo '?'), "
done
row 4 tomas.radzevicius "recommendations by status (500 = at least)" "${counts%, }"
# The demo data accepts the card (T002), and decided cards never expire, so it is found among the accepted ones, as a
# reviewer finds it with the page's filters (status Accepted, kind Transfer, hub PNV).
status="$(get "/api/v1/forecasting/recommendations?status=accepted&kind=transfer&warehouseId=${pnv:-0}&take=500")"
cp="$(jq -c '[.[] | select(.oemPartNumber == "CP-4821" and .donorHub == "KLP")][0] // empty' "$work/body" 2>/dev/null || true)"
# A later forecast run may propose CP-4821 again beside the accepted card: a fact to know before a demo, not a failure.
open_status="$(get "/api/v1/forecasting/recommendations?status=open&search=CP-4821&take=500")"
row 4 tomas.radzevicius "open CP-4821 cards" "answered $open_status: $(jq -r 'map("\(.kind) to \(.hub) from \(.donorHub // "supplier"): \(.recommendedQuantity)") | if length == 0 then "none" else join("; ") end' "$work/body" 2>/dev/null)"
check 4 tomas.radzevicius "CP-4821 KLP→PNV card" "$(ok_if '[ "$status" = 200 ] && [ -n "$cp" ]')" \
  "$( [ -n "$cp" ] && jq -r '"recommendation \(.id), \(.status), \(.recommendedQuantity) units, saving \(.savingEur // "n/a") EUR"' <<< "$cp" || echo "none among PNV's accepted transfer proposals (answered $status)")"
if [ -n "$cp" ]; then
  status="$(get "/api/v1/forecasting/recommendations/$(jq -r .id <<< "$cp")/explanation")"
  check 4 tomas.radzevicius "its explanation" "$(ok_if '[ "$status" = 200 ]')" "answered $status"
fi
if [ -z "$cp" ]; then
  # Facts for the owner when the showcase is missing (finding R13): CP-4821's transfer cards at PNV in every status, its
  # cards at any hub among the newest of each status, the KLP to PNV transfers in any state, and its series at PNV.
  found=""
  for s in open accepted overridden rejected expired; do
    get "/api/v1/forecasting/recommendations?status=$s&kind=transfer&warehouseId=${pnv:-0}&take=500" > /dev/null
    found="$found$(jq -r '[.[] | select(.oemPartNumber == "CP-4821")] | map("\(.status) from \(.donorHub // "?") (\(.createdAt[0:10]))") | join("; ")' "$work/body" 2>/dev/null)"
  done
  row 4 tomas.radzevicius "CP-4821 transfer cards at PNV, any status" "${found:-none}"
  found=""
  for s in open accepted overridden rejected; do
    get "/api/v1/forecasting/recommendations?status=$s&take=500" > /dev/null
    found="$found$(jq -r '[.[] | select(.oemPartNumber == "CP-4821")] | map("\(.kind) \(.status) at \(.hub) from \(.donorHub // "supplier"): \(.recommendedQuantity) units, net \(.netPosition) = position - (a \(.baseDemand) + b \(.maintenance) + c \(.leadTimeBuffer) + d \(.safetyStock))") | join("; ")' "$work/body" 2>/dev/null)"
  done
  row 4 tomas.radzevicius "CP-4821 cards at any hub (newest 500 per status)" "${found:-none}"
  get "/api/v1/inventory/transfers?warehouseId=${pnv:-0}&pageSize=100" > /dev/null
  row 4 tomas.radzevicius "KLP→PNV transfers, any state (newest 100 at PNV)" \
    "$(jq -r '[(.items // .)[] | select(.fromWarehouseCode == "KLP" and .toWarehouseCode == "PNV")] | map("\(.number) \(.status) \(.createdAt[0:10])") | join("; ")' "$work/body" 2>/dev/null)"
  get "/api/v1/inventory/parts?search=CP-4821&pageSize=5" > /dev/null
  part="$(jq -r '[(.items // .)[] | select(.oemPartNumber? == "CP-4821" or .partNumber? == "CP-4821" or .number? == "CP-4821")][0].id // (.items // .)[0].id // empty' "$work/body" 2>/dev/null || true)"
  status="$(get "/api/v1/forecasting/series?warehouseId=${pnv:-0}&partId=${part:-0}")"
  row 4 tomas.radzevicius "CP-4821 series at PNV" "part ${part:-not found}, answered $status: $(jq -c 'to_entries | map(select(.value | type != "array")) | from_entries' "$work/body" 2>/dev/null | cut -c1-300)"
  # The stock side of the engine (finding R14): CP-4821's stock at every hub, its series at every hub (the next 12 weeks
  # of base and maintenance forecast, safety stock, reorder point) and the routes into PNV.
  status="$(get '/api/v1/inventory/stock?search=CP-4821&pageSize=50')"
  hubs="$(jq -r '[(.items // .)[] | select(.oemPartNumber == "CP-4821") | .warehouseId] | map(tostring) | join(" ")' "$work/body" 2>/dev/null || true)"
  row 4 tomas.radzevicius "CP-4821 stock per hub" "answered $status: $(jq -r '[(.items // .)[] | select(.oemPartNumber == "CP-4821")] | map("\(.warehouseCode) on hand \(.onHand), reserved \(.reserved), available \(.available), in transit \(.inTransit), safety \(.safetyStock), max \(.maxStock // "none")") | join("; ")' "$work/body" 2>/dev/null)"
  found=""
  for h in $hubs; do
    status="$(get "/api/v1/forecasting/series?warehouseId=$h&partId=${part:-0}")"
    found="$found$(jq -r '"\(.hub) \(.method // "none")/\(.demandClass // "-"): base 12 w \([.forecast[:12][].base] | add // 0), maintenance 12 w \([.forecast[:12][].maintenance] | add // 0), safety \(.safetyStock), reorder point \(.reorderPoint); "' "$work/body" 2>/dev/null || echo "hub $h answered $status; ")"
  done
  row 4 tomas.radzevicius "CP-4821 series per hub (latest run)" "${found:-none}"
  status="$(get "/api/v1/inventory/warehouses/${pnv:-0}/routes")"
  row 4 tomas.radzevicius "routes into PNV" "answered $status: $(jq -r '[(.items // .)[] | select(.toCode == "PNV")] | map("\(.fromCode) \(.transitHours) h, \(.transportCostEur) EUR\(if .isArchived then ", archived" else "" end)") | join("; ")' "$work/body" 2>/dev/null)"
fi
status="$(get "/api/v1/inventory/transfers?warehouseId=${pnv:-0}&status=received&pageSize=100")"
klp="$(jq -r '[(.items // .)[] | select(.fromWarehouseCode == "KLP" and .toWarehouseCode == "PNV")] | group_by(.status) | map("\(length) \(.[0].status)") | join(", ")' "$work/body" 2>/dev/null || true)"
check 4 tomas.radzevicius "KLP→PNV transfers received" "$(ok_if '[ "$status" = 200 ] && [ -n "$klp" ]')" \
  "${klp:-none} (PNV received $(jq -r '.totalCount // ((.items // .) | length)' "$work/body" 2>/dev/null) transfers; answered $status)"

# 5. Purchase orders (the four-eyes rule needs a second person: the brand manager approves).
as 5 ignas.zukauskas
status="$(get /api/v1/procurement/purchase-orders)"
check 5 ignas.zukauskas "purchase orders" "$(ok_if '[ "$status" = 200 ]')" \
  "$(jq -r '[.. | objects | select(has("status") and has("number"))] | group_by(.status) | map("\(length) \(.[0].status)") | join(", ")' "$work/body" 2>/dev/null || echo "$status")"
status="$(get /api/v1/procurement/approval-thresholds)"
check 5 ignas.zukauskas "approval thresholds" "$(ok_if '[ "$status" = 200 ]')" "answered $status"
as 5 rasa.kazlauskiene

# 6. The counter sale's stock position: CP-4821 at KLP.
as 6 egle.stankeviciute
status="$(get '/api/v1/inventory/stock?search=CP-4821')"
check 6 egle.stankeviciute "CP-4821 stock at KLP" "$(ok_if '[ "$status" = 200 ] && grep -q "KLP" "$work/body"')" "answered $status"

# 7-8. The KPI dashboard and the audit ledger.
as 7 vida.mockute
status="$(get /api/v1/reporting/kpis)"
check 7 vida.mockute "KPI dashboard" "$(ok_if '[ "$status" = 200 ]')" \
  "$(jq -r '[.. | objects | select(has("code") and has("status"))] | map("\(.code) \(.status)") | join(", ")' "$work/body" 2>/dev/null || echo "$status")"
row 7 vida.mockute "KPI-03, computing time" "$(jq -r '[.. | objects | select(.code? == "KPI-03")][0] | "\(.value) \(.unit), as of \(.asOf)"' "$work/body" 2>/dev/null)"
status="$(get '/api/v1/reporting/audit?limit=5')"
check 8 vida.mockute "audit ledger" "$(ok_if '[ "$status" = 200 ]')" "answered $status"

exit "$failed"
