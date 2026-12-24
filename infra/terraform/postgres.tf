resource "random_password" "pg_admin" {
  length           = 32
  special          = true
  override_special = "-_.~"
}

# Owns the schema (matches DatabaseSetup/01-init-db.sql).
resource "random_password" "db_owner" {
  length           = 32
  special          = true
  override_special = "-_.~"
}

# Least-privilege login the web app uses (matches DatabaseSetup/02-app-user.sql).
resource "random_password" "db_app" {
  length           = 32
  special          = true
  override_special = "-_.~"
}

resource "azurerm_postgresql_flexible_server" "main" {
  name                = "psql-${local.base}-${local.suffix}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  version             = var.postgres_version
  sku_name            = var.postgres_sku
  storage_mb          = var.postgres_storage_mb

  administrator_login    = var.postgres_admin_login
  administrator_password = random_password.pg_admin.result

  backup_retention_days         = 7
  public_network_access_enabled = true

  authentication {
    password_auth_enabled         = true
    active_directory_auth_enabled = false
  }

  tags = local.tags

  lifecycle {
    # Azure picks a zone if none is given; don't fight it on later plans.
    ignore_changes = [zone, high_availability]
  }
}

resource "azurerm_postgresql_flexible_server_database" "main" {
  name      = local.db_name
  server_id = azurerm_postgresql_flexible_server.main.id
  charset   = "UTF8"
  collation = "en_US.utf8"
}

# 0.0.0.0 - 0.0.0.0 is Azure's special rule for "allow Azure services", which
# lets App Service reach the server without VNet integration. See README for
# the private-networking alternative.
resource "azurerm_postgresql_flexible_server_firewall_rule" "azure_services" {
  name             = "AllowAzureServices"
  server_id        = azurerm_postgresql_flexible_server.main.id
  start_ip_address = "0.0.0.0"
  end_ip_address   = "0.0.0.0"
}

resource "azurerm_postgresql_flexible_server_firewall_rule" "clients" {
  for_each = toset(var.allowed_client_ips)

  name             = "client-${replace(each.value, ".", "-")}"
  server_id        = azurerm_postgresql_flexible_server.main.id
  start_ip_address = each.value
  end_ip_address   = each.value
}
