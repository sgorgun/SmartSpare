#!/usr/bin/env bash
# =============================================================================
# Moves every Container Apps job that runs an image of <repository> to <image> (#423), so a deploy workflow's new image
# reaches the image's cron and manual jobs as well as its app; without this the jobs kept the tag of the last phase-2
# deployment. Run by every deploy-<app>.yml after the new revision (and by deploy-migrations.yml for the migrations and
# demo-refresh jobs):
#
#   tools/update-jobs.sh <resource-group> <repository> <image>      e.g. ... inventory registry/smartspare/inventory:<sha>
#
# The jobs are found by their current image, so a job added in Bicep needs no change here. A job's next execution uses the
# new image; a running execution finishes on the old one.
# =============================================================================
set -euo pipefail

if [ $# -ne 3 ]; then
  echo "usage: $0 <resource-group> <repository> <image>" >&2
  exit 2
fi
GROUP="$1"
REPOSITORY="$2"
IMAGE="$3"

jobs="$(az containerapp job list --resource-group "$GROUP" \
  --query "[?contains(properties.template.containers[0].image, '/smartspare/$REPOSITORY:')].name" --output tsv)"
if [ -z "$jobs" ]; then
  echo "== no job runs the $REPOSITORY image"
  exit 0
fi
for job in $jobs; do
  az containerapp job update --name "$job" --resource-group "$GROUP" --image "$IMAGE" --output none
  echo "== $job: ${IMAGE##*:}"
done
