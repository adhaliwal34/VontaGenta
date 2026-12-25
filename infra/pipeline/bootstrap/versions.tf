terraform {
  required_version = ">= 1.9"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.40"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
    time = {
      source  = "hashicorp/time"
      version = "~> 0.12"
    }
  }

  # The first run uses local state, because the storage account for remote state
  # doesn't exist yet. See backend.tf.example.
}

provider "azurerm" {
  subscription_id = var.subscription_id

  # The storage account has no shared keys, so use Entra ID.
  storage_use_azuread = true

  # The pipeline identities can't register resource providers, because that
  # needs rights on the whole subscription. Register everything the pipeline
  # needs here instead. The names are case-sensitive.
  resource_provider_registrations = "none"
  resource_providers_to_register = [
    "Microsoft.App",
    "Microsoft.Consumption",
    "Microsoft.ContainerService",
    "Microsoft.DBforPostgreSQL",
    "Microsoft.KeyVault",
    "Microsoft.ManagedIdentity",
    "Microsoft.Network",
    "Microsoft.OperationalInsights",
    "Microsoft.Storage",
    "microsoft.insights",
  ]

  features {
    key_vault {
      # Purge protection is on, so a deleted vault can't be purged early.
      purge_soft_delete_on_destroy = false
    }
    storage {
      # Containers are managed through Azure Resource Manager, so Terraform
      # doesn't need access to the data in the account.
      data_plane_available = false
    }
  }
}
