#!/usr/bin/env bash
# Recreates the local development database in Docker, empty.
#
# Deletes the vonta_postgres container and the pg_data volume, which drops ALL
# data (users and orgs included), then starts a new container. On an empty
# volume Postgres runs 01-init-db.sql and 02-app-user.sql, which create the
# database and its roles. Same steps as "Example Postgres setup" in the README.
# Afterwards, run the migrations from your machine to create the tables.
#
# Run it where Docker runs (for example inside the Vagrant VM):
#   sudo bash /vonta-db-setup/rebuild-dev-db.sh       # asks before deleting
#   sudo bash /vonta-db-setup/rebuild-dev-db.sh --yes # doesn't ask
#
# Needs DatabaseSetup/.env (copy .env.example and set the passwords).
set -euo pipefail

container=vonta_postgres
volume=pg_data
image=postgres:18
setup_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [[ ! -f "$setup_dir/.env" ]]; then
  echo "Missing $setup_dir/.env. Copy .env.example to .env and set the passwords." >&2
  exit 1
fi

if ! docker info > /dev/null 2>&1; then
  echo "Can't reach Docker. Run this script with sudo, or as a user in the docker group." >&2
  exit 1
fi

if [[ "${1:-}" != "--yes" ]]; then
  read -r -p "This deletes the $container container and the $volume volume, with all their data. Continue? [y/N] " answer
  if [[ ! "$answer" =~ ^[Yy]$ ]]; then
    echo "Nothing changed."
    exit 0
  fi
fi

if docker container inspect "$container" > /dev/null 2>&1; then
  echo "Removing container $container"
  docker rm --force "$container" > /dev/null
fi

if docker volume inspect "$volume" > /dev/null 2>&1; then
  echo "Removing volume $volume"
  docker volume rm "$volume" > /dev/null
fi

echo "Starting a new $container container"
docker volume create "$volume" > /dev/null
docker run --name "$container" --env-file "$setup_dir/.env" \
  -v "$setup_dir/01-init-db.sql:/docker-entrypoint-initdb.d/01-init-db.sql:ro" \
  -v "$setup_dir/02-app-user.sql:/docker-entrypoint-initdb.d/02-app-user.sql:ro" \
  -v "$volume:/var/lib/postgresql" \
  -p 5432:5432 --restart always -d "$image" > /dev/null

# A failed init script stops the container, and --restart always then restarts
# it, so a restart count above 0 means the init failed.
echo "Waiting for the init scripts to finish"
for _ in $(seq 1 120); do
  if [[ "$(docker inspect -f '{{.RestartCount}}' "$container")" != "0" ]]; then
    break
  fi
  if docker logs "$container" 2>&1 | grep -q "PostgreSQL init process complete"; then
    if docker exec "$container" pg_isready -q; then
      echo "Empty database created. Next, from the repo root on your machine, set"
      echo "VONTA_MIGRATIONS_CONNECTION_STRING (see the README) and create the tables:"
      echo "  dotnet run --project src/VontaGenta.Migrations"
      echo "Then create the users in the DevUsers list in appsettings.Development.json:"
      echo "  dotnet run --project src/VontaGenta/VontaGenta.csproj -- create-dev-users"
      echo "or create one user by answering questions:"
      echo "  dotnet run --project src/VontaGenta/VontaGenta.csproj -- create-user"
      exit 0
    fi
  fi
  sleep 1
done

echo "The database init failed or didn't finish. Last lines of the container log:" >&2
docker logs --tail 40 "$container" >&2
echo "Fix the error and run this script again." >&2
exit 1
