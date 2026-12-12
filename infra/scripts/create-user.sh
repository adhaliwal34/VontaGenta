#!/usr/bin/env bash
# Create a user in the Azure database, for environments where registration is
# turned off. Runs the app's `create-user` command locally against Azure
# PostgreSQL, so the password is hashed by ASP.NET Identity and never stored
# in a file or passed on the command line.
#
#   bash infra/scripts/create-user.sh
#
# Needs: terraform (state already applied), az (logged in), dotnet SDK.
# Your IP must be in allowed_client_ips in terraform.tfvars.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tf_dir="$repo_root/infra/terraform"
project="$repo_root/src/VontaGenta/VontaGenta.csproj"

kv="$(terraform -chdir="$tf_dir" output -raw key_vault_name)"

# tr strips the \r that the Windows az CLI can leave on tsv output in Git Bash.
# The environment variable overrides any connection string in a local
# appsettings*.json file.
ConnectionStrings__ApplicationDbContext="$(az keyvault secret show --vault-name "$kv" \
  --name db-connection-string --query value -o tsv | tr -d '\r')"
export ConnectionStrings__ApplicationDbContext

# --no-launch-profile so launchSettings.json doesn't switch on Development.
dotnet run --project "$project" --no-launch-profile -- create-user
