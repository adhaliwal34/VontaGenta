#!/usr/bin/env bash
# Build the app and push it to the App Service created by Terraform.
#
#   infra/scripts/deploy-app.sh
#
# Target defaults to the Terraform outputs; override with
# AZURE_RESOURCE_GROUP / AZURE_WEBAPP_NAME to deploy without Terraform state.
#
# Needs: dotnet SDK, az (logged in), and zip or Python.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tf_dir="$repo_root/infra/terraform"
project="$repo_root/src/VontaGenta/VontaGenta.csproj"
out_dir="$repo_root/infra/.publish"
zip_path="$repo_root/infra/.publish.zip"

rg="${AZURE_RESOURCE_GROUP:-$(terraform -chdir="$tf_dir" output -raw resource_group_name)}"
app="${AZURE_WEBAPP_NAME:-$(terraform -chdir="$tf_dir" output -raw webapp_name)}"

echo "==> Publishing $project"
rm -rf "$out_dir" "$zip_path"
dotnet publish "$project" -c Release -o "$out_dir" --nologo

# appsettings.* is gitignored and usually holds a developer's local DB string
# and AWS/hCaptcha secrets, and `dotnet publish` copies it into the output.
# Swap in the checked-in example (for the Serilog layout etc.); every secret in
# it is overridden by App Service settings backed by Key Vault.
rm -f "$out_dir"/appsettings*.json
cp "$repo_root/src/VontaGenta/appsettings.example.json" "$out_dir/appsettings.json"

echo "==> Zipping"
if command -v zip >/dev/null 2>&1; then
  (cd "$out_dir" && zip -qr "$zip_path" .)
else
  # Try py first: on Windows, python3/python are often Microsoft Store stubs
  # that `command -v` finds but that don't run Python.
  py_bin="$(command -v py || command -v python3 || command -v python)"
  # Entries must sit at the zip root, so zip "." from inside the folder.
  (cd "$out_dir" && "$py_bin" -m zipfile -c "$zip_path" .)
fi

host="$(az webapp show -g "$rg" -n "$app" --query defaultHostName -o tsv | tr -d '\r')"

# A deploy that lands while the site is restarting is lost when the restart
# finishes, so wait until the site answers before pushing.
wait_for_site() {
  local deadline=$((SECONDS + 600)) code
  echo "==> Waiting for https://$host to respond"
  while (( SECONDS < deadline )); do
    code="$(curl -s -o /dev/null -w '%{http_code}' --max-time 30 "https://$host/" || true)"
    if [[ "$code" =~ ^[234] ]]; then
      return 0
    fi
    echo "    not ready (HTTP ${code:-none}), retrying in 15s"
    sleep 15
  done
  echo "Site didn't respond within 10 minutes; trying the deploy anyway." >&2
}

max_attempts=2
for attempt in $(seq 1 "$max_attempts"); do
  wait_for_site
  echo "==> Deploying to $app ($rg), attempt $attempt of $max_attempts"
  if az webapp deploy --resource-group "$rg" --name "$app" \
    --src-path "$zip_path" --type zip --clean true --restart true; then
    echo "==> Done: https://$host"
    exit 0
  fi
done

echo "Deploy failed after $max_attempts attempts. Check the startup logs:" >&2
echo "  az webapp log download -g $rg -n $app" >&2
exit 1
