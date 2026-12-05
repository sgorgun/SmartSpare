#!/usr/bin/env bash
# =============================================================================
# Steps 1-3 of the first deployment (infra/README.md, ADR 0009 amendment 2) in one run, by the owner: the resource
# providers and the resource group, the pipeline's identity (OIDC, no secret) with least privilege on that group, and the
# GitHub environment, variables and admin-password secret the infra workflow reads.
#
#   tools/azure-bootstrap.sh "<subscription name>"
#
# Safe to run again: everything that already exists and is right is left alone, and anything that is wrong is fixed
# (a wrong federated credential is updated, an RBAC administrator assignment with another condition is replaced). Two
# things it cannot fix are reported instead: a resource group in another region, and any other role the identity holds.
# Before changing anything it prints the az account, the subscription and the gh account by name, and stops unless az is on
# the named subscription and gh is signed in as sgorgun. It prints names only, never an ID, a secret or a token; the
# password is read without echo and reaches gh on standard input. tools/azure-secrets.sh follows after phase 1.
# =============================================================================
set -euo pipefail
# Git Bash on Windows turns arguments that start with "/" (resource IDs in --scope) into Windows paths.
export MSYS_NO_PATHCONV=1

if [ $# -ne 1 ] || [ -z "$1" ]; then
  echo "usage: $0 \"<subscription name>\"" >&2
  exit 2
fi
EXPECTED_SUBSCRIPTION="$1"

REPO=sgorgun/SmartSpare
GH_USER=sgorgun
GROUP=rg-smartspare-prod
LOCATION=northeurope
APP_NAME=smartspare-github-deploy
CREDENTIAL=github-production
ISSUER=https://token.actions.githubusercontent.com
AUDIENCE=api://AzureADTokenExchange
PROVIDERS=(Microsoft.App Microsoft.ContainerRegistry Microsoft.DBforPostgreSQL Microsoft.KeyVault Microsoft.Storage
  Microsoft.ManagedIdentity Microsoft.Consumption Microsoft.OperationalInsights)
RBAC_ADMIN="Role Based Access Control Administrator"
# The four roles the templates assign (AcrPull, Key Vault Secrets User, Key Vault Crypto Service Encryption User, Storage
# Blob Data Contributor), to service principals only.
ROLES='7f951dda-4ed3-4680-a7ca-43fe172d538d, 4633458b-17de-408a-b874-0445c86b69e6, e147488a-f6f5-4113-8e2d-b22465e65bf6, ba92f5b4-2d11-453d-a403-e96b0029c9fe'
CONDITION="((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES} AND @Request[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES} AND @Resource[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'}))"

die() { echo "STOP: $*" >&2; exit 1; }
say() { echo "   $*"; }
squash() { tr -d '[:space:]'; }

for tool in az gh; do
  command -v "$tool" >/dev/null || die "$tool is not installed"
done

# az on Windows ends every output line with CR; strip it, or comparisons fail and built strings carry it. pipefail keeps
# az's exit status.
az() { command az "$@" | tr -d '\r'; }

# The federated credential's JSON goes to az as a file (az on Windows mangles double quotes in arguments); it lives in a
# private folder that is removed on exit, whatever happens.
WORK="$(mktemp -d)"
chmod 700 "$WORK"
trap 'rm -rf "$WORK"' EXIT
native_path() { if command -v cygpath >/dev/null; then cygpath -w "$1"; else printf '%s' "$1"; fi; }

# ---------------------------------------------------------------------------- who is signed in
echo "== accounts"
az account show --output none 2>/dev/null || die "az is not signed in: run az login"
SUBSCRIPTION_NAME="$(az account show --query name --output tsv)"
say "az account:      $(az account show --query user.name --output tsv)"
say "subscription:    $SUBSCRIPTION_NAME"
[ "$SUBSCRIPTION_NAME" = "$EXPECTED_SUBSCRIPTION" ] ||
  die "az is on the subscription \"$SUBSCRIPTION_NAME\", not \"$EXPECTED_SUBSCRIPTION\": run az account set --subscription \"$EXPECTED_SUBSCRIPTION\""

GH_LOGIN="$(gh api user --jq .login 2>/dev/null)" || die "gh is not signed in: run gh auth login"
say "gh account:      $GH_LOGIN"
[ "$GH_LOGIN" = "$GH_USER" ] || die "gh is signed in as $GH_LOGIN, not $GH_USER: run gh auth switch --user $GH_USER (or gh auth login)"
[ "$(gh api "repos/$REPO" --jq .permissions.admin)" = "true" ] || die "$GH_USER has no admin rights on $REPO"
say "repository:      $REPO (admin)"

# The subject GitHub puts into the OIDC token of a job in the environment production. This repository uses GitHub's
# immutable format (repo:<owner>@<owner id>/<repo>@<repo id>), which a deleted and re-created repository of the same name
# cannot match; the prefix is read from the repository's OIDC setting, so the credential matches whichever format it uses.
prefix="$(gh api "repos/$REPO/actions/oidc/customization/sub" --jq '.sub_claim_prefix // empty' 2>/dev/null)" || prefix=""
SUBJECT="${prefix:-repo:$REPO}:environment:production"
say "OIDC subject:    $SUBJECT"

SUBSCRIPTION_ID="$(az account show --query id --output tsv)"
TENANT_ID="$(az account show --query tenantId --output tsv)"

# ---------------------------------------------------------------------------- step 1: providers and resource group
echo "== step 1: resource providers and resource group"
for provider in "${PROVIDERS[@]}"; do
  state="$(az provider show --namespace "$provider" --query registrationState --output tsv)"
  if [ "$state" = "Registered" ]; then
    say "$provider registered"
  else
    say "$provider $state: registering (can take a few minutes)"
    az provider register --namespace "$provider" --wait --output none
  fi
done

if [ "$(az group exists --name "$GROUP")" = "true" ]; then
  location="$(az group show --name "$GROUP" --query location --output tsv)"
  [ "$location" = "$LOCATION" ] ||
    die "$GROUP exists in $location, not $LOCATION; a group cannot move: delete it (az group delete --name $GROUP) and run again"
  tags="$(az group show --name "$GROUP" --query "[tags.application, tags.environment]" --output tsv | squash)"
  if [ "$tags" = "smartspareprod" ]; then
    say "$GROUP exists in $LOCATION with its tags"
  else
    az group update --name "$GROUP" --set tags.application=smartspare tags.environment=prod --output none
    say "$GROUP exists in $LOCATION; tags fixed"
  fi
else
  az group create --name "$GROUP" --location "$LOCATION" --tags application=smartspare environment=prod --output none
  say "$GROUP created in $LOCATION"
fi
GROUP_ID="$(az group show --name "$GROUP" --query id --output tsv)"

# ---------------------------------------------------------------------------- step 2: the pipeline's identity
echo "== step 2: the pipeline's identity"
apps="$(az ad app list --filter "displayName eq '$APP_NAME'" --query "[].appId" --output tsv)"
case "$(printf '%s' "$apps" | grep -c . || true)" in
  0)
    APP_ID="$(az ad app create --display-name "$APP_NAME" --query appId --output tsv)"
    say "app registration $APP_NAME created"
    ;;
  1)
    APP_ID="$apps"
    say "app registration $APP_NAME exists"
    ;;
  *) die "several app registrations are named $APP_NAME; delete the extra ones in Entra ID and run again" ;;
