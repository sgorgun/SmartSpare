#!/usr/bin/env bash
# The release gate (STAGE_8_PLAN 15.43): a release tag needs a green nightly or manual CI run on the commit it tags, with the
# hyperparameter search run and passed, because pull requests and pushes no longer run the search.
#
#   tools/release-gate.sh [commit]      (default: origin/main)
#
# Exits 0 when such a run exists; otherwise prints how to start one (gh workflow run ci.yml --ref main) and exits 1.
set -euo pipefail

commit=$(git rev-parse "${1:-origin/main}")
runs=$(gh run list --workflow CI --commit "$commit" --limit 20 --json databaseId,event,conclusion \
  --jq '.[] | select((.event == "schedule" or .event == "workflow_dispatch") and .conclusion == "success") | .databaseId')
for run in $runs; do
  search=$(gh run view "$run" --json jobs --jq '.jobs[] | select(.name == "Hyperparameter search at 2,000 SKUs") | .conclusion')
  if [[ "$search" == success ]]; then
    echo "== release gate passed: CI run $run on ${commit:0:7} is green with the hyperparameter search"
    echo "   after the tag and the release: the release deploy must pass (ADR 0009 amendment 6, docs/operations/DEPLOYMENT.md):"
    echo "   gh run list --workflow release-deploy.yml --limit 1   (started by the published release; by hand:"
    echo "   gh workflow run release-deploy.yml --ref main -f tag=<tag>), then GET /bff/version shows the tag"
    exit 0
  fi
done
echo "== release gate FAILED: no green nightly or manual CI run with the hyperparameter search on ${commit:0:7}"
echo "   start one: gh workflow run ci.yml --ref main   (then run this script again when it is green)"
exit 1
