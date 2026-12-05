#!/usr/bin/env bash
# =============================================================================
# Writes every secret of the Azure deployment into Key Vault (ADR 0009 amendment 2, infra/README.md). Run by the owner,
# signed in with `az login` and holding "Key Vault Secrets Officer" on the vault. No value is ever printed, logged or
# passed on a command line: generated values stay in shell variables, typed values are read without echo, and each one
# reaches `az keyvault secret set` through a private temporary file that is removed at once.
#
#   tools/azure-secrets.sh <resource-group> [--force]
#
# Generated here: the password of every login (pwd-*), the connection strings built from them (db-*), and the gateway's
# ES256 internal-token key with its public JWKS (ADR 0016). Typed by the owner: the PostgreSQL admin password (the same value
# as the GitHub secret POSTGRES_ADMIN_PASSWORD), CloudAMQP's AMQPS URL and management URL, Grafana Cloud's OTLP endpoint and
# Authorization header, and the two demo passwords. An existing secret is kept unless --force is given: the logins exist
# with the first passwords once the migrations job has bootstrapped them, so regenerating them later would lock the apps out.
# =============================================================================
set -euo pipefail

if [ $# -lt 1 ]; then
  echo "usage: $0 <resource-group> [--force]" >&2
  exit 2
fi
GROUP="$1"
FORCE="${2:-}"
NAME=smartspare-prod
VAULT="kv-$NAME"
SERVER="psql-$NAME"
ADMIN_LOGIN=smartspareadmin

for tool in az openssl base64; do
  command -v "$tool" >/dev/null || { echo "missing: $tool" >&2; exit 2; }
done
# az on Windows ends every output line with CR; strip it, or comparisons fail and built strings carry it. pipefail keeps
# az's exit status.
az() { command az "$@" | tr -d '\r'; }

HOST="$(az postgres flexible-server show --resource-group "$GROUP" --name "$SERVER" --query fullyQualifiedDomainName --output tsv)"
echo "== vault $VAULT, PostgreSQL $HOST"

WORK="$(mktemp -d)"
chmod 700 "$WORK"
trap 'rm -rf "$WORK"' EXIT

# az is a Windows program there: give it a Windows path, also when MSYS_NO_PATHCONV=1 (infra/README) turns conversion off.
native_path() { if command -v cygpath >/dev/null; then cygpath -w "$1"; else printf '%s' "$1"; fi; }

exists() {
  az keyvault secret show --vault-name "$VAULT" --name "$1" --query id --output tsv >/dev/null 2>&1
}

# put <name> <value>: writes the secret unless it exists (and --force is not given); prints only the name.
put() {
  local name="$1" value="$2"
  if [ "$FORCE" != "--force" ] && exists "$name"; then
    echo "   kept    $name"
    return
  fi
  local file="$WORK/value"
  ( umask 077; printf '%s' "$value" > "$file" )
  az keyvault secret set --vault-name "$VAULT" --name "$name" --file "$(native_path "$file")" --encoding utf-8 --output none
  rm -f "$file"
  echo "   written $name"
}

# ask <prompt> [<pattern> <hint>]: reads a value without echo into REPLY and asks again until it is non-empty, has no
# control character and matches the pattern (an extended regular expression), if one is given. Hidden input has no line
# editing, so an arrow key would land in the value as an escape sequence; such a value is refused, never stored, because
# it would break the connection string or URL it ends up in.
ask() {
  local value
  while :; do
    read -r -s -p "   $1: " value
    echo
    if [ -z "$value" ]; then
      echo "   empty value; type it again"
    elif [[ "$value" =~ [[:cntrl:]] ]]; then
      echo "   the value contains control characters (arrow keys do not edit hidden input); type it again"
    elif [ -n "${2:-}" ] && ! [[ "$value" =~ $2 ]]; then
      echo "   expected $3; type it again"
    else
      REPLY="$value"
      return
    fi
  done
}

# typed <name> <prompt> [<pattern> <hint>]: asks for the value only when the secret is missing (or --force is given).
typed() {
  if [ "$FORCE" != "--force" ] && exists "$1"; then
    echo "   kept    $1"
  else
    ask "$2" "${3:-}" "${4:-}"
    put "$1" "$REPLY"
  fi
}

password() {
  openssl rand -base64 48 | tr -d '/+=\n' | head -c 32
}

b64url() {
  base64 -w0 | tr '+/' '-_' | tr -d '='
}

# The logins' passwords (generated) and their connection strings, TLS with the server's certificate verified.
declare -A LOGIN=(
  [migrator]=smartspare_migrator [api]=smartspare_api [jobs]=smartspare_jobs [reporting]=smartspare_reporting
  [identity]=smartspare_identity [inventory]=smartspare_inventory [fleet]=smartspare_fleet
  [procurement]=smartspare_procurement [forecasting]=smartspare_forecasting
)
# The password is quoted (an inner " doubled), so a typed one with ; or = cannot end the value early.
connection() {
  printf 'Host=%s;Port=5432;Database=%s;Username=%s;Password="%s";SSL Mode=VerifyFull' "$HOST" "$1" "$2" "${3//\"/\"\"}"
}

echo "== logins"
for key in migrator api jobs reporting identity inventory fleet procurement forecasting; do
  if [ "$FORCE" != "--force" ] && exists "pwd-$key"; then
    echo "   kept    pwd-$key (and db-$key)"
    continue
  fi
  pwd="$(password)"
  put "pwd-$key" "$pwd"
  case "$key" in
    api|jobs) ;;  # logins of the single host only; no app in Azure connects with them
    *) put "db-$key" "$(connection smartspare "${LOGIN[$key]}" "$pwd")" ;;
  esac
