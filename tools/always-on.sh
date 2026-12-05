#!/usr/bin/env bash
# =============================================================================
# Prints "true" when the given day (UTC, yyyy-mm-dd; today by default) lies in one of the always-on windows of
# infra/always-on-windows.txt, otherwise "false" (ADR 0009 amendment 3). Used by always-on.yml and infra.yml.
#
#   tools/always-on.sh [yyyy-mm-dd]
# =============================================================================
set -euo pipefail

DATE_PATTERN='^[0-9]{4}-[0-9]{2}-[0-9]{2}$'
DAY="${1:-$(date -u +%F)}"
[[ "$DAY" =~ $DATE_PATTERN ]] || { echo "usage: $0 [yyyy-mm-dd]" >&2; exit 2; }
FILE="$(dirname "$0")/../infra/always-on-windows.txt"

answer=false
while read -r from to _; do
  case "$from" in '' | '#'*) continue ;; esac
  if ! [[ "$from" =~ $DATE_PATTERN && "$to" =~ $DATE_PATTERN ]] || [[ "$to" < "$from" ]]; then
    echo "malformed window in $FILE: $from $to" >&2
    exit 2
  fi
  # ISO dates compare as strings.
  if ! [[ "$DAY" < "$from" || "$DAY" > "$to" ]]; then
    answer=true
  fi
done < "$FILE"
echo "$answer"
