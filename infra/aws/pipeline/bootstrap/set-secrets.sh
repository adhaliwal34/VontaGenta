#!/usr/bin/env bash
# Asks for the email and hCaptcha settings and saves them in an environment's
# secret in Secrets Manager. What you type isn't shown. The sender address and the
# site key aren't secret, but Terraform plans are printed in public logs, and this
# keeps each service's settings together.
#
#   bash infra/aws/pipeline/bootstrap/set-secrets.sh test [NAME...]
#
# To change only some of them, add their names. The others stay as they are.
#
# Needs: jq, and aws (signed in as an administrator, after applying the bootstrap).
set -euo pipefail

all_names=(from-email ses-smtp-username ses-smtp-password hcaptcha-site-key hcaptcha-secret)

environment="${1:-}"
if [[ "$environment" != test ]]; then
  echo "Usage: set-secrets.sh test [NAME...]" >&2
  exit 1
fi
shift

names=("$@")
if [[ $# -eq 0 ]]; then
  names=("${all_names[@]}")
fi
for name in "${names[@]}"; do
  # The app wouldn't read a setting with any other name
  if [[ " ${all_names[*]} " != *" $name "* ]]; then
    echo "Unknown name: $name. Choose from: ${all_names[*]}" >&2
    exit 1
  fi
done

secret=(--secret-id "vontagenta-$environment-app" --region eu-west-2)

# The values stay in private temporary files and shell variables, not in
# arguments, so they don't show up in the process list.
umask 077
folder="$(mktemp -d)"
trap 'rm -rf "$folder"' EXIT

# Only a secret with no value yet starts empty. Any other error stops here, so
# that it can't replace the settings that are there.
if ! aws secretsmanager get-secret-value "${secret[@]}" --query SecretString --output text \
  >"$folder/settings.json" 2>"$folder/error"; then
  if ! grep -q "ResourceNotFoundException.*AWSCURRENT" "$folder/error"; then
    cat "$folder/error" >&2
    exit 1
  fi
  echo '{}' >"$folder/settings.json"
fi

echo "Saving to vontagenta-$environment-app. Press Enter to use the placeholder \"not-configured\"."
for name in "${names[@]}"; do
  read -rsp "$name: " value
  echo
  printf '%s' "${value:-not-configured}" >"$folder/value"
  jq --arg name "$name" --rawfile value "$folder/value" '.[$name] = $value' \
    "$folder/settings.json" >"$folder/new.json"
  mv "$folder/new.json" "$folder/settings.json"
done

# The aws CLI on Windows needs a Windows path.
file="$folder/settings.json"
if command -v cygpath >/dev/null 2>&1; then
  file="$(cygpath -m "$file")"
fi
aws secretsmanager put-secret-value "${secret[@]}" --secret-string "file://$file" >/dev/null
echo "Saved."

missing="$(jq -r --args '$ARGS.positional - keys | join(" ")' "$folder/settings.json" "${all_names[@]}")"
if [[ -n "$missing" ]]; then
  echo "Still missing, so the app can't start: $missing"
fi