done

echo "== server admin (only the migrations job's bootstrap uses it)"
if [ "$FORCE" != "--force" ] && exists db-admin; then
  echo "   kept    db-admin"
else
  ask "PostgreSQL admin password (the GitHub secret POSTGRES_ADMIN_PASSWORD)"
  put db-admin "$(connection postgres "$ADMIN_LOGIN" "$REPLY")"
fi

echo "== internal-token key (ADR 0016)"
if [ "$FORCE" != "--force" ] && exists internal-token-signing-key; then
  echo "   kept    internal-token-signing-key (and internal-token-jwks)"
else
  ( umask 077; openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt > "$WORK/key.pem" )
  point="$WORK/point"
  openssl ec -in "$WORK/key.pem" -pubout -outform DER 2>/dev/null | tail -c 64 > "$point"
  x="$(head -c 32 "$point" | b64url)"
  y="$(tail -c 32 "$point" | b64url)"
  # The key id is the RFC 7638 thumbprint, as InternalTokenKeyRing computes it.
  kid="$(printf '{"crv":"P-256","kty":"EC","x":"%s","y":"%s"}' "$x" "$y" | openssl dgst -sha256 -binary | b64url)"
  put internal-token-signing-key "$(cat "$WORK/key.pem")"
  put internal-token-jwks "$(printf '{"keys":[{"kty":"EC","use":"sig","alg":"ES256","kid":"%s","crv":"P-256","x":"%s","y":"%s"}]}' "$kid" "$x" "$y")"
  rm -f "$WORK/key.pem" "$point"
fi

echo "== CloudAMQP (ADR 0017)"
typed messaging "CloudAMQP AMQPS URL" '^amqps://[^[:space:]]+$' "amqps://user:password@host/vhost, no spaces"
typed rabbitmq-management "CloudAMQP management URL with the vhost" '^https://[^[:space:]]+$' "https://..., no spaces"

echo "== Grafana Cloud (ADR 0018)"
typed otlp-endpoint "Grafana Cloud OTLP endpoint" '^https://[^[:space:]]+$' "https://..., no spaces"
typed otlp-headers "Grafana Cloud OTLP headers (Authorization=Basic ...)" '^Authorization=Basic( |%20)[^[:space:]]+$' \
  "Authorization=Basic <token>"

echo "== demo users (ADR 0032)"
typed demo-user-password "Demo user password"
typed superadmin-password "Superadministrator password"

echo "== done: every secret the apps and jobs reference is in $VAULT"
