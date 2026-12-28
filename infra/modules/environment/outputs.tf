output "container_app_environment_id" {
  value = azurerm_container_app_environment.main.id
}

output "app_url" {
  value = "https://${one(azurerm_container_app.web.ingress).fqdn}"
}

output "web_app_name" {
  value = azurerm_container_app.web.name
}

output "migrations_job_name" {
  value = azurerm_container_app_job.migrations.name
}

output "postgresql_host" {
  value = azurerm_postgresql_flexible_server.main.fqdn
}

output "postgresql_administrator" {
  description = "PostgreSQL user name of the administrator."
  value       = azurerm_postgresql_flexible_server_active_directory_administrator.main.principal_name
}
