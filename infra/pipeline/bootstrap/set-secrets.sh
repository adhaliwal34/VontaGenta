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
# don't show up in the process list. A relative path, because Git Bash paths
# such as /tmp mean nothing to the Windows az CLI.
umask 077
work_dir="$(mktemp -d)"
trap 'rm -rf "$work_dir"' EXIT
cd "$work_dir"

echo "Saving to $vault. Press Enter to use the placeholder \"not-configured\"."
for name in ses-smtp-username ses-smtp-password hcaptcha-secret; do
  read -rsp "$name: " value
  echo
  printf '%s' "${value:-not-configured}" >value
  az keyvault secret set --vault-name "$vault" --name "$name" --file value --encoding utf-8 --output none
  echo "  saved"
done
