# One environment, created and destroyed by .github/workflows/change-environment.yml.
# Test and production differ only by name.

data "azurerm_client_config" "current" {}

# The bootstrap created the group and the identities, so that they and their role
# assignments outlive the environment.
data "azurerm_resource_group" "environment" {
  name = "rg-${var.name}-${var.environment}"
}

data "azurerm_user_assigned_identity" "app" {
  name                = "id-${var.name}-${var.environment}-app"
  resource_group_name = "rg-${var.name}-pipeline"
}

data "azurerm_user_assigned_identity" "migrations" {
  name                = "id-${var.name}-${var.environment}-migrations"
  resource_group_name = "rg-${var.name}-pipeline"
}

module "environment" {
  source = "../../modules/environment"

  name                = "${var.name}-${var.environment}"
  resource_group_name = data.azurerm_resource_group.environment.name
  location            = data.azurerm_resource_group.environment.location
  tenant_id           = data.azurerm_client_config.current.tenant_id
  key_vault_name      = var.key_vault_name

  # The migrations own the database schema. The web app has its own identity,
  # which gets only the limited role that the migrations create for it.
  app_identity = {
    id           = data.azurerm_user_assigned_identity.app.id
    client_id    = data.azurerm_user_assigned_identity.app.client_id
    principal_id = data.azurerm_user_assigned_identity.app.principal_id
  }

  migrations_identity = {
    id           = data.azurerm_user_assigned_identity.migrations.id
    client_id    = data.azurerm_user_assigned_identity.migrations.client_id
    name         = data.azurerm_user_assigned_identity.migrations.name
    principal_id = data.azurerm_user_assigned_identity.migrations.principal_id
  }

  tags = {
    app         = "VontaGenta"
    environment = var.environment
    managed_by  = "terraform-pipeline"
  }
}