esac

if az ad sp show --id "$APP_ID" --output none 2>/dev/null; then
  say "service principal exists"
else
  az ad sp create --id "$APP_ID" --output none
  say "service principal created"
fi
SP_ID="$(az ad sp show --id "$APP_ID" --query id --output tsv)"

credential_file="$WORK/credential.json"
printf '{"name": "%s", "issuer": "%s", "subject": "%s", "audiences": ["%s"]}' \
  "$CREDENTIAL" "$ISSUER" "$SUBJECT" "$AUDIENCE" >"$credential_file"
current="$(az ad app federated-credential list --id "$APP_ID" \
  --query "[?name=='$CREDENTIAL'] | [0].[issuer, subject, join(',', audiences)]" --output tsv | squash)"
if [ -z "$current" ]; then
  az ad app federated-credential create --id "$APP_ID" --parameters "$(native_path "$credential_file")" --output none
  say "federated credential $CREDENTIAL created"
elif [ "$current" = "$ISSUER$SUBJECT$AUDIENCE" ]; then
  say "federated credential $CREDENTIAL is correct"
else
  az ad app federated-credential update --id "$APP_ID" --federated-credential-id "$CREDENTIAL" \
    --parameters "$(native_path "$credential_file")" --output none
  say "federated credential $CREDENTIAL fixed"
fi
rm -f "$credential_file"

