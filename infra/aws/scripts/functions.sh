# shellcheck shell=bash
# shellcheck disable=SC2034 # The scripts that source this use the variables
# Used by test-environment.sh and create-user.sh, which set ENVIRONMENT.
#
# Bash ignores "set -e" in a function that's called from an "if", so these
# return their errors themselves.

folder=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
name="vontagenta-$ENVIRONMENT"
export AWS_REGION=eu-west-2 AWS_PAGER=""
discard=/dev/null # Where curl puts pages that nobody reads

# On Windows, the programs end lines with a carriage return, and Git Bash changes
# arguments that look like paths, such as the names of logs
if command -v cygpath > /dev/null 2>&1; then
  export MSYS_NO_PATHCONV=1
  discard=NUL # Without that change, curl can't find /dev/null
  folder=$(cygpath -m "$folder")
  aws() { command aws "$@" | tr -d '\r'; }
  jq() { command jq "$@" | tr -d '\r'; }
fi

# --- Signing in --------------------------------------------------------------

# Stops if you're signed in to a different account from the bootstrap's
check_account() {
  local expected actual
  if ! expected=$(terraform -chdir="$folder/bootstrap" output -raw account_id 2> /dev/null) ||
    [[ ! "$expected" =~ ^[0-9]{12}$ ]]; then
    echo "Can't read the bootstrap's state. Check that you're signed in to AWS, and that the bootstrap is set up on this machine (see infra/aws/README.md)." >&2
    return 1
  fi
  actual=$(aws sts get-caller-identity --query Account --output text) || return 1
  if [[ "$actual" != "$expected" ]]; then
    echo "You're signed in to account $actual, but the bootstrap is in $expected." >&2
    return 1
  fi
  service="arn:aws:ecs:$AWS_REGION:$actual:service/$name/$name-web"
}

# Seconds between questions to AWS. The tests make it shorter.
interval=${INTERVAL:-10}

# --- The migrations ----------------------------------------------------------

