#!/usr/bin/env bash
# =============================================================================
# The web client's static files as a browser gets them (FRONTEND.md 9.4, #584): every stylesheet and script the sign-in
# page references must come compressed (Brotli or gzip) when the browser accepts it, and a fingerprinted file (a name
# with a content hash) must be cacheable for a year, immutable. Run by tools/smoke-test.sh after the gateway's deploy;
# by hand against any host:
#
#   tools/static-assets-check.sh <base-url>        e.g. https://gateway.<env>.northeurope.azurecontainerapps.io
#
# Prints one line per file and exits 1 if any is served uncompressed or a fingerprinted one is not immutable.
# =============================================================================
set -euo pipefail

if [ $# -ne 1 ]; then
  echo "usage: $0 <base-url>" >&2
  exit 2
fi
BASE="${1%/}"
bad=0

page="$(curl --silent --fail --max-time 120 "$BASE/login")"
assets="$(printf '%s' "$page" | grep -oE '(href|src)="[^"]+\.(css|js)"' | sed -E 's/^(href|src)="//; s/"$//' | sort -u)"
if [ -z "$assets" ]; then
  echo "FAIL  the sign-in page references no stylesheet or script" >&2
  exit 1
fi

for asset in $assets; do
  headers="$(curl --silent --max-time 60 --output /dev/null --dump-header - -H 'Accept-Encoding: br, gzip' "$BASE/${asset#/}" | tr -d '\r')"
  status="$(printf '%s\n' "$headers" | head -n 1 | awk '{print $2}')"
  encoding="$(printf '%s\n' "$headers" | { grep -i '^content-encoding:' || true; } | awk '{print $2}' | tail -n 1)"
  cache="$(printf '%s\n' "$headers" | { grep -i '^cache-control:' || true; } | cut -d' ' -f2- | tail -n 1)"
  length="$(printf '%s\n' "$headers" | { grep -i '^content-length:' || true; } | awk '{print $2}' | tail -n 1)"
  line="$asset: HTTP $status, ${encoding:-uncompressed}, ${length:-?} bytes, cache-control: ${cache:-none}"
  if [ "$status" != 200 ] || [ -z "$encoding" ]; then
    echo "FAIL  $line"
    bad=1
  elif [[ "$asset" =~ \.[a-z0-9]{10}\.(css|js)$ ]] && [[ "$cache" != *immutable* ]]; then
    echo "FAIL  $line (fingerprinted, so it should be immutable)"
    bad=1
  else
    echo "ok    $line"
  fi
done

if (( bad )); then
  echo "== static assets: at least one file is served uncompressed or wrongly cached (FRONTEND.md 9.4)" >&2
  exit 1
fi
echo "== static assets: every stylesheet and script is compressed, fingerprinted ones immutable"
