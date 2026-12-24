#!/usr/bin/env bash
# One-time (re-runnable) database bootstrap for the Azure environment.
#
# Creates the schema owner and app roles, loads DatabaseSetup/*.sql, and grants
# the app role DML rights. Mirrors DatabaseSetup/01..03 but works with Azure's
# non-superuser admin and doesn't need the Docker /vonta-sql mount.
#
# Needs: terraform (state already applied), az (logged in), psql.
# Your IP must be in allowed_client_ips in terraform.tfvars.
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
tf_dir="$repo_root/infra/terraform"
sql_dir="$repo_root/DatabaseSetup"

tf_out() { terraform -chdir="$tf_dir" output -raw "$1"; }

kv="$(tf_out key_vault_name)"
host="$(tf_out postgres_host)"
admin="$(tf_out postgres_admin_login)"
db="$(tf_out database_name)"
owner="$(tf_out db_owner_user)"
app="$(tf_out db_app_user)"

# tr strips the \r that the Windows az CLI can leave on tsv output in Git Bash.
secret() { az keyvault secret show --vault-name "$kv" --name "$1" --query value -o tsv | tr -d '\r'; }

admin_pw="$(secret pg-admin-password)"
owner_pw="$(secret db-owner-password)"
app_pw="$(secret db-app-password)"

export PGHOST="$host" PGPORT=5432 PGDATABASE="$db" PGSSLMODE=require

echo "==> Creating roles on $host"
# The role passwords go to psql on stdin as \set lines, not as -v arguments,
# so they don't show up in the process list. printf is a bash builtin, so no
# child process gets them as arguments either. They need no quoting because
# Terraform generates them from [A-Za-z0-9-_.~] only (see postgres.tf).
{
  printf '\\set owner_pw %s\n\\set app_pw %s\n' "$owner_pw" "$app_pw"
  cat <<'SQL'
SELECT format('CREATE ROLE %I LOGIN', :'owner')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'owner') \gexec
SELECT format('CREATE ROLE %I LOGIN', :'app')
WHERE NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = :'app') \gexec

-- Always (re)set passwords so they match Key Vault.
SELECT format('ALTER ROLE %I PASSWORD %L', :'owner', :'owner_pw') \gexec
SELECT format('ALTER ROLE %I PASSWORD %L', :'app', :'app_pw') \gexec

SELECT format('GRANT ALL PRIVILEGES ON DATABASE %I TO %I', :'db', :'owner') \gexec
SELECT format('GRANT ALL ON SCHEMA public TO %I', :'owner') \gexec
SELECT format('GRANT CONNECT ON DATABASE %I TO %I', :'db', :'app') \gexec
SQL
} | PGUSER="$admin" PGPASSWORD="$admin_pw" psql -v ON_ERROR_STOP=1 -q \
  -v owner="$owner" -v app="$app" -v db="$db"

export PGUSER="$owner" PGPASSWORD="$owner_pw"

if [[ "$(psql -tAc "SELECT to_regclass('public.clients') IS NOT NULL")" == "t" ]]; then
  echo "==> Schema already present, skipping schema and seed"
else
  echo "==> Loading schema and seed data"
  # Each file wraps itself in BEGIN/COMMIT.
  psql -v ON_ERROR_STOP=1 -q \
    -f "$sql_dir/migrations/0001_initial_schema.sql" \
    -f "$sql_dir/migrations/0002_seed_data.sql"
fi

echo "==> Granting app role access"
psql -v ON_ERROR_STOP=1 -q -v app="$app" <<'SQL'
SELECT format('GRANT USAGE ON SCHEMA public TO %I', :'app') \gexec
SELECT format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO %I', :'app') \gexec
SELECT format('GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO %I', :'app') \gexec
-- Tables the owner creates later (schema changes) get the same rights.
SELECT format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO %I', :'app') \gexec
SELECT format('ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO %I', :'app') \gexec
SQL

echo "==> Database ready"
