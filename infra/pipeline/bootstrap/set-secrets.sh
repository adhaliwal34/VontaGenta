#!/usr/bin/env bash
# Asks for the email and hCaptcha settings and saves them in an environment's Key
# Vault. What you type isn't shown. The sender address and the site key aren't
# secret, but Terraform plans are printed in public logs, and this keeps each
# service's settings together.
#
#   bash infra/pipeline/bootstrap/set-secrets.sh test|production [NAME...]
#
# To change only some of them, add their names. The others stay as they are.
#
# Needs: terraform (bootstrap already applied), az (logged in as whoever applied it).
set -euo pipefail

all_names=(from-email ses-smtp-username ses-smtp-password hcaptcha-site-key hcaptcha-secret)

environment="${1:-}"
case "$environment" in
  test | production) ;;
  *)
    echo "Usage: set-secrets.sh test|production [NAME...]" >&2
    exit 1
    ;;
esac
shift

names=("$@")
if [[ $# -eq 0 ]]; then
  names=("${all_names[@]}")
fi
for name in "${names[@]}"; do
  # The app wouldn't read a secret with any other name
  if [[ " ${all_names[*]} " != *" $name "* ]]; then
    echo "Unknown name: $name. Choose from: ${all_names[*]}" >&2
    exit 1
  fi
done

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
for name in "${names[@]}"; do
  read -rsp "$name: " value
  echo
  printf '%s' "${value:-not-configured}" >"$value_file"
  az keyvault secret set --vault-name "$vault" --name "$name" --file "$az_file" --encoding utf-8 --output none
  echo "  saved"
done
