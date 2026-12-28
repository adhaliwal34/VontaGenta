output "app_url" {
  value = module.environment.app_url
}

output "resource_group_name" {
  value = azurerm_resource_group.main.name
}

# Each command is on one line, so it works in any shell.
output "next_steps" {
  description = "Commands that set up the database and add a user."
  value       = <<-EOT
    1. Set up the database:
    az containerapp job start --name ${module.environment.migrations_job_name} --resource-group ${azurerm_resource_group.main.name}

    2. Check that it worked. Repeat this until it says Succeeded:
    az containerapp job execution list --name ${module.environment.migrations_job_name} --resource-group ${azurerm_resource_group.main.name} --query "[].properties.status" --output tsv

    3. Open the app. The first visit is slow:
    ${module.environment.app_url}

    4. Create a user, while the app is running:
    az containerapp exec --name ${module.environment.web_app_name} --resource-group ${azurerm_resource_group.main.name} --command "dotnet /app/VontaGenta.dll create-user"
  EOT
}
