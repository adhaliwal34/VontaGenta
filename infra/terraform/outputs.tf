output "resource_group_name" {
  value = azurerm_resource_group.main.name
}

output "webapp_name" {
  value = azurerm_linux_web_app.main.name
}

output "webapp_url" {
  value = "https://${azurerm_linux_web_app.main.default_hostname}"
}

output "key_vault_name" {
  value = azurerm_key_vault.main.name
}

output "postgres_host" {
  value = azurerm_postgresql_flexible_server.main.fqdn
}

output "postgres_admin_login" {
  value = var.postgres_admin_login
}

output "database_name" {
  value = local.db_name
}

output "db_owner_user" {
  value = local.db_owner_user
}

output "db_app_user" {
  value = local.db_app_user
}
