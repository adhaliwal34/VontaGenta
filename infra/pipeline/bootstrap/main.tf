# Run once by an Owner of the subscription. Creates what the pipeline needs
# before it can run, and what it must not be able to change: the state storage,
# its own identities and role assignments, and the Key Vaults.

data "azurerm_client_config" "current" {}

# Storage account and Key Vault names are global, so they need a suffix.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

locals {
  suffix = random_string.suffix.result

  # "short" is for names with a tight length limit.
  environments = {
    test       = { short = "test" }
    production = { short = "prod" }
  }

  tags = {
    app        = "VontaGenta"
    managed_by = "terraform-bootstrap"
  }
}

# Holds everything here except the environments' groups. The pipeline identities
# have no role on the group itself, only on a few resources in it.
resource "azurerm_resource_group" "pipeline" {
  name     = "rg-${var.name}-pipeline"
  location = var.location
  tags     = local.tags
}

# Empty groups that the pipeline fills. The infra identities can't create
# resource groups, because that needs rights on the whole subscription.
resource "azurerm_resource_group" "environment" {
  for_each = local.environments

  name     = "rg-${var.name}-${each.key}"
  location = var.location
  tags     = merge(local.tags, { environment = each.key })
}
