#!/usr/bin/env bash
# =============================================================================
# Keeps the container registry small (README "Cloud (Azure)", cost control): per repository it keeps every image that an
# app or job of the resource group references, plus the newest KEEP tags (default 5), and deletes every other manifest,
# untagged ones included. Deletion is by digest, and a digest that any kept tag points to is never deleted, so an image in
# use cannot disappear even when two tags share it. Prints the registry's usage before and after.
#
#   tools/registry-cleanup.sh <resource-group> <registry-name> [--dry-run]
#
# Run weekly by registry-cleanup.yml (and by hand, dry run by default).
# =============================================================================
set -euo pipefail

if [ $# -lt 2 ]; then
  echo "usage: $0 <resource-group> <registry-name> [--dry-run]" >&2
  exit 2
fi
GROUP="$1"
REGISTRY="$2"
DRY_RUN="${3:-}"
KEEP="${KEEP:-5}"

usage() {
  az acr show-usage --name "$REGISTRY" --query "value[?name=='Size'].{used:currentValue, limit:limit}" --output tsv |
    awk '{printf "%.2f GiB of %.0f GiB\n", $1 / 1073741824, $2 / 1073741824}'
}
echo "== registry $REGISTRY: $(usage)"

# Every image reference of the group's apps and jobs (registry/repository:tag).
in_use="$( {
  az containerapp list --resource-group "$GROUP" --query "[].properties.template.containers[].image" --output tsv
  az containerapp job list --resource-group "$GROUP" --query "[].properties.template.containers[].image" --output tsv
} | sort -u)"

deleted=0
for repository in $(az acr repository list --name "$REGISTRY" --output tsv); do
  # Manifests newest first: digest, tags (comma-separated, may be empty).
  manifests="$(az acr manifest list-metadata --registry "$REGISTRY" --name "$repository" --orderby time_desc \
    --query "[].[digest, join(',', tags || \`[]\`)]" --output tsv)"
  keep=""
  kept_tags=0
  while IFS=$'\t' read -r digest tags; do
    [ -n "$digest" ] || continue
    reason=""
    for tag in ${tags//,/ }; do
      if grep -qxF "$REGISTRY.azurecr.io/$repository:$tag" <<< "$in_use"; then reason="in use ($tag)"; fi
    done
    if [ -z "$reason" ] && [ -n "$tags" ] && [ "$kept_tags" -lt "$KEEP" ]; then
      reason="newest $KEEP"
      kept_tags=$((kept_tags + 1))
    fi
    if [ -n "$reason" ]; then keep="$keep $digest"; fi
  done <<< "$manifests"

  while IFS=$'\t' read -r digest tags; do
    [ -n "$digest" ] || continue
    case " $keep " in *" $digest "*) continue ;; esac
    echo "   delete $repository@${digest:7:12} (${tags:-untagged})"
    if [ "$DRY_RUN" != "--dry-run" ]; then
      az acr manifest delete --registry "$REGISTRY" --name "$repository@$digest" --yes --output none
    fi
    deleted=$((deleted + 1))
  done <<< "$manifests"
  echo "== $repository: kept $(wc -w <<< "$keep") manifest(s)"
done

if [ "$DRY_RUN" = "--dry-run" ]; then
  echo "== dry run: $deleted manifest(s) would be deleted"
else
  echo "== deleted $deleted manifest(s); registry $REGISTRY: $(usage) (freed space shows once the registry has collected it)"
fi
