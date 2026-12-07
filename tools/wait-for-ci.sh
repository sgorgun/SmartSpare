#!/usr/bin/env bash
# A deploy waits for the CI result of the commit it deploys instead of re-running the gates (STAGE_8_PLAN 15.43, #444 item a):
# the CI run of that commit on main (a push, the nightly or a manual run) must finish green. Polls every 30 seconds.
#
#   tools/wait-for-ci.sh <commit> [timeout in minutes, default 80]
#
# Exits 0 when a CI run of the commit succeeded; 1 when every finished run of it failed or was cancelled and none is still
# running, or when the timeout passes. Needs GH_TOKEN with actions: read.
set -euo pipefail

commit=$(git rev-parse "${1:?usage: wait-for-ci.sh <commit> [timeout minutes]}")
timeout_minutes="${2:-80}"
deadline=$(( $(date +%s) + timeout_minutes * 60 ))

while true; do
  # One line per CI run of the commit that is not a pull request's: "<id> <status> <conclusion>".
  runs=$(gh run list --workflow CI --commit "$commit" --limit 20 --json databaseId,event,status,conclusion \
    --jq '.[] | select(.event != "pull_request") | "\(.databaseId) \(.status) \(.conclusion)"' | tr -d '\r')
  green=$(awk '$2 == "completed" && $3 == "success" {print $1; exit}' <<< "$runs")
  if [[ -n "$green" ]]; then
    echo "== CI on ${commit:0:7} is green: run $green"
    exit 0
  fi
  active=$(awk '$2 != "completed"' <<< "$runs" | grep -c . || true)
  finished=$(awk '$2 == "completed"' <<< "$runs" | grep -c . || true)
  if [[ "$active" -eq 0 && "$finished" -gt 0 ]]; then
    echo "== CI on ${commit:0:7} did not pass ($(tr '\n' ';' <<< "$runs")); nothing is deployed"
    exit 1
  fi
  if [[ $(date +%s) -ge $deadline ]]; then
    echo "== no green CI on ${commit:0:7} within $timeout_minutes minutes; nothing is deployed"
    exit 1
  fi
  echo "-- waiting for CI on ${commit:0:7} ($active running)"
  sleep 30
done
