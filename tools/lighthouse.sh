#!/usr/bin/env bash
# =============================================================================
# Lighthouse on a deployed SmartSpare (FRONTEND.md 9.1, #582): the method of the baseline of 11 December 2026, three runs
# per page and form factor, the median reported. Desktop uses --preset=desktop; mobile is Lighthouse's default (a
# mid-range phone, slow 4G, 4x CPU slowdown).
#
#   tools/lighthouse.sh <base-url>                      the sign-in page only
#   DEMO_USER_PASSWORD=... tools/lighthouse.sh <url>     also two signed-in pages, as the planner ignas.zukauskas
#
# The signed-in runs send the session cookie the BFF issued after POST /bff/login (as tools/demo-walk.sh signs in); the
# cookie never reaches the output. Needs curl, jq, node (npx) and Chrome (CHROME_PATH, or the one Lighthouse finds).
# Writes TestResults/lighthouse/lighthouse.md and the JSON reports; prints the table.
# =============================================================================
set -euo pipefail

if [ $# -ne 1 ]; then
  echo "usage: $0 <base-url>" >&2
  exit 2
fi
URL="${1%/}"
RUNS="${RUNS:-3}"
OUT="${OUT:-TestResults/lighthouse}"
mkdir -p "$OUT"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

headers='{}'
pages=(/login)
if [ -n "${DEMO_USER_PASSWORD:-}" ]; then
  jar="$work/cookies"
  curl --silent --output /dev/null --cookie-jar "$jar" --max-time 120 "$URL/" || true
  token="$(curl --silent --cookie "$jar" --cookie-jar "$jar" --max-time 120 "$URL/bff/antiforgery" | jq -r .requestToken)"
  login="$(jq -n --arg u ignas.zukauskas --arg p "$DEMO_USER_PASSWORD" '{userName: $u, password: $p, rememberMe: false}')"
  status="$(curl --silent --output /dev/null --cookie "$jar" --cookie-jar "$jar" --max-time 120 --write-out '%{http_code}' \
    -X POST -H "Content-Type: application/json" -H "X-XSRF-TOKEN: $token" --data "$login" "$URL/bff/login" || echo 000)"
  if [ "$status" != 204 ]; then
    echo "sign-in answered $status" >&2
    exit 1
  fi
  cookie="$(awk '$6 == "__Host-SmartSpare" { print $6 "=" $7 }' "$jar")"
  headers="$(jq -cn --arg c "$cookie" '{Cookie: $c}')"
  pages+=(/forecasting/recommendations /inventory)
  # Wake the services the signed-in pages call, so a cold start is not measured.
  curl --silent --output /dev/null --max-time 180 "$URL/warmup" || true
fi

flags=(--headless=new --no-sandbox --disable-gpu)
# LCP is Lighthouse's simulated value (throttlingMethod "simulate": the page's request graph replayed at slow 4G and a 4x
# slower CPU); "LCP observed" is what the run itself measured on the unthrottled runner (FRONTEND.md 9.9).
table="| Page | Form factor | Performance (runs) | FCP | LCP | LCP observed | TBT | Transferred |
|---|---|---:|---:|---:|---:|---:|---:|"
for page in "${pages[@]}"; do
  for factor in desktop mobile; do
    scores=()
    for run in $(seq 1 "$RUNS"); do
      name="$(echo "$page" | tr '/' '_')-$factor-$run"
      preset=()
      [ "$factor" = desktop ] && preset=(--preset=desktop)
      extra=()
      [ "$page" != /login ] && extra=(--extra-headers="$headers")
      npx --yes lighthouse@12 "$URL$page" "${preset[@]}" "${extra[@]}" --output=json --output-path="$OUT/$name.json" \
        --chrome-flags="${flags[*]}" --quiet >/dev/null 2>&1
      scores+=("$OUT/$name.json")
    done
    row="$(python3 - "page:$page" "$factor" "${scores[@]}" <<'PY'
import json, statistics, sys
page, factor, files = sys.argv[1].removeprefix("page:"), sys.argv[2], sys.argv[3:]
runs = [json.load(open(f, encoding="utf-8")) for f in files]
perf = [round(r["categories"]["performance"]["score"] * 100) for r in runs]
mid = sorted(range(len(runs)), key=lambda i: perf[i])[len(runs) // 2]
a = runs[mid]["audits"]
ms = lambda k: f"{a[k]['numericValue'] / 1000:.2f} s"
observed = a["metrics"]["details"]["items"][0].get("observedLargestContentfulPaint")
seen = f"{observed / 1000:.2f} s" if observed is not None else "n/a"
print(f"| {page} | {factor} | **{statistics.median(perf):.0f}** ({', '.join(map(str, perf))}) | {ms('first-contentful-paint')} | "
      f"{ms('largest-contentful-paint')} | {seen} | {ms('total-blocking-time')} | {a['total-byte-weight']['numericValue'] / 1024:,.0f} KiB |")
PY
)"
    table="$table
$row"
  done
done

{
  echo "### Lighthouse 12 on $URL ($(date -u '+%Y-%m-%d %H:%M') UTC), median of $RUNS runs"
  echo
  echo "$table"
} | tee "$OUT/lighthouse.md"
