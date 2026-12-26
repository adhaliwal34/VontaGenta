#!/usr/bin/env bash
# Asks for the email and hCaptcha secrets and saves them in an environment's Key
# Vault. Run it again to change them. What you type isn't shown.
#
#   bash infra/pipeline/bootstrap/set-secrets.sh test|production
#
# Needs: terraform (bootstrap already applied), az (logged in as whoever applied it).
set -euo pipefail

environment="${1:-}"
case "$environment" in
  test | production) ;;
  *)
    echo "Usage: set-secrets.sh test|production" >&2
    exit 1
    ;;
esac

tf_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# tr strips the \r that Windows tools can leave on their output in Git Bash.
vault="$(terraform -chdir="$tf_dir" output -json key_vaults | tr -d '\r\n' \
  | sed -n 's/.*"'"$environment"'" *: *"\([^"]*\)".*/\1/p')"
[[ -n "$vault" ]] || { echo "No Key Vault found for $environment. Has the bootstrap been applied?" >&2; exit 1; }

# The values go to az in a private temporary file, not as arguments, so they
# don't show up in the process list.
value_file="$(mktemp)"
trap 'rm -f "$value_file"' EXIT

# The Windows az CLI needs a Windows path.
az_file="$value_file"
if command -v cygpath >/dev/null 2>&1; then
  az_file="$(cygpath -m "$value_file")"
fi

echo "Saving to $vault. Press Enter to use the placeholder \"not-configured\"."
for name in ses-smtp-username ses-smtp-password hcaptcha-secret; do
  read -rsp "$name: " value
  echo
  printf '%s' "${value:-not-configured}" >"$value_file"
  az keyvault secret set --vault-name "$vault" --name "$name" --file "$az_file" --encoding utf-8 --output none
  echo "  saved"
done
