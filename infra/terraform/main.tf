data "azurerm_client_config" "current" {}

# Short random suffix so globally unique names (web app, Postgres, Key Vault)
# don't collide between developers.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

locals {
  base   = "${var.name}-${var.environment}"
  suffix = random_string.suffix.result

  tags = merge({
    app         = "VontaGenta"
    environment = var.environment
    managed_by  = "terraform"
  }, var.tags)

  db_name       = "vonta_genta_db"
  db_owner_user = "vonta_genta_db_user"
  db_app_user   = "vonta_genta_app_user"
}

resource "azurerm_resource_group" "main" {
  name     = "rg-${local.base}"
  location = var.location
  tags     = local.tags
}