# A new service principal takes a moment to reach the role-assignment service; retry instead of failing.
assign() {
  local attempt
  for attempt in 1 2 3 4 5 6 7 8 9 10; do
    if az role assignment create --assignee-object-id "$SP_ID" --assignee-principal-type ServicePrincipal \
      --scope "$GROUP_ID" --output none "$@" 2>/dev/null; then
      return 0
    fi
    say "waiting for the service principal to replicate (attempt $attempt)"
    sleep 10
  done
  die "the role assignment failed; run the script again in a minute"
}

assignments() { az role assignment list --assignee "$SP_ID" --scope "$GROUP_ID" --role "$1" --query "length(@)" --output tsv; }

if [ "$(assignments Contributor)" -ge 1 ]; then
  say "Contributor on $GROUP exists"
else
  assign --role Contributor
  say "Contributor on $GROUP assigned"
fi

admin_condition() {
  az role assignment list --assignee "$SP_ID" --scope "$GROUP_ID" --role "$RBAC_ADMIN" --query "[].condition" --output tsv
}
existing="$(admin_condition)"
if [ -n "$existing" ] && [ "$(printf '%s' "$existing" | squash)" = "$(printf '%s' "$CONDITION" | squash)" ]; then
  say "$RBAC_ADMIN on $GROUP exists with the condition"
else
  if [ "$(assignments "$RBAC_ADMIN")" -ge 1 ]; then
    az role assignment delete --assignee "$SP_ID" --scope "$GROUP_ID" --role "$RBAC_ADMIN" --output none
    say "$RBAC_ADMIN on $GROUP had another condition (or none): removed"
  fi
  assign --role "$RBAC_ADMIN" --condition-version 2.0 --condition "$CONDITION"
  say "$RBAC_ADMIN on $GROUP assigned with the condition"
fi

# ---------------------------------------------------------------------------- step 3: GitHub
echo "== step 3: GitHub"
gh api --method PUT "repos/$REPO/environments/production" --silent
say "environment production exists"

# variable <name>: the value, or nothing when the variable does not exist. gh api writes GitHub's error body (404 JSON) to
# standard output, so only a successful call's output counts.
variable() {
  local value
  if value="$(gh api "repos/$REPO/actions/variables/$1" --jq .value 2>/dev/null)"; then
    printf '%s' "$value"
  fi
}
# One @, no whitespace or control character anywhere, and a domain of dot-separated non-empty labels.
is_email() { [[ "$1" =~ ^[^@[:space:][:cntrl:]]+@[^@[:space:][:cntrl:].]+(\.[^@[:space:][:cntrl:].]+)+$ ]]; }
# A typed value with a control character (an arrow key's escape sequence, a stray tab) is refused, never stored.
has_control() { [[ "$1" =~ [[:cntrl:]] ]]; }
# prompt <text>: reads a visible line into REPLY, with line editing (arrow keys, history) when the input is a terminal.
prompt() {
  REPLY=""
  if [ -t 0 ]; then read -r -e -p "$1" REPLY; else read -r -p "$1" REPLY; fi
  if has_control "$REPLY"; then
    say "the value contains control characters; type it again"
    return 1
  fi
}
set_variable() {
  if [ "$(variable "$1")" = "$2" ]; then
    say "variable $1 is correct"
  else
    gh variable set "$1" -R "$REPO" --body "$2"
    say "variable $1 set"
  fi
}

set_variable AZURE_CLIENT_ID "$APP_ID"
set_variable AZURE_TENANT_ID "$TENANT_ID"
set_variable AZURE_SUBSCRIPTION_ID "$SUBSCRIPTION_ID"
set_variable RESOURCE_GROUP "$GROUP"

budget="$(variable BUDGET_EMAIL)"
is_email "$budget" || budget=""   # a missing or malformed value offers no default
while :; do
  if [ -n "$budget" ]; then
    prompt "   Budget alert e-mail [Enter keeps $budget]: " || continue
    answer="${REPLY:-$budget}"
  else
    prompt "   Budget alert e-mail: " || continue
    answer="$REPLY"
  fi
  if is_email "$answer"; then
    break
  fi
  say "not an e-mail address, try again"
done
set_variable BUDGET_EMAIL "$answer"

secret_exists() { gh api "repos/$REPO/actions/secrets/$1" --silent 2>/dev/null; }
write_password=yes
if secret_exists POSTGRES_ADMIN_PASSWORD; then
  until prompt "   POSTGRES_ADMIN_PASSWORD exists. Replace it? Only before phase 1 has run [y/N]: "; do :; done
  case "$REPLY" in y | Y | yes) ;; *) write_password=no ;; esac
