# A short-lived environment for someone reviewing the project. It uses the same
# module as the pipeline's test and production environments, but shares nothing
# else with them.

data "azurerm_client_config" "current" {}

locals {
  base = "${var.name}-${var.environment}"

  tags = merge({
    app         = "VontaGenta"
    environment = var.environment
    managed_by  = "terraform"
  }, var.tags)
}

resource "azurerm_resource_group" "main" {
  name     = "rg-${local.base}"
  location = var.location
  tags     = local.tags
}

# The migrations own the database, and the web app gets only the limited role
# that they create for it. Separate identities keep it that way.
resource "azurerm_user_assigned_identity" "app" {
  name                = "id-${local.base}-app"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

resource "azurerm_user_assigned_identity" "migrations" {
  name                = "id-${local.base}-migrations"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

module "environment" {
  source = "../modules/environment"

  name                = local.base
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tenant_id           = data.azurerm_client_config.current.tenant_id

  registration_enabled = var.registration_enabled
  key_vault_name       = one(azurerm_key_vault.main[*].name)
  ses_smtp_endpoint    = var.ses_smtp_endpoint

  app_identity = {
    id           = azurerm_user_assigned_identity.app.id
    client_id    = azurerm_user_assigned_identity.app.client_id
    principal_id = azurerm_user_assigned_identity.app.principal_id
  }

  migrations_identity = {
    id           = azurerm_user_assigned_identity.migrations.id
    name         = azurerm_user_assigned_identity.migrations.name
    client_id    = azurerm_user_assigned_identity.migrations.client_id
    principal_id = azurerm_user_assigned_identity.migrations.principal_id
  }

  tags = local.tags

  # With registration on, the app can't start until it can read its secrets
  depends_on = [azurerm_key_vault_secret.app]
}
