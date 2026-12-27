# Server names are global, so they need a suffix.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

resource "azurerm_postgresql_flexible_server" "main" {
  name                = "psql-${var.name}-${random_string.suffix.result}"
  resource_group_name = var.resource_group_name
  location            = var.location
  version             = "18"
  sku_name            = "B_Standard_B1ms"
  storage_mb          = 32768

  backup_retention_days = 7

  # Reachable only from the virtual network
  public_network_access_enabled = false
  delegated_subnet_id           = azurerm_subnet.postgresql.id
  private_dns_zone_id           = azurerm_private_dns_zone.postgresql.id

  # No passwords, so there's no administrator login either
  authentication {
    active_directory_auth_enabled = true
    password_auth_enabled         = false
    tenant_id                     = var.tenant_id
  }

  tags = var.tags

  lifecycle {
    ignore_changes = [zone] # Azure chooses it
  }

  # The rules must be in place before there's a server to reach
  depends_on = [
    azurerm_subnet_network_security_group_association.postgresql,
    azurerm_private_dns_zone_virtual_network_link.postgresql,
  ]
}

resource "azurerm_postgresql_flexible_server_active_directory_administrator" "main" {
  server_name         = azurerm_postgresql_flexible_server.main.name
  resource_group_name = var.resource_group_name
  tenant_id           = var.tenant_id
  object_id           = var.migrations_identity.principal_id
  principal_name      = var.migrations_identity.name
  principal_type      = "ServicePrincipal"

  # Once the migrations have run, this identity owns the database, and Azure
  # refuses to remove an administrator that owns something. Destroying the
  # environment leaves it alone, and it goes when the server is deleted.
  lifecycle {
    destroy = false
  }
}
