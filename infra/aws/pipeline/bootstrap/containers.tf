# The roles that the containers run as, and that ECS uses to start them. Created
# here, not with the environment, because the pipeline can't create roles.

locals {
  workloads = merge([
    for environment in local.environments : {
      "${environment}-app" = {
        environment = environment
        logs        = "web"
        # Only the migrations can sign in as the owner of the database
        database_user = "vonta_genta_app_user"
      }
      "${environment}-migrations" = {
        environment   = environment
        logs          = "migrations"
        database_user = "vonta_genta_migrations"
      }
    }
  ]...)

  # Only containers in this account can use the roles
  container_trust = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Principal = { Service = "ecs-tasks.amazonaws.com" }
      Action    = "sts:AssumeRole"
      Condition = {
        StringEquals = { "aws:SourceAccount" = var.account_id }
        ArnLike      = { "aws:SourceArn" = "${local.arn.ecs}:*" }
      }
    }]
  })
}

# --- What the code in a container can do -------------------------------------

resource "aws_iam_role" "workload" {
  for_each = local.workloads

  name               = "${var.name}-${each.key}"
  description        = "What the ${each.value.logs} container runs as"
  assume_role_policy = local.container_trust

  tags = { environment = each.value.environment }
}

# The server's ID in the ARN isn't known until it exists, so this names only the
# user. The network rules decide which servers a container can reach.
resource "aws_iam_role_policy" "workload_database" {
  for_each = local.workloads

  name = "database"
  role = aws_iam_role.workload[each.key].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "SignInToPostgreSQL"
      Effect   = "Allow"
      Action   = "rds-db:connect"
      Resource = "${local.arn.rds-db}:dbuser:*/${each.value.database_user}"
    }]
  })
}

# Lets create-user.sh run a command in a container of the app. Whoever does that
# also needs ecs:ExecuteCommand, which no pipeline role has.
resource "aws_iam_role_policy" "app_commands" {
  for_each = local.environments

  name = "commands"
  role = aws_iam_role.workload["${each.key}-app"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid    = "ConnectToAnAdministrator"
      Effect = "Allow"
      Action = [
        "ssmmessages:CreateControlChannel",
        "ssmmessages:CreateDataChannel",
        "ssmmessages:OpenControlChannel",
        "ssmmessages:OpenDataChannel",
      ]
      Resource = "*" # These can't be limited
    }]
  })
}

# --- What ECS can do to start a container ------------------------------------

resource "aws_iam_role" "execution" {
  for_each = local.workloads

  name               = "${var.name}-${each.key}-execution"
  description        = "What ECS uses to start the ${each.value.logs} container"
  assume_role_policy = local.container_trust

  tags = { environment = each.value.environment }
}

resource "aws_iam_role_policy" "execution_logs" {
  for_each = local.workloads

  name = "logs"
  role = aws_iam_role.execution[each.key].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "WriteLogs"
      Effect   = "Allow"
      Action   = ["logs:CreateLogStream", "logs:PutLogEvents"]
      Resource = "${local.arn.logs}:log-group:/${local.base[each.value.environment]}/${each.value.logs}:*"
    }]
  })
}

resource "aws_iam_role_policy" "app_secret" {
  for_each = local.environments

  name = "secrets"
  role = aws_iam_role.execution["${each.key}-app"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "ReadTheAppsSettings"
      Effect   = "Allow"
      Action   = "secretsmanager:GetSecretValue"
      Resource = aws_secretsmanager_secret.app[each.key].arn
    }]
  })
}

# The password that AWS gives a new server, which stops working after the first
# migrations run. AWS chooses the secret's name, and tags it with the server's ARN.
resource "aws_iam_role_policy" "master_password" {
  for_each = local.environments

  name = "secrets"
  role = aws_iam_role.execution["${each.key}-migrations"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "ReadTheFirstDatabasePassword"
      Effect   = "Allow"
      Action   = "secretsmanager:GetSecretValue"
      Resource = "${local.arn.secretsmanager}:secret:rds!db-*"
      Condition = {
        ArnLike = { "aws:ResourceTag/aws:rds:primaryDBInstanceArn" = "${local.arn.rds}:db:${local.base[each.key]}-*" }
      }
    }]
  })
}

# --- What ECS can do to manage the load balancer -----------------------------

resource "aws_iam_role" "load_balancer" {
  for_each = local.environments

  name        = "${local.base[each.key]}-load-balancer"
  description = "What ECS uses to manage the web app's load balancer, certificate and scaling"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Principal = { Service = "ecs.amazonaws.com" }
      Action    = "sts:AssumeRole"
    }]
  })

  tags = { environment = each.key }
}

# AWS's own policy for this, so that it keeps up with what Express Mode needs
resource "aws_iam_role_policy_attachment" "load_balancer" {
  for_each = local.environments

  role       = aws_iam_role.load_balancer[each.key].name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AmazonECSInfrastructureRoleforExpressGatewayServices"
}
