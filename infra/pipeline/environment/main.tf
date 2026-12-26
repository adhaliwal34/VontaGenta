# One environment, created and destroyed by .github/workflows/environments.yml.
# Test and production differ only by name.

data "azurerm_client_config" "current" {}

# The bootstrap created the group and the identity, so that they and their role
# assignments outlive the environment.
data "azurerm_resource_group" "environment" {
  name = "rg-${var.name}-${var.environment}"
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

  # The migrations own the database schema. The web app has its own identity,
  # which gets no rights here.
  postgresql_administrator = {
    name         = data.azurerm_user_assigned_identity.migrations.name
    principal_id = data.azurerm_user_assigned_identity.migrations.principal_id
  }

  tags = {
    app         = "VontaGenta"
    environment = var.environment
    managed_by  = "terraform-pipeline"
  }
}