# Runs one image with the settings that Terraform gave the migrations, and waits
# for it. ECS can't run a different image with the same settings, so this saves a
# copy of them and removes it afterwards.
run_migrations() {
  local image=$1 settings definition subnets group network task status="" code=""
  settings=$(aws ecs describe-task-definition --task-definition "$name-migrations" \
    --query taskDefinition --output json) || return 1
  settings=$(jq --arg image "$image" '
    {family, taskRoleArn, executionRoleArn, networkMode, containerDefinitions,
      volumes, requiresCompatibilities, cpu, memory}
    | with_entries(select(.value != null))
    | .containerDefinitions[0].image = $image' <<< "$settings") || return 1
  definition=$(aws ecs register-task-definition --cli-input-json "$settings" \
    --query taskDefinition.taskDefinitionArn --output text) || return 1

  subnets=$(aws ec2 describe-subnets --filters "Name=tag:Name,Values=$name-containers-*" \
    --query "Subnets[].SubnetId" --output json) || return 1
  group=$(aws ec2 describe-security-groups --filters "Name=group-name,Values=$name-migrations" \
    --query "SecurityGroups[].GroupId" --output json) || return 1
  # The public address is only for fetching the image. Its group lets nothing in.
  network=$(jq --null-input --compact-output --argjson subnets "$subnets" --argjson groups "$group" \
    '{awsvpcConfiguration: {subnets: $subnets, securityGroups: $groups, assignPublicIp: "ENABLED"}}') || return 1

  task=$(aws ecs run-task --cluster "$name" --task-definition "$definition" --launch-type FARGATE \
    --network-configuration "$network" --query "tasks[0].taskArn" --output text) || task=None
  if [[ "$task" != None ]]; then
    echo "Started ${task##*/}"
    # Stops waiting after 10 minutes, as Azure does
    for ((i = 0; i < 60; i++)); do
      status=$(aws ecs describe-tasks --cluster "$name" --tasks "$task" \
        --query "tasks[0].lastStatus" --output text) || status="" # AWS may answer next time
      [[ "$status" == STOPPED ]] && break
      sleep "$interval"
    done
    if [[ "$status" == STOPPED ]]; then
      code=$(aws ecs describe-tasks --cluster "$name" --tasks "$task" \
        --query "tasks[0].containers[0].exitCode" --output text) || code=""
    else
      aws ecs stop-task --cluster "$name" --task "$task" --output text > /dev/null || true
    fi
  fi

  aws ecs deregister-task-definition --task-definition "$definition" --output text > /dev/null || true
  if [[ "$code" == 0 ]]; then
    echo "The migrations have run."
    return 0
  fi
  echo "The migrations didn't finish. Status: ${status:-not started}, exit code: ${code:-none}"
  return 1
}

# --- The web app -------------------------------------------------------------

# The settings of the version that visitors get. While an update is being rolled
# out there are two, and the older one is the one that's known to work.
running_version() {
  aws ecs describe-express-gateway-service --service-arn "$service" --output json |
    jq --exit-status '.service.activeConfigurations | sort_by(.createdAt)[0]'
}

running_image() {
  local version
  version=$(running_version) || return 1
  jq --exit-status --raw-output .primaryContainer.image <<< "$version"
}

# Switches the app to an image and waits until all visitors get it. AWS tries it
# with a few of them first, and goes back by itself if it doesn't work.
switch_to() {
  local image=$1 version updates container revision status
  version=$(running_version) || return 1
  # An update that was interrupted is still going on, and has to be replaced
  updates=$(aws ecs list-service-deployments --cluster "$name" --service "$service" \
    --status PENDING IN_PROGRESS --query "length(serviceDeployments)" --output text) || return 1
  if [[ "$updates" == 0 && "$(jq --raw-output .primaryContainer.image <<< "$version")" == "$image" ]]; then
    echo "$image is already running."
    return 0
  fi

  container=$(jq --arg image "$image" '.primaryContainer | .image = $image' <<< "$version") || return 1
  revision=$(aws ecs update-express-gateway-service --service-arn "$service" --primary-container "$container" \
    --query service.targetConfiguration.serviceRevisionArn --output text) || return 1

  for ((i = 0; i < 120; i++)); do
    status=$(aws ecs list-service-deployments --cluster "$name" --service "$service" \
      --query "serviceDeployments[?targetServiceRevisionArn=='$revision'] | [0].status" --output text) || status=""
    case "$status" in
      SUCCESSFUL)
        echo "$image is ready."
        return 0
        ;;
      STOPPED | ROLLBACK_SUCCESSFUL | ROLLBACK_FAILED)
        break
        ;;
    esac
    sleep "$interval"
  done
  echo "$image didn't start. Status: ${status:-unknown}"
  return 1
}

app_address() {
  local version endpoint
  version=$(running_version) || return 1
  endpoint=$(jq --exit-status --raw-output '.ingressPaths[0].endpoint' <<< "$version") || return 1
  endpoint=${endpoint#https://}
  echo "https://${endpoint%/}"
}

# Stops retrying after 3 minutes, so that a slow failure leaves time to go back
check_page() {
  curl --fail --silent --show-error --output "$discard" --max-time 30 \
    --retry 10 --retry-delay 5 --retry-all-errors --retry-max-time 180 "$1" || return 1
  echo "$1 works"
}

# Without HTTPS there must be a redirect to it, an error or no answer. AWS chooses
# which, but doesn't listen for plain HTTP at the moment. A proxy on your own
# network may then answer with an error such as 503. The app itself has just
# worked with HTTPS, so it would have answered 200.
check_https_only() {
  local answer
  answer=$(curl --silent --output "$discard" --max-time 10 --write-out '%{http_code} %{redirect_url}' \
    "http://${1#https://}/health/live") || true
  echo "Without HTTPS: ${answer:-no answer}"
  [[ "$answer" == "000"* || "$answer" == 30[1278]" https://"* || "$answer" == [45]* ]]
}
