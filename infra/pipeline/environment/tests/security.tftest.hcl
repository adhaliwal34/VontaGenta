# Checks who can reach the database and how they sign in. Uses a mock provider,
# so it doesn't sign in to Azure or create anything.

mock_provider "azurerm" {
  mock_data "azurerm_client_config" {
    defaults = { tenant_id = "00000000-0000-0000-0000-000000000001" }
  }

  mock_data "azurerm_user_assigned_identity" {
    defaults = { principal_id = "00000000-0000-0000-0000-000000000002" }
  }

  # The provider checks the format of the IDs it's given, and mocked ones are
  # random text.
  mock_resource "azurerm_virtual_network" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet"
    }
  }

  mock_resource "azurerm_subnet" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet/subnets/subnet"
    }
  }

  mock_resource "azurerm_network_security_group" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/networkSecurityGroups/nsg"
    }
  }

  mock_resource "azurerm_private_dns_zone" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/privateDnsZones/zone"
    }
  }

  mock_resource "azurerm_postgresql_flexible_server" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.DBforPostgreSQL/flexibleServers/psql"
    }
  }

  mock_resource "azurerm_log_analytics_workspace" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.OperationalInsights/workspaces/log"
    }
  }

  mock_resource "azurerm_container_app_environment" {
    defaults = {
      id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.App/managedEnvironments/cae"
    }
  }
}

# In the module's test the two subnets need different IDs, so the assertions can
# tell them apart.

override_resource {
  target = azurerm_subnet.containers
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet/subnets/containers"
  }
}

override_resource {
  target = azurerm_subnet.postgresql
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/rg/providers/Microsoft.Network/virtualNetworks/vnet/subnets/postgresql"
  }
}

# --- The module --------------------------------------------------------------

variables {
  name                = "vontagenta-test"
  resource_group_name = "rg-vontagenta-test"
  location            = "uksouth"
  tenant_id           = "00000000-0000-0000-0000-000000000001"
  postgresql_administrator = {
    name         = "migrations"
    principal_id = "00000000-0000-0000-0000-000000000002"
  }
}

run "module" {
  module {
    source = "../../modules/environment"
  }

  assert {
    condition = (
      !azurerm_postgresql_flexible_server.main.public_network_access_enabled &&
      azurerm_postgresql_flexible_server.main.delegated_subnet_id == azurerm_subnet.postgresql.id
    )
    error_message = "PostgreSQL must have no public access and be in its own subnet."
  }

  assert {
    condition = (
      one(azurerm_postgresql_flexible_server.main.authentication).active_directory_auth_enabled &&
      !one(azurerm_postgresql_flexible_server.main.authentication).password_auth_enabled &&
      azurerm_postgresql_flexible_server.main.administrator_password == null
    )
    error_message = "PostgreSQL must accept Entra ID sign-in only, with no passwords."
  }

  assert {
    condition = (
      azurerm_postgresql_flexible_server_active_directory_administrator.main.object_id == var.postgresql_administrator.principal_id &&
      azurerm_postgresql_flexible_server_active_directory_administrator.main.principal_name == var.postgresql_administrator.name
    )
    error_message = "The administrator must be the identity the module was given."
  }

  # Every rule, in order, so one that's added or loosened fails here
  assert {
    condition = {
      for direction in ["Inbound", "Outbound"] : direction => [
        for priority in sort([
          for rule in azurerm_network_security_group.postgresql.security_rule :
          format("%04d", rule.priority) if rule.direction == direction
          ]) : one([
          for rule in azurerm_network_security_group.postgresql.security_rule :
          "${rule.access} ${rule.protocol} from ${rule.source_address_prefix} to ${rule.destination_address_prefix} port ${rule.destination_port_range}"
          if rule.direction == direction && rule.priority == tonumber(priority)
        ])
      ]
      } == {
      Inbound = [
        "Allow Tcp from 10.0.0.0/24 to 10.0.1.0/28 port 5432",
        "Allow Tcp from 10.0.1.0/28 to 10.0.1.0/28 port 5432",
        "Deny * from * to * port *",
      ]
      Outbound = [
        "Allow Tcp from 10.0.1.0/28 to 10.0.1.0/28 port 5432",
        "Allow Tcp from 10.0.1.0/28 to AzureActiveDirectory port 443",
        "Allow Tcp from 10.0.1.0/28 to Storage port 443",
        "Deny * from * to * port *",
      ]
    }
    error_message = "PostgreSQL's network rules have changed. If that's intended, update this list."
  }

  assert {
    condition = (
      one(azurerm_subnet.containers.address_prefixes) == "10.0.0.0/24" &&
      one(azurerm_subnet.postgresql.address_prefixes) == "10.0.1.0/28" &&
      azurerm_container_app_environment.main.infrastructure_subnet_id == azurerm_subnet.containers.id
    )
    error_message = "The containers must be in the subnet that the network rules allow."
  }

  assert {
    condition = (
      azurerm_subnet_network_security_group_association.postgresql.subnet_id == azurerm_subnet.postgresql.id &&
      azurerm_subnet_network_security_group_association.postgresql.network_security_group_id == azurerm_network_security_group.postgresql.id
    )
    error_message = "The network rules must be attached to PostgreSQL's subnet."
  }

  assert {
    condition = (
      !azurerm_log_analytics_workspace.main.local_authentication_enabled &&
      azurerm_log_analytics_workspace.main.daily_quota_gb > 0
    )
    error_message = "The log workspace must refuse shared keys and have a daily cap."
  }
}

# --- The pipeline's environments ---------------------------------------------

run "test_uses_its_own_group_and_identity" {
  variables {
    name        = "vontagenta"
    environment = "test"
  }

  # The mock returns whichever name it was asked for
  assert {
    condition = (
      data.azurerm_resource_group.environment.name == "rg-vontagenta-test" &&
      data.azurerm_user_assigned_identity.migrations.resource_group_name == "rg-vontagenta-pipeline" &&
      module.environment.postgresql_administrator == "id-vontagenta-test-migrations"
    )
    error_message = "Test must use its own group, with its migrations identity as the administrator."
  }
}

run "production_uses_its_own_group_and_identity" {
  variables {
    name        = "vontagenta"
    environment = "production"
  }

  assert {
    condition = (
      data.azurerm_resource_group.environment.name == "rg-vontagenta-production" &&
      data.azurerm_user_assigned_identity.migrations.resource_group_name == "rg-vontagenta-pipeline" &&
      module.environment.postgresql_administrator == "id-vontagenta-production-migrations"
    )
    error_message = "Production must use its own group, with its migrations identity as the administrator."
  }
}

run "unknown_environment_is_refused" {
  command = plan

  variables {
    name        = "vontagenta"
    environment = "staging"
  }

  expect_failures = [var.environment]
}
