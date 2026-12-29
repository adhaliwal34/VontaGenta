# Checks who can reach the database, how they sign in, and which role and secrets
# each container gets. Uses a mock provider, so it doesn't sign in to AWS or
# create anything.

mock_provider "aws" {
  mock_data "aws_caller_identity" {
    defaults = { account_id = "000000000000" }
  }

  mock_data "aws_region" {
    defaults = { region = "eu-west-2" }
  }

  mock_data "aws_availability_zones" {
    defaults = { names = ["eu-west-2a", "eu-west-2b", "eu-west-2c"] }
  }

  mock_data "aws_secretsmanager_secret" {
    defaults = { arn = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:app" }
  }

  mock_resource "aws_db_instance" {
    defaults = {
      address = "db.example.com"
      master_user_secret = [{
        kms_key_id    = "key"
        secret_arn    = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:master"
        secret_status = "active"
      }]
    }
  }

  mock_resource "aws_ecs_express_gateway_service" {
    defaults = {
      ingress_paths = [{ access_type = "PUBLIC", endpoint = "web.ecs.eu-west-2.on.aws" }]
    }
  }
}

# The groups need different IDs, so the assertions can tell them apart

override_resource {
  target = aws_security_group.web
  values = { id = "sg-web" }
}

override_resource {
  target = aws_security_group.migrations
  values = { id = "sg-migrations" }
}

override_resource {
  target = aws_security_group.postgresql
  values = { id = "sg-postgresql" }
}

override_resource {
  target = aws_route_table.containers
  values = { id = "rtb-containers" }
}

# --- The module --------------------------------------------------------------

variables {
  name                          = "vontagenta-test"
  app_role_arn                  = "arn:aws:iam::000000000000:role/app"
  app_execution_role_arn        = "arn:aws:iam::000000000000:role/app-execution"
  migrations_role_arn           = "arn:aws:iam::000000000000:role/migrations"
  migrations_execution_role_arn = "arn:aws:iam::000000000000:role/migrations-execution"
  infrastructure_role_arn       = "arn:aws:iam::000000000000:role/load-balancer"
  app_secret_arn                = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:app"
}

run "module" {
  module {
    source = "../../modules/environment"
  }

  assert {
    condition = (
      !aws_db_instance.main.publicly_accessible &&
      aws_db_instance.main.vpc_security_group_ids == toset(["sg-postgresql"]) &&
      aws_db_instance.main.db_subnet_group_name == aws_db_subnet_group.postgresql.name &&
      aws_db_subnet_group.postgresql.subnet_ids == toset(aws_subnet.postgresql[*].id)
    )
    error_message = "PostgreSQL must have no public access and be in its own subnets."
  }

  # Only the containers' subnets have a route to the internet
  assert {
    condition = (
      aws_route.internet.route_table_id == "rtb-containers" &&
      toset(aws_route_table_association.containers[*].subnet_id) == toset(aws_subnet.containers[*].id) &&
      aws_subnet.containers[*].cidr_block == ["10.0.0.0/24", "10.0.1.0/24"] &&
      aws_subnet.postgresql[*].cidr_block == ["10.0.2.0/28", "10.0.2.16/28"]
    )
    error_message = "PostgreSQL's subnets must have no route to the internet."
  }

  assert {
    condition = (
      aws_db_instance.main.storage_encrypted &&
      one(aws_db_parameter_group.postgresql.parameter).name == "rds.force_ssl" &&
      one(aws_db_parameter_group.postgresql.parameter).value == "1"
    )
    error_message = "PostgreSQL's storage and connections must be encrypted."
  }

  # The first migrations run turns the master user's password off
  assert {
    condition = (
      aws_db_instance.main.iam_database_authentication_enabled &&
      aws_db_instance.main.manage_master_user_password &&
      aws_db_instance.main.password == null
    )
    error_message = "PostgreSQL must accept IAM sign-in, and Terraform must never have its password."
  }

  # Every rule, so one that's added to these resources or loosened fails here
  assert {
    condition = sort([
      for rule in concat(
        aws_vpc_security_group_ingress_rule.web_from_load_balancer,
        values(aws_vpc_security_group_ingress_rule.postgresql),
      ) : "${rule.security_group_id} from ${coalesce(rule.cidr_ipv4, rule.referenced_security_group_id)} ${rule.ip_protocol} ${rule.from_port}-${rule.to_port}"
      ]) == tolist([
      "sg-postgresql from sg-migrations tcp 5432-5432",
      "sg-postgresql from sg-web tcp 5432-5432",
      "sg-web from 10.0.0.0/24 tcp 8080-8080",
      "sg-web from 10.0.1.0/24 tcp 8080-8080",
    ])
    error_message = "The rules for incoming traffic have changed. If that's intended, update this list."
  }

  assert {
    condition = sort([
      for rule in concat(
        values(aws_vpc_security_group_egress_rule.https),
        [aws_vpc_security_group_egress_rule.web_to_smtp],
        values(aws_vpc_security_group_egress_rule.to_postgresql),
      ) : "${rule.security_group_id} to ${coalesce(rule.cidr_ipv4, rule.referenced_security_group_id)} ${rule.ip_protocol} ${rule.from_port}-${rule.to_port}"
      ]) == tolist([
      "sg-migrations to 0.0.0.0/0 tcp 443-443",
      "sg-migrations to sg-postgresql tcp 5432-5432",
      "sg-web to 0.0.0.0/0 tcp 443-443",
      "sg-web to 0.0.0.0/0 tcp 587-587",
      "sg-web to sg-postgresql tcp 5432-5432",
    ])
    error_message = "The rules for outgoing traffic have changed. If that's intended, update this list."
  }

  assert {
    condition = (
      aws_ecs_express_gateway_service.web.network_configuration[0].security_groups == toset(["sg-web"]) &&
      aws_ecs_express_gateway_service.web.primary_container[0].container_port == 8080
    )
    error_message = "The app must have only its own network rules."
  }

  assert {
    condition = (
      aws_ecs_express_gateway_service.web.task_role_arn == var.app_role_arn &&
      aws_ecs_express_gateway_service.web.execution_role_arn == var.app_execution_role_arn &&
      aws_ecs_task_definition.migrations.task_role_arn == var.migrations_role_arn &&
      aws_ecs_task_definition.migrations.execution_role_arn == var.migrations_execution_role_arn
    )
    error_message = "The app and the migrations must each have only their own roles."
  }

  # Every setting, so a new one that should be a secret gets noticed
  assert {
    condition = {
      for env in aws_ecs_express_gateway_service.web.primary_container[0].environment : env.name => env.value
      } == {
      ASPNETCORE_FORWARDEDHEADERS_ENABLED     = "true"
      AWS__SES_SMTP_ENDPOINT                  = "email-smtp.us-east-1.amazonaws.com"
      AWS__SES_SMTP_PORT                      = "587"
      ConnectionStrings__ApplicationDbContext = "Host=db.example.com;Database=vonta_genta_db;SSL Mode=VerifyFull;Root Certificate=/app/certificates/aws-rds-eu-west-2.pem;GSS Encryption Mode=Disable;Username=vonta_genta_app_user"
      Database__AwsRegion                     = "eu-west-2"
      RegistrationEnabled                     = "true"
      Serilog__MinimumLevel                   = "Warning"
      Serilog__Using__0                       = "Serilog.Sinks.Console"
      Serilog__WriteTo__0__Name               = "Console"
    }
    error_message = "The app's settings have changed. If that's intended, update this list."
  }

  assert {
    condition = {
      for secret in aws_ecs_express_gateway_service.web.primary_container[0].secret : secret.name => secret.value_from
      } == {
      AWS__SES_SMTP_PASSWORD = "${var.app_secret_arn}:ses-smtp-password::"
      AWS__SES_SMTP_USERNAME = "${var.app_secret_arn}:ses-smtp-username::"
      Emails__FromEmail      = "${var.app_secret_arn}:from-email::"
      Hcaptcha__Secret       = "${var.app_secret_arn}:hcaptcha-secret::"
      Hcaptcha__SiteKey      = "${var.app_secret_arn}:hcaptcha-site-key::"
    }
    error_message = "The app must read every secret from its own secret in Secrets Manager."
  }

  assert {
    condition = {
      for env in jsondecode(aws_ecs_task_definition.migrations.container_definitions)[0].environment : env.name => env.value
      } == {
      VONTA_MIGRATIONS_AWS_REGION        = "eu-west-2"
      VONTA_MIGRATIONS_CONNECTION_STRING = "Host=db.example.com;Database=vonta_genta_db;SSL Mode=VerifyFull;Root Certificate=/app/certificates/aws-rds-eu-west-2.pem;GSS Encryption Mode=Disable;Username=vonta_genta_migrations"
    }
    error_message = "The migrations must sign in as the master user, with no password in their settings."
  }

  assert {
    condition = jsondecode(aws_ecs_task_definition.migrations.container_definitions)[0].secrets == [{
      name      = "VONTA_MIGRATIONS_MASTER_PASSWORD"
      valueFrom = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:master:password::"
    }]
    error_message = "The migrations must get the first password from the secret that AWS made for it."
  }

  # A tag could be moved to a different image
  assert {
    condition = alltrue([
      for image in [
        aws_ecs_express_gateway_service.web.primary_container[0].image,
        jsondecode(aws_ecs_task_definition.migrations.container_definitions)[0].image,
      ] : can(regex("^ghcr\\.io/adhaliwal34/vontagenta-(web|migrations)@sha256:[0-9a-f]{64}$", image))
    ])
    error_message = "The first images must be this repo's own, fixed by digest."
  }
}

# --- The pipeline's environment ----------------------------------------------

run "test_uses_its_own_roles_and_secret" {
  variables {
    name        = "vontagenta"
    environment = "test"
  }

  assert {
    condition = (
      data.aws_secretsmanager_secret.app.name == "vontagenta-test-app" &&
      local.roles == "arn:aws:iam::000000000000:role/vontagenta-test" &&
      output.app_url == "https://web.ecs.eu-west-2.on.aws"
    )
    error_message = "Test must use its own roles and secret."
  }
}

run "unknown_environment_is_refused" {
  command = plan

  variables {
    name        = "vontagenta"
    environment = "production"
  }

  expect_failures = [var.environment]
}
