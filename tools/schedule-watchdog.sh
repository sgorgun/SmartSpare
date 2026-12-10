#!/usr/bin/env bash
# =============================================================================
# The schedule watchdog (STAGE_8_PLAN 12.1 F36, docs/operations/SCHEDULES.md). GitHub may delay or drop schedule events
# under load, and nothing fails when a scheduled run simply never starts. This script fails when an expected run has not
# succeeded recently enough:
#
#   - GitHub workflows (any event counts, so a manual fallback run satisfies it): the nightly CI, Always on, Warm-up,
#     Vulnerable packages, Registry cleanup, the daily deploy, and Database schedule once DB_SCHEDULE_ENABLED is 'true';
#   - with an Azure login (RESOURCE_GROUP set), the production Container Apps cron jobs: reservation expiry, the demand
#     publish and the outbox retention of every service with an outbox.
#
# Each limit tolerates one dropped run: it is a little more than twice the longest gap between two scheduled runs.
#
# It also fails while main's latest finished CI run is not green (any event; cancelled runs are skipped), so a red main
# notifies at once, as the first run after main's CI finishes (STAGE_10_PLAN R15).
#
#   tools/schedule-watchdog.sh        (needs gh with actions: read; GH_REPO, GATEWAY_URL, DB_SCHEDULE_ENABLED and
#                                      RESOURCE_GROUP from the environment, as schedule-watchdog.yml sets them)
#
# Prints one line per check and exits 1 if any is late, naming the manual fallback (gh workflow run ...).
# =============================================================================
set -euo pipefail

now=$(date -u +%s)
late=0

# age_line <name> <limit hours> <newest success, ISO 8601 or empty> <fallback>
age_line() {
  local name=$1 limit=$2 newest=$3 fallback=$4
  if [[ -z "$newest" || "$newest" == None ]]; then
    echo "LATE  $name: no successful run found (limit ${limit} h); fallback: $fallback"
    late=1
    return
  fi
  local minutes=$(( (now - $(date -u -d "$newest" +%s)) / 60 ))
  local hours=$(( minutes / 60 ))
  if (( minutes > limit * 60 )); then
    echo "LATE  $name: last success $newest, ${hours} h ago (limit ${limit} h); fallback: $fallback"
    late=1
  else
    echo "ok    $name: last success $newest, ${hours} h ago (limit ${limit} h)"
  fi
}

# workflow <file> <name> <limit hours> [event filter, a jq expression on .event]
workflow() {
  local file=$1 name=$2 limit=$3 events=${4:-true}
  local newest
  newest=$(gh run list --workflow "$file" --branch main --status success --limit 50 --json event,createdAt \
    --jq "[.[] | select($events)] | (.[0].createdAt // \"\")")
  age_line "$name" "$limit" "$newest" "gh workflow run $file --ref main"
}

# Main's latest finished CI run, whatever started it: a red main is not on time (R15).
main_ci=$(gh run list --workflow ci.yml --branch main --status completed --limit 20 --json conclusion,event,headSha,createdAt,databaseId \
  --jq '[.[] | select(.conclusion != "cancelled" and .conclusion != "skipped" and .event != "pull_request")][0]
         | if . == null then "" else "\(.conclusion) \(.event) \(.headSha[0:7]) \(.createdAt) \(.databaseId)" end')
if [[ "$main_ci" == success\ * ]]; then
  echo "ok    Main's CI: ${main_ci}"
else
  echo "RED   Main's CI: ${main_ci:-no finished run found}; read its log (gh run view <id> --log-failed) and fix forward"
  late=1
fi

# The nightly CI counts only as a full run (schedule or manual), never a push or a pull request.
workflow ci.yml "Nightly CI (full suite with the search)" 54 '.event == "schedule" or .event == "workflow_dispatch"'
workflow vulnerabilities.yml "Vulnerable packages" 200
if [[ -n "${GATEWAY_URL:-}" ]]; then
  workflow always-on.yml "Always on" 12
  workflow demo-walk.yml "Demo walk (the morning check)" 30
  # The daily deploy's own schedule (17:43 UTC, owner 11 December 2026): a gated skip is a success, so this asks only
  # whether the run started and decided.
  workflow daily-deploy.yml "Daily deploy (deployed or skipped by its gate)" 50
  workflow warm-up.yml "Warm-up" 30
  workflow registry-cleanup.yml "Registry cleanup" 340
fi
if [[ "${DB_SCHEDULE_ENABLED:-}" == true ]]; then
  workflow db-schedule.yml "Database schedule" 54
fi

# The production cron jobs run on Azure's scheduler, not GitHub's, but they are checked here too (#85).
if [[ -n "${RESOURCE_GROUP:-}" ]]; then
  job() {
    local name=$1 limit=$2 newest
    newest=$(az containerapp job execution list --name "$name" --resource-group "$RESOURCE_GROUP" \
      --query "max([?properties.status=='Succeeded'].properties.startTime)" --output tsv | tr -d '\r')
    age_line "Container Apps job $name" "$limit" "$newest" \
      "gh workflow run run-job.yml --ref main -f job=$name"
  }
  job inventory-reservation-expiry 1
  job inventory-demand-publish 1
  job broker-metrics 1
  for service in identity inventory fleet procurement forecasting; do
    job "outbox-retention-$service" 50
  done
fi

if (( late )); then
  echo "== schedule watchdog: main's CI is red or at least one scheduled run is late (docs/operations/SCHEDULES.md)"
  exit 1
fi
echo "== schedule watchdog: every scheduled run is on time"
