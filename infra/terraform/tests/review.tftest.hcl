# Checks what a reviewer's environment creates, with registration off and on.
# Uses a mock provider, so it doesn't sign in to Azure or create anything. The
# module's own settings are checked in infra/pipeline/environment/tests.

mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = {
      tenant_id = "00000000-0000-0000-0000-000000000001"
      object_id = "00000000-0000-0000-0000-00000000000a"
    }
  }

  # The provider checks the format of the IDs it's given, and mocked ones are
  # random text.
  mock_resource "azurerm_key_vault" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.KeyVault/vaults/kv"
    }
  }

  mock_resource "azurerm_virtual_network" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet"
    }
  }

  mock_resource "azurerm_subnet" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet/subnets/subnet"
    }
  }

  mock_resource "azurerm_network_security_group" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/networkSecurityGroups/nsg"
    }
  }

  mock_resource "azurerm_private_dns_zone" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/privateDnsZones/zone"
    }
  }

  mock_resource "azurerm_postgresql_flexible_server" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.DBforPostgreSQL/flexibleServers/psql"
    }
  }

  mock_resource "azurerm_log_analytics_workspace" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.OperationalInsights/workspaces/log"
    }
  }

  mock_resource "azurerm_container_app_environment" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.App/managedEnvironments/cae"
    }
  }
}

# Without this, the test would really wait
mock_provider "time" {}

override_resource {
  target = azurerm_user_assigned_identity.app
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.ManagedIdentity/userAssignedIdentities/app"
    client_id    = "00000000-0000-0000-0000-000000000003"
    principal_id = "00000000-0000-0000-0000-00000000000b"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.migrations
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.ManagedIdentity/userAssignedIdentities/migrations"
    client_id    = "00000000-0000-0000-0000-000000000004"
    principal_id = "00000000-0000-0000-0000-00000000000c"
  }
}

variables {
  subscription_id = "00000000-0000-0000-0000-000000000000"
}

run "only_a_subscription_is_needed" {
  assert {
    condition     = azurerm_resource_group.main.name == "rg-vontagenta-review"
    error_message = "The default environment must be called review."
  }

  assert {
    condition     = module.environment.postgresql_administrator == "id-vontagenta-review-migrations"
    error_message = "The migrations' identity must administer PostgreSQL, not the app's."
  }

  # Creating role assignments needs more than the Contributor role
  assert {
    condition = (
      length(azurerm_role_assignment.secrets_officer) == 0 &&
      length(azurerm_role_assignment.app_secrets) == 0 &&
      length(azurerm_key_vault.main) == 0 &&
      length(azurerm_key_vault_secret.app) == 0
    )
    error_message = "With registration off, there must be no Key Vault or role assignments."
  }

  assert {
    condition = alltrue([
      for command in [
        "job start --name caj-vontagenta-review --resource-group rg-vontagenta-review\n",
        "exec --name ca-vontagenta-review --resource-group rg-vontagenta-review --command \"dotnet /app/VontaGenta.dll create-user\"\n",
      ] : strcontains(output.next_steps, command)
    ])
    error_message = "The next steps must name this environment's job, app and group."
  }
}

run "registration_saves_the_secrets_in_a_key_vault" {
  variables {
    registration_enabled = true
    from_email           = "no-reply@example.com"
    ses_smtp_username    = "username"
    ses_smtp_password    = "password"
    hcaptcha_site_key    = "site-key"
    hcaptcha_secret      = "secret"
  }

  # The names that the module reads
  assert {
    condition = keys(azurerm_key_vault_secret.app) == [
      "from-email", "hcaptcha-secret", "hcaptcha-site-key", "ses-smtp-password", "ses-smtp-username",
    ]
    error_message = "The Key Vault must have every setting that the app reads from it."
  }

  assert {
    condition     = alltrue([for secret in azurerm_key_vault_secret.app : secret.value == null || secret.value == ""])
    error_message = "The secrets must use value_wo, so that they aren't saved in the state."
  }

  assert {
    condition = (
      azurerm_role_assignment.app_secrets[0].role_definition_name == "Key Vault Secrets User" &&
      azurerm_role_assignment.app_secrets[0].principal_id == azurerm_user_assigned_identity.app.principal_id
    )
    error_message = "The app must be able to read the secrets, but not change them."
  }

  assert {
    condition     = length(azurerm_key_vault.main[0].name) <= 24
    error_message = "Azure refuses a Key Vault name of more than 24 characters."
  }
}

run "registration_without_its_secrets_is_refused" {
  command = plan

  variables {
    registration_enabled = true
    from_email           = "no-reply@example.com"
    ses_smtp_username    = "username"
    ses_smtp_password    = " "
    hcaptcha_site_key    = "site-key"
  }

  expect_failures = [var.registration_enabled]
}

run "the_pipelines_names_are_refused" {
  command = plan

  variables {
    environment = "test"
  }

  expect_failures = [var.environment]
}
