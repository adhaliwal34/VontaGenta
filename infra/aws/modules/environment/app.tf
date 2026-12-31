# The web app and the migrations. Terraform creates them and owns their settings.
# The deployments choose which image they run.

locals {
  # What a new environment starts with, until its first deployment. They're from
  # commit 88c711b. The web app starts without its database, but must be able to
  # read it once the first deployment has run the migrations. If it can't, errors
  # from its visitors can make AWS cancel that deployment. Nothing runs this
  # migrations image, because a deployment always chooses its own first.
  first_images = {
    web        = "ghcr.io/adhaliwal34/vontagenta-web@sha256:3ff2a462de528fd7bd97d2f1b49e87b48417cbd0aa790764a501cfa3c277f5bf"
    migrations = "ghcr.io/adhaliwal34/vontagenta-migrations@sha256:4533b88c403a9a22734ec9eb4dbe1d9f91b6ff3d37b11439b61a316d12ff0532"
  }

  # No password: each container signs in with an IAM token instead. The token is
  # sent as the password, so the server's certificate must be checked. The images
  # have no Kerberos library, so Npgsql mustn't look for it.
  database_connection = join(";", [
    "Host=${aws_db_instance.main.address}",
    "Database=vonta_genta_db",
    "SSL Mode=VerifyFull",
    "Root Certificate=/app/certificates/aws-rds-eu-west-2.pem",
    "GSS Encryption Mode=Disable",
  ])

  # Settings that come from Secrets Manager, and their names there. The app can't
  # start if one is missing.
  app_secrets = {
    AWS__SES_SMTP_USERNAME = "ses-smtp-username"
    AWS__SES_SMTP_PASSWORD = "ses-smtp-password"
    Emails__FromEmail      = "from-email"
    Hcaptcha__SiteKey      = "hcaptcha-site-key"
    Hcaptcha__Secret       = "hcaptcha-secret"
  }

  app_settings = {
    ConnectionStrings__ApplicationDbContext = "${local.database_connection};Username=vonta_genta_app_user"
    Database__AwsRegion                     = data.aws_region.current.region

    # The load balancer handles HTTPS and passes on the visitor's address and protocol
    ASPNETCORE_FORWARDEDHEADERS_ENABLED = "true"

    RegistrationEnabled    = "true"
    AWS__SES_SMTP_ENDPOINT = var.ses_smtp_endpoint
    AWS__SES_SMTP_PORT     = "587"

    # Warnings and errors go to the console, which ECS sends to the log group
    Serilog__Using__0         = "Serilog.Sinks.Console"
    Serilog__MinimumLevel     = "Warning"
    Serilog__WriteTo__0__Name = "Console"
  }
}

# ECS Express Mode is the closest match to Azure Container Apps: AWS adds the
# load balancer, an HTTPS address with a certificate, and the scaling.
resource "aws_ecs_express_gateway_service" "web" {
  service_name = "${var.name}-web"
  cluster      = aws_ecs_cluster.main.name
  cpu          = "512"
  memory       = "1024"

  task_role_arn           = var.app_role_arn
  execution_role_arn      = var.app_execution_role_arn
  infrastructure_role_arn = var.infrastructure_role_arn

  # Only asks whether the app is running, because the database doesn't exist until
  # the first deployment. It also means that visitors get the app's own error page
  # if the database is down. Deployments check /health/ready.
  health_check_path     = "/health/live"
  wait_for_steady_state = true

  # Unlike in Azure, it can't stop when nobody is using it
  scaling_target = [{
    min_task_count            = 1
    max_task_count            = 1
    auto_scaling_metric       = "AVERAGE_CPU"
    auto_scaling_target_value = 60
  }]

  network_configuration = [{
    subnets         = aws_subnet.containers[*].id
    security_groups = [aws_security_group.web.id]
  }]

  primary_container {
    image          = local.first_images.web
    container_port = 8080

    aws_logs_configuration = [{
      log_group         = aws_cloudwatch_log_group.web.name
      log_stream_prefix = "web"
    }]

    dynamic "environment" {
      for_each = local.app_settings

      content {
        name  = environment.key
        value = environment.value
      }
    }

    dynamic "secret" {
      for_each = local.app_secrets

      content {
        name       = secret.key
        value_from = "${var.app_secret_arn}:${secret.value}::"
      }
    }
  }

  lifecycle {
    ignore_changes = [primary_container[0].image] # The deployments choose it
  }

  # It needs the internet to start, and until it has stopped
  depends_on = [
    aws_route.internet,
    aws_route_table_association.containers,
    aws_vpc_security_group_ingress_rule.web_from_load_balancer,
    aws_vpc_security_group_egress_rule.https,
    aws_vpc_security_group_egress_rule.to_postgresql,
    aws_vpc_security_group_ingress_rule.postgresql,
  ]
}

# Runs when a deployment starts it, before the app is updated. It signs in as the
# owner of the database, which the app never does.
resource "aws_ecs_task_definition" "migrations" {
  family                   = "${var.name}-migrations"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = "512"
  memory                   = "1024"
  task_role_arn            = var.migrations_role_arn
  execution_role_arn       = var.migrations_execution_role_arn

  container_definitions = jsonencode([{
    name      = "migrations"
    image     = local.first_images.migrations
    essential = true

    environment = [
      {
        name  = "VONTA_MIGRATIONS_CONNECTION_STRING"
        value = "${local.database_connection};Username=${aws_db_instance.main.username}"
      },
      {
        name  = "VONTA_MIGRATIONS_AWS_REGION"
        value = data.aws_region.current.region
      },
    ]

    # Works until the first run turns it off
    secrets = [{
      name      = "VONTA_MIGRATIONS_MASTER_PASSWORD"
      valueFrom = "${one(aws_db_instance.main.master_user_secret).secret_arn}:password::"
    }]

    logConfiguration = {
      logDriver = "awslogs"
      options = {
        awslogs-group         = aws_cloudwatch_log_group.migrations.name
        awslogs-region        = data.aws_region.current.region
        awslogs-stream-prefix = "migrations"
      }
    }
  }])
}