fi
if [ "$write_password" = yes ]; then
  while :; do
    read -r -s -p "   PostgreSQL admin password (8-128 characters, three of: upper, lower, digit, symbol): " password
    echo
    read -r -s -p "   Again: " again
    echo
    classes=0
    [[ "$password" =~ [A-Z] ]] && classes=$((classes + 1))
    [[ "$password" =~ [a-z] ]] && classes=$((classes + 1))
    [[ "$password" =~ [0-9] ]] && classes=$((classes + 1))
    [[ "$password" =~ [^A-Za-z0-9] ]] && classes=$((classes + 1))
    # Hidden input has no line editing: an arrow key lands in the value as an escape sequence.
    if has_control "$password"; then
      say "the password contains control characters (arrow keys do not edit hidden input); type it again"
    elif [ "$password" != "$again" ]; then
      say "the two entries differ, try again"
    elif [ "${#password}" -lt 8 ] || [ "${#password}" -gt 128 ] || [ "$classes" -lt 3 ]; then
      say "Azure refuses this password (length or character classes), try again"
    else
      break
    fi
  done
  printf '%s' "$password" | gh secret set POSTGRES_ADMIN_PASSWORD -R "$REPO"
  unset password again
  say "secret POSTGRES_ADMIN_PASSWORD set (keep it: tools/azure-secrets.sh asks for it after phase 1)"
else
  say "secret POSTGRES_ADMIN_PASSWORD kept"
fi

# ---------------------------------------------------------------------------- verification
echo "== checklist"
failed=0
check() {
  if [ "$1" = "ok" ]; then echo "   [ok]   $2"; else echo "   [FAIL] $2"; failed=1; fi
}
yes_no() { if "$@"; then echo ok; else echo fail; fi; }

check "$(yes_no test "$(az group show --name "$GROUP" --query location --output tsv)" = "$LOCATION")" \
  "resource group $GROUP in $LOCATION"
unregistered=0
for provider in "${PROVIDERS[@]}"; do
  [ "$(az provider show --namespace "$provider" --query registrationState --output tsv)" = "Registered" ] || unregistered=1
done
check "$(yes_no test "$unregistered" = 0)" "the ${#PROVIDERS[@]} resource providers registered"
check "$(yes_no test "$(assignments Contributor)" -ge 1)" "Contributor on $GROUP"
check "$(yes_no test "$(assignments "$RBAC_ADMIN")" -ge 1)" "$RBAC_ADMIN on $GROUP"
check "$(yes_no test "$(admin_condition | squash)" = "$(printf '%s' "$CONDITION" | squash)")" \
  "its condition: the four template roles, service principals only"
others="$(az role assignment list --assignee "$SP_ID" --all \
  --query "[?!(scope=='$GROUP_ID' && (roleDefinitionName=='Contributor' || roleDefinitionName=='$RBAC_ADMIN'))].roleDefinitionName" \
  --output tsv | paste -sd ',' -)"
check "$(yes_no test -z "$others")" "no other role for the identity${others:+ (found: $others; remove them by hand)}"
subject="$(az ad app federated-credential list --id "$APP_ID" --query "[?name=='$CREDENTIAL'] | [0].subject" --output tsv)"
check "$(yes_no test "$subject" = "$SUBJECT")" "federated credential subject: ${subject:-missing}"
check "$(yes_no gh api "repos/$REPO/environments/production" --silent)" "GitHub environment production"
check "$(yes_no test "$(variable AZURE_CLIENT_ID)" = "$APP_ID")" "variable AZURE_CLIENT_ID (the app registration)"
check "$(yes_no test "$(variable AZURE_TENANT_ID)" = "$TENANT_ID")" "variable AZURE_TENANT_ID (this tenant)"
check "$(yes_no test "$(variable AZURE_SUBSCRIPTION_ID)" = "$SUBSCRIPTION_ID")" "variable AZURE_SUBSCRIPTION_ID (this subscription)"
check "$(yes_no test "$(variable RESOURCE_GROUP)" = "$GROUP")" "variable RESOURCE_GROUP = $GROUP"
check "$(yes_no is_email "$(variable BUDGET_EMAIL)")" "variable BUDGET_EMAIL looks like an e-mail address"
check "$(yes_no secret_exists POSTGRES_ADMIN_PASSWORD)" "secret POSTGRES_ADMIN_PASSWORD"

if [ "$failed" -ne 0 ]; then
  echo "== some checks failed (above); fix them or run the script again" >&2
  exit 1
fi
echo "== steps 1-3 done; phase 1 (infra.yml, phase platform) can run"
