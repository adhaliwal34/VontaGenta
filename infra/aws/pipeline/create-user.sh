#!/usr/bin/env bash
# Adds a user to the test environment on AWS, for when registration doesn't work.
# It asks for an email address, a name, a time zone and a password.
#
#   bash infra/aws/pipeline/create-user.sh test
#
# Nobody can open a command in the running app, so this starts a second copy of
# it, runs the command there, and stops it. The copy gets no visitors.
#
# Needs: jq, and aws with its Session Manager plugin (signed in as an administrator).
set -euo pipefail

if [[ "${1:-}" != test ]]; then
  echo "Usage: create-user.sh test" >&2
  exit 1
fi

export AWS_REGION=eu-west-2
name="vontagenta-$1"
account=$(aws sts get-caller-identity --query Account --output text)

# The version that visitors get, with its settings
app=$(aws ecs describe-express-gateway-service --output json \
  --service-arn "arn:aws:ecs:$AWS_REGION:$account:service/$name/$name-web" |
  jq --exit-status '.service.activeConfigurations | sort_by(.createdAt)[0]')
definition=$(jq --exit-status --raw-output .taskDefinitionArn <<<"$app")
network=$(jq --compact-output '{awsvpcConfiguration: {subnets: .networkConfiguration.subnets,
  securityGroups: .networkConfiguration.securityGroups, assignPublicIp: "ENABLED"}}' <<<"$app")

task=$(aws ecs run-task --cluster "$name" --task-definition "$definition" --launch-type FARGATE \
  --enable-execute-command --network-configuration "$network" --query "tasks[0].taskArn" --output text)
[[ "$task" != None ]] || { echo "AWS didn't start the copy." >&2; exit 1; }
trap 'aws ecs stop-task --cluster "$name" --task "$task" --output text >/dev/null; echo "Stopped the copy."' EXIT

echo "Starting a copy of the app. This takes a minute or two."
aws ecs wait tasks-running --cluster "$name" --tasks "$task"
agent=""
for _ in {1..30}; do
  agent=$(aws ecs describe-tasks --cluster "$name" --tasks "$task" --output text \
    --query "tasks[0].containers[0].managedAgents[?name=='ExecuteCommandAgent'] | [0].lastStatus")
  [[ "$agent" == RUNNING ]] && break
  sleep 5
done
[[ "$agent" == RUNNING ]] || { echo "The copy isn't ready for commands. Try again." >&2; exit 1; }

aws ecs execute-command --cluster "$name" --task "$task" --interactive \
  --command "dotnet /app/VontaGenta.dll create-user"
