# One environment, created and destroyed by .github/workflows/aws-change-environment.yml.

data "aws_caller_identity" "current" {}

# The bootstrap created the roles and the secret, so that they outlive the
# environment. The infra role can't read IAM, so this works out their ARNs.
locals {
  base  = "${var.name}-${var.environment}"
  roles = "arn:aws:iam::${data.aws_caller_identity.current.account_id}:role/${local.base}"
}

data "aws_secretsmanager_secret" "app" {
  name = "${local.base}-app"
}

module "environment" {
  source = "../../modules/environment"

  name           = local.base
  app_secret_arn = data.aws_secretsmanager_secret.app.arn

  # The migrations own the database schema. The web app has its own role, which
  # can only sign in as the limited one that the migrations create for it.
  app_role_arn                  = "${local.roles}-app"
  app_execution_role_arn        = "${local.roles}-app-execution"
  migrations_role_arn           = "${local.roles}-migrations"
  migrations_execution_role_arn = "${local.roles}-migrations-execution"
  infrastructure_role_arn       = "${local.roles}-load-balancer"
}
