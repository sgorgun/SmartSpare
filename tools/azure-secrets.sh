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

HOST="$(az postgres flexible-server show --resource-group "$GROUP" --name "$SERVER" --query fullyQualifiedDomainName --output tsv)"
echo "== vault $VAULT, PostgreSQL $HOST"

WORK="$(mktemp -d)"
chmod 700 "$WORK"
trap 'rm -rf "$WORK"' EXIT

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
  az keyvault secret set --vault-name "$VAULT" --name "$name" --file "$file" --encoding utf-8 --output none
  rm -f "$file"
  echo "   written $name"
}

# ask <prompt>: reads a value without echo into the variable REPLY.
ask() {
  local value
  read -r -s -p "$1: " value
  echo
  [ -n "$value" ] || { echo "empty value" >&2; exit 2; }
  REPLY="$value"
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
connection() {
  printf 'Host=%s;Port=5432;Database=%s;Username=%s;Password=%s;SSL Mode=VerifyFull' "$HOST" "$1" "$2" "$3"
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
exists messaging && [ "$FORCE" != "--force" ] && echo "   kept    messaging" || { ask "CloudAMQP AMQPS URL"; put messaging "$REPLY"; }
exists rabbitmq-management && [ "$FORCE" != "--force" ] && echo "   kept    rabbitmq-management" || { ask "CloudAMQP management URL with the vhost"; put rabbitmq-management "$REPLY"; }

echo "== Grafana Cloud (ADR 0018)"
exists otlp-endpoint && [ "$FORCE" != "--force" ] && echo "   kept    otlp-endpoint" || { ask "Grafana Cloud OTLP endpoint"; put otlp-endpoint "$REPLY"; }
exists otlp-headers && [ "$FORCE" != "--force" ] && echo "   kept    otlp-headers" || { ask "Grafana Cloud OTLP headers (Authorization=Basic ...)"; put otlp-headers "$REPLY"; }

echo "== demo users (ADR 0032)"
exists demo-user-password && [ "$FORCE" != "--force" ] && echo "   kept    demo-user-password" || { ask "Demo user password"; put demo-user-password "$REPLY"; }
exists superadmin-password && [ "$FORCE" != "--force" ] && echo "   kept    superadmin-password" || { ask "Superadministrator password"; put superadmin-password "$REPLY"; }

echo "== done: every secret the apps and jobs reference is in $VAULT"
