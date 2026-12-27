terraform {
  required_version = ">= 1.16"

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.40"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
  }

  # The workflow adds the storage account, and the container named after the
  # environment. Each infra identity can only use its own container.
  backend "azurerm" {
    key              = "environment.tfstate"
    use_azuread_auth = true
  }
}

# The workflow sets the sign-in details in ARM_* environment variables.
provider "azurerm" {
  # The bootstrap registered them. The pipeline identities can't, because that
  # needs rights on the whole subscription.
  resource_provider_registrations = "none"

  features {
    log_analytics_workspace {
      # Otherwise a new workspace with the same name brings back the old one
      permanently_delete_on_destroy = true
    }
  }
}
