# The web app and the migrations job. Terraform creates them and owns their
# settings. In test and production, the deployments choose which image they run.

locals {
  # What a new environment starts with. Test and production run these until their
  # first deployment, and a reviewer's environment always does. The app can start
  # before the migrations have created its database. The job doesn't run until
  # something starts it. These passed Deploy to test, as commit efb1e38. The
  # summary of each run that passes has the lines to update them.
  first_images = {
    web        = "ghcr.io/adhaliwal34/vontagenta-web@sha256:4db680007a3d0f6cf98ac7d6af1a8f8c1727e14913ddfadf44fa19020f9f0ad5"
    migrations = "ghcr.io/adhaliwal34/vontagenta-migrations@sha256:e3d8fd952d4a0e7bfd6bbe26ce9288be26dbc98da69a1783b3043b4ea525ba69"
  }

  # No password: each container signs in with an Entra ID token instead. The
  # token is sent as the password, so the server's certificate must be checked.
  # The images have no Kerberos library, so Npgsql mustn't look for it.
  database_connection = join(";", [
    "Host=${azurerm_postgresql_flexible_server.main.fqdn}",
    "Database=vonta_genta_db",
    "SSL Mode=VerifyFull",
    "GSS Encryption Mode=Disable",
  ])

  # Settings that come from Key Vault, and the names of their secrets there.
  # The app can't start if one is missing. It only needs them for registration
  # and sending email, so there are none if registration is off.
  app_secrets = var.registration_enabled ? {
    AWS__SES_SMTP_USERNAME = "ses-smtp-username"
    AWS__SES_SMTP_PASSWORD = "ses-smtp-password"
    Emails__FromEmail      = "from-email"
    Hcaptcha__SiteKey      = "hcaptcha-site-key"
    Hcaptcha__Secret       = "hcaptcha-secret"
  } : {}

  app_settings = {
    ConnectionStrings__ApplicationDbContext = "${local.database_connection};Username=vonta_genta_app_user"
    Database__ManagedIdentityClientId       = var.app_identity.client_id

    # Azure handles HTTPS and passes on the visitor's address and protocol
    ASPNETCORE_FORWARDEDHEADERS_ENABLED = "true"

    RegistrationEnabled    = tostring(var.registration_enabled)
    AWS__SES_SMTP_ENDPOINT = var.ses_smtp_endpoint
    AWS__SES_SMTP_PORT     = "587"

    # Warnings and errors go to the console, which Azure sends to the log workspace
    Serilog__Using__0         = "Serilog.Sinks.Console"
    Serilog__MinimumLevel     = "Warning"
    Serilog__WriteTo__0__Name = "Console"
  }
}

resource "azurerm_container_app" "web" {
  name                         = "ca-${var.name}"
  resource_group_name          = var.resource_group_name
  container_app_environment_id = azurerm_container_app_environment.main.id
  workload_profile_name        = "Consumption"
  revision_mode                = "Single"
  tags                         = var.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [var.app_identity.id]
  }

  dynamic "secret" {
    for_each = toset(values(local.app_secrets))

    content {
      name                = secret.value
      key_vault_secret_id = "https://${var.key_vault_name}.vault.azure.net/secrets/${secret.value}"
      identity            = var.app_identity.id
    }
  }

  ingress {
    external_enabled           = true
    target_port                = 8080
    allow_insecure_connections = false # Redirects HTTP to HTTPS

    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = 0 # Stops when nobody is using it, so the first visit is slow
    max_replicas = 1

    container {
      name   = "web"
      image  = local.first_images.web
      cpu    = 0.5
      memory = "1Gi"

      dynamic "env" {
        for_each = local.app_settings

        content {
          name  = env.key
          value = env.value
        }
      }

      dynamic "env" {
        for_each = local.app_secrets

        content {
          name        = env.key
          secret_name = env.value
        }
      }

      # None of these checks the database, which doesn't exist until the first
      # deployment. It also means that visitors get the app's own error page if
      # the database is down. Deployments check /health/ready.
      startup_probe {
        transport               = "HTTP"
        port                    = 8080
        path                    = "/health/live"
        interval_seconds        = 3
        failure_count_threshold = 30
      }

      readiness_probe {
        transport = "HTTP"
        port      = 8080
        path      = "/health/live"
      }

      liveness_probe {
        transport = "HTTP"
        port      = 8080
        path      = "/health/live"
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].container[0].image] # The deployments choose it
  }

  # So that the first logs aren't lost
  depends_on = [azurerm_monitor_diagnostic_setting.containers]
}

# Runs when a deployment starts it, before the app is updated. It signs in as
# the owner of the database, which the app never does.
resource "azurerm_container_app_job" "migrations" {
  name                         = "caj-${var.name}"
  resource_group_name          = var.resource_group_name
  location                     = var.location
  container_app_environment_id = azurerm_container_app_environment.main.id
  workload_profile_name        = "Consumption"
  tags                         = var.tags

  replica_timeout_in_seconds = 600
  replica_retry_limit        = 0 # A failed migration needs a person to look at it

  manual_trigger_config {
    parallelism              = 1
    replica_completion_count = 1
  }

  identity {
    type         = "UserAssigned"
    identity_ids = [var.migrations_identity.id]
  }

  template {
    container {
      name   = "migrations"
      image  = local.first_images.migrations
      cpu    = 0.5
      memory = "1Gi"

      env {
        name  = "VONTA_MIGRATIONS_CONNECTION_STRING"
        value = "${local.database_connection};Username=${azurerm_postgresql_flexible_server_active_directory_administrator.main.principal_name}"
      }

      env {
        name  = "VONTA_MIGRATIONS_CLIENT_ID"
        value = var.migrations_identity.client_id
      }

      # The identity that can sign in as the app's limited role
      env {
        name  = "VONTA_MIGRATIONS_APP_OBJECT_ID"
        value = var.app_identity.principal_id
      }
    }
  }

  lifecycle {
    ignore_changes = [template[0].container[0].image] # The deployments choose it
  }

  depends_on = [azurerm_monitor_diagnostic_setting.containers]
}
