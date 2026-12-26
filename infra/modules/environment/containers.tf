resource "azurerm_log_analytics_workspace" "main" {
  name                = "log-${var.name}"
  resource_group_name = var.resource_group_name
  location            = var.location
  sku                 = "PerGB2018"
  retention_in_days   = 30
  daily_quota_gb      = var.log_daily_cap_gb

  # Refuses the workspace's shared keys, so reading or sending logs needs an
  # Azure role
  local_authentication_enabled = false

  tags = var.tags
}

# The environment only. The web app and the migrations job are deployed into it
# separately. It can have public apps, but nothing is public until one is added.
#
# Azure puts its load balancer and public IP addresses in a resource group of
# its own, named ME_..., and deletes that group with the environment.
resource "azurerm_container_app_environment" "main" {
  name                     = "cae-${var.name}"
  resource_group_name      = var.resource_group_name
  location                 = var.location
  infrastructure_subnet_id = azurerm_subnet.containers.id
  logs_destination         = "azure-monitor"

  # Pay for what runs, with no reserved servers
  workload_profile {
    name                  = "Consumption"
    workload_profile_type = "Consumption"
  }

  tags = var.tags

  # Deleting it has taken over 25 minutes, close to the default limit of 30
  timeouts {
    delete = "60m"
  }
}

# Sending logs this way doesn't need the workspace's shared key.
resource "azurerm_monitor_diagnostic_setting" "containers" {
  name                       = "logs"
  target_resource_id         = azurerm_container_app_environment.main.id
  log_analytics_workspace_id = azurerm_log_analytics_workspace.main.id

  enabled_log {
    category = "ContainerAppConsoleLogs"
  }

  enabled_log {
    category = "ContainerAppSystemLogs"
  }
}
