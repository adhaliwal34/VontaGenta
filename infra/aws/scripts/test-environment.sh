#!/usr/bin/env bash
# Creates the test environment on AWS, releases a version of the app to it, and
# destroys it, all from your own machine. Each prints how long it took.
#
#   bash infra/aws/scripts/test-environment.sh create
#   bash infra/aws/scripts/test-environment.sh deploy [COMMIT]
#   bash infra/aws/scripts/test-environment.sh logs
#   bash infra/aws/scripts/test-environment.sh destroy
#
# "deploy" uses the images that CI published for a commit on main: the latest, if
# you don't choose one.
#
# Needs: terraform, jq, git, curl, and aws (signed in as a deployer or an
# administrator, after setting up the bootstrap on this machine).
set -euo pipefail

ENVIRONMENT="test"
# shellcheck source=functions.sh
source "$(dirname "${BASH_SOURCE[0]}")/functions.sh"

fail() {
  echo "Error: $1" >&2
  exit 1
}

connect_terraform() {
  local bucket
  bucket=$(terraform -chdir="$folder/bootstrap" output -raw state_bucket)
  terraform -chdir="$folder/environment" init -input=false -reconfigure -lockfile=readonly \
    -backend-config="bucket=$bucket" -backend-config="key=$ENVIRONMENT/terraform.tfstate"
}

# --- create and destroy ------------------------------------------------------
# Terraform shows its plan and asks before it does anything.

create() {
  connect_terraform
  SECONDS=0 # Includes the time you take to answer
  terraform -chdir="$folder/environment" apply -var="environment=$ENVIRONMENT"
  echo "It costs about \$0.09 an hour until you destroy it."
}

destroy() {
  connect_terraform
  SECONDS=0
  terraform -chdir="$folder/environment" destroy -var="environment=$ENVIRONMENT"
  check_nothing_is_left
}

# Something that isn't in the state would go on costing money. A load balancer
# that ECS left behind would be in the network, which AWS can't delete while
# there's anything in it.
check_nothing_is_left() {
  local networks databases clusters
  networks=$(aws ec2 describe-vpcs --output text --query "Vpcs[].VpcId" \
    --filters "Name=tag:app,Values=VontaGenta" "Name=tag:environment,Values=$ENVIRONMENT")
  databases=$(aws rds describe-db-instances --output text \
    --query "DBInstances[?starts_with(DBInstanceIdentifier, '$name-')].DBInstanceIdentifier")
  clusters=$(aws ecs describe-clusters --clusters "$name" --output text \
    --query "clusters[?status=='ACTIVE'].clusterName")
  if [[ -n "$networks$databases$clusters" ]]; then
    echo "Networks: $networks"
    echo "Databases: $databases"
    echo "Clusters: $clusters"
    fail "These are still in AWS. Delete them in the AWS console."
  fi
  echo "The network, database and cluster are gone."
}

# --- deploy ------------------------------------------------------------------

# Prints an image's name with its digest. A tag can be moved to another image, so
# from here on it's known by its digest. The images are public.
find_image() {
  local repository="adhaliwal34/vontagenta-$1" tag=$2 token digest
  token=$(curl --fail --silent --show-error \
    "https://ghcr.io/token?scope=repository:$repository:pull" | jq --exit-status --raw-output .token) || return 1
  digest=$(curl --fail --silent --head --header "Authorization: Bearer $token" \
    --header "Accept: application/vnd.oci.image.index.v1+json" \
    --header "Accept: application/vnd.oci.image.manifest.v1+json" \
    --header "Accept: application/vnd.docker.distribution.manifest.list.v2+json" \
    --header "Accept: application/vnd.docker.distribution.manifest.v2+json" \
    "https://ghcr.io/v2/$repository/manifests/$tag" |
    tr -d '\r' | sed -n 's/^docker-content-digest: //Ip') || return 1
  [[ "$digest" =~ ^sha256:[0-9a-f]{64}$ ]] || return 1
  echo "ghcr.io/$repository@$digest"
}

# AWS's own checks only ask whether the app is running, so this is the first one
# that needs the database. The registration page also shows that the hCaptcha site
# key was read.
check_app() {
  local address path
  address=$(app_address) || return 1
  for path in /health/ready /Identity/Account/Login /Identity/Account/Register; do
    if ! check_page "$address$path"; then
      echo "The new version is running, but $path doesn't work."
      return 1
    fi
  done
  if ! check_https_only "$address"; then
    echo "The app can be used without HTTPS."
    return 1
  fi
}

# It doesn't ask for /health/ready, because the version that a new environment
# starts with can't read a database in AWS.
go_back() {
  local web=$1 previous=$2 address
  trap - INT TERM
  [[ "$previous" != "$web" ]] || fail "This version was already running, so there's no other to go back to."
  echo "Going back to the previous version."
  if switch_to "$previous" && address=$(app_address) && check_page "$address/health/live"; then
    fail "The new version wasn't released. The previous one is running again."
  fi
  fail "Going back to the previous version didn't work either, so the app may be down."
}

# The migrations run before the app is updated, so if they fail the old version
# keeps running. They must work with that version too (see CLAUDE.md), also
# because a new version that doesn't work is replaced with the previous one.
# Going back doesn't undo the migrations.
deploy() {
  local commit web migrations previous
  git -C "$folder" fetch --quiet origin main
  commit=${1:-$(git -C "$folder" rev-parse FETCH_HEAD)}
  if [[ ! "$commit" =~ ^[0-9a-f]{40}$ ]] || ! git -C "$folder" merge-base --is-ancestor "$commit" FETCH_HEAD; then
    fail "$commit isn't the full ID of a commit on main."
  fi
  git -C "$folder" cat-file -e "$commit:src/certificates/aws-rds-eu-west-2.pem" 2> /dev/null ||
    fail "Commit $commit is from before the app worked on AWS."
  if ! web=$(find_image web "$commit") || ! migrations=$(find_image migrations "$commit"); then
    fail "CI hasn't published the images for $commit. If it was merged just now, wait for CI to finish."
  fi
  previous=$(running_image) || fail "The environment isn't there. Create it first."

  echo "Deploying $commit"
  run_migrations "$migrations" || fail "The app hasn't changed. To see why, run this script with \"logs\"."

  echo "Running now: $previous"
  # Also if you press Ctrl+C, because the new version hasn't been checked
  trap 'go_back "$web" "$previous"' INT TERM
  if ! switch_to "$web" || ! check_app; then
    go_back "$web" "$previous"
  fi
  trap - INT TERM
  echo "The app is at $(app_address). The address is public, so use made-up data only."
}

show_logs() {
  local container
  for container in migrations web; do
    echo "--- $container"
    aws logs tail "/$name/$container" --since 3h --format short || echo "Couldn't read this log."
  done
}

# -----------------------------------------------------------------------------

action=${1:-}
case "$action" in
  create | destroy | logs) [[ $# -eq 1 ]] || action="" ;;
  deploy) [[ $# -le 2 ]] || action="" ;;
  *) action="" ;;
esac
[[ -n "$action" ]] || fail "Usage: test-environment.sh create | deploy [COMMIT] | logs | destroy"

check_account
SECONDS=0
case "$action" in
  create) create ;;
  deploy) deploy "${2:-}" ;;
  destroy) destroy ;;
  logs) show_logs && exit ;;
esac
echo "$action took $((SECONDS / 60)) min $((SECONDS % 60)) s"
