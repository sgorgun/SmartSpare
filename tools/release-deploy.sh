#!/usr/bin/env bash
# =============================================================================
# The release deploy (ADR 0009 amendment 6): deploys a release's tagged commit to every service and waits for each run.
#   tools/release-deploy.sh <tag> <commit>
# Dispatches deploy-migrations.yml first and waits for it, then every service's deploy workflow in parallel, each on main
# (the production environment accepts main only) with -f commit=<commit> -f version=<tag>; each run checks that the commit
# is on main and green in CI, builds, migrates, deploys, smoke-tests and moves its jobs. Writes release-deploy-runs.md (one
# line per run, for the release notes) and fails if any run fails. Run by .github/workflows/release-deploy.yml.
# =============================================================================
set -euo pipefail
TAG="$1"
SHA="$2"
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
REPO="${GITHUB_REPOSITORY:-$(gh repo view --json nameWithOwner --jq .nameWithOwner)}"
OUT="$ROOT/release-deploy-runs.md"
: > "$OUT"

dispatch() {   # dispatch <workflow>: prints the id of the run it started
  local wf="$1" since id
  since="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  gh workflow run "$wf" --ref main -f commit="$SHA" -f version="$TAG" >/dev/null
  for _ in $(seq 1 30); do
    id="$(gh run list --workflow "$wf" --event workflow_dispatch --branch main --limit 5 --json databaseId,createdAt \
          --jq "[.[] | select(.createdAt >= \"$since\")][0].databaseId // empty")"
    [ -n "$id" ] && { echo "$id"; return 0; }
    sleep 10
  done
  echo "== FAILED: no run of $wf appeared" >&2
  return 1
}

watch() {   # watch <workflow> <run id>: waits for the run and records it
  local wf="$1" id="$2" conclusion
  gh run watch "$id" --interval 30 --exit-status >/dev/null 2>&1 || true
  conclusion="$(gh run view "$id" --json conclusion --jq .conclusion)"
  echo "- \`$wf\`: [run $id](https://github.com/$REPO/actions/runs/$id), $conclusion" | tee -a "$OUT"
  [ "$conclusion" = success ]
}

echo "== $TAG ($SHA): migrations first"
id="$(dispatch deploy-migrations.yml)"
watch deploy-migrations.yml "$id" || { echo "== FAILED: the migrations deploy failed; nothing else was deployed"; exit 1; }

echo "== every service"
declare -A runs
for wf in $(cd "$ROOT/.github/workflows" && ls deploy-*.yml | grep -v '^deploy-migrations\.yml$'); do
  runs[$wf]="$(dispatch "$wf")"
done
failed=0
for wf in "${!runs[@]}"; do
  watch "$wf" "${runs[$wf]}" || failed=1
done
[ "$failed" = 0 ] || { echo "== FAILED: a service's deploy or smoke test failed; the release is not done (DEPLOYMENT.md)"; exit 1; }
echo "== $TAG runs in production on every service; every smoke test passed"
