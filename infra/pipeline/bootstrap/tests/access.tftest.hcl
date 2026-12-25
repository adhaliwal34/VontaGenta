# Checks who is trusted and what each identity can reach. Uses a mock provider,
# so it doesn't sign in to Azure or create anything.

mock_provider "azurerm" {
  mock_data "azurerm_subscription" {
    defaults = { id = "/subscriptions/00000000-0000-0000-0000-000000000000" }
  }

  mock_data "azurerm_client_config" {
    defaults = {
      tenant_id = "00000000-0000-0000-0000-000000000001"
      object_id = "owner"
    }
  }
}

variables {
  subscription_id       = "00000000-0000-0000-0000-000000000000"
  github_subject_prefix = "repo:owner@1/repo@2"
  budget_emails         = ["someone@example.com"]
}

# Mocked IDs are random, so set the ones the assertions compare. The last part
# of each ID, and each principal ID, is a readable name.

override_resource {
  target = azurerm_resource_group.environment["test"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/test-group"
  }
}

override_resource {
  target = azurerm_resource_group.environment["production"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/production-group"
  }
}

override_resource {
  target = azurerm_storage_account.state
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.Storage/storageAccounts/state"
  }
}

override_resource {
  target = azurerm_storage_container.bootstrap
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.Storage/storageAccounts/state/blobServices/default/containers/bootstrap-state"
  }
}

override_resource {
  target = azurerm_storage_container.environment["test"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.Storage/storageAccounts/state/blobServices/default/containers/test-state"
  }
}

override_resource {
  target = azurerm_storage_container.environment["production"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.Storage/storageAccounts/state/blobServices/default/containers/production-state"
  }
}

override_resource {
  target = azurerm_key_vault.environment["test"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.KeyVault/vaults/test-vault"
  }
}

override_resource {
  target = azurerm_key_vault.environment["production"]
  values = {
    id = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.KeyVault/vaults/production-vault"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.github["test-infra"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/test-infra"
    principal_id = "test-infra"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.github["test-deploy"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/test-deploy"
    principal_id = "test-deploy"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.github["production-infra"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/production-infra"
    principal_id = "production-infra"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.github["production-deploy"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/production-deploy"
    principal_id = "production-deploy"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.workload["test-app"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/test-app"
    principal_id = "test-app"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.workload["test-migrations"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/test-migrations"
    principal_id = "test-migrations"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.workload["production-app"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/production-app"
    principal_id = "production-app"
  }
}

override_resource {
  target = azurerm_user_assigned_identity.workload["production-migrations"]
  values = {
    id           = "/subscriptions/00000000-0000-0000-0000-000000000000/resourceGroups/pipeline/providers/Microsoft.ManagedIdentity/userAssignedIdentities/production-migrations"
    principal_id = "production-migrations"
  }
}

run "each_identity_reaches_only_its_own_environment" {
  assert {
    condition = toset([
      for a in concat(
        values(azurerm_role_assignment.infra_contributor),
        values(azurerm_role_assignment.infra_state),
        values(azurerm_role_assignment.infra_assign_identity),
        values(azurerm_role_assignment.deploy_apps),
        values(azurerm_role_assignment.deploy_jobs),
        values(azurerm_role_assignment.app_secrets),
        values(azurerm_role_assignment.secrets_officer),
        values(azurerm_role_assignment.cost_viewer),
        values(azurerm_role_assignment.troubleshooter),
        [azurerm_role_assignment.bootstrap_state],
      ) : "${a.principal_id}: ${a.role_definition_name} on ${basename(a.scope)}"
      ]) == toset([
      "production-app: Key Vault Secrets User on production-vault",
      "production-deploy: Container Apps Contributor on production-group",
      "production-deploy: Container Apps Jobs Contributor on production-group",
      "production-infra: Contributor on production-group",
      "production-infra: Managed Identity Operator on production-app",
      "production-infra: Managed Identity Operator on production-migrations",
      "production-infra: Storage Blob Data Contributor on production-state",
      "test-app: Key Vault Secrets User on test-vault",
      "test-deploy: Container Apps Contributor on test-group",
      "test-deploy: Container Apps Jobs Contributor on test-group",
      "test-infra: Contributor on test-group",
      "test-infra: Managed Identity Operator on test-app",
      "test-infra: Managed Identity Operator on test-migrations",
      "test-infra: Storage Blob Data Contributor on test-state",
      "owner: Key Vault Secrets Officer on production-vault",
      "owner: Key Vault Secrets Officer on test-vault",
      "owner: Storage Blob Data Contributor on bootstrap-state",
    ])
    error_message = "The role assignments have changed. If that's intended, update this list."
  }
}

run "github_trust_needs_the_matching_environment" {
  assert {
    condition = {
      for name, credential in azurerm_federated_identity_credential.github :
      basename(credential.user_assigned_identity_id) => credential.subject
      } == {
      test-infra        = "repo:owner@1/repo@2:environment:test-infra"
      test-deploy       = "repo:owner@1/repo@2:environment:test-deploy"
      production-infra  = "repo:owner@1/repo@2:environment:production-infra"
      production-deploy = "repo:owner@1/repo@2:environment:production-deploy"
    }
    error_message = "Each identity must trust only its own GitHub environment."
  }
}

run "state_storage_needs_entra_sign_in" {
  assert {
    condition = (
      !azurerm_storage_account.state.shared_access_key_enabled &&
      !azurerm_storage_account.state.allow_nested_items_to_be_public
    )
    error_message = "The state storage must refuse shared keys and public access."
  }
}

run "people_get_read_only_roles" {
  variables {
    cost_viewer_object_ids    = ["viewer"]
    troubleshooter_object_ids = ["helper"]
  }

  assert {
    condition = toset([
      for a in concat(
        values(azurerm_role_assignment.cost_viewer),
        values(azurerm_role_assignment.troubleshooter),
      ) : "${a.principal_id}: ${a.role_definition_name} on ${basename(a.scope)}"
      ]) == toset([
      "viewer: Cost Management Reader on 00000000-0000-0000-0000-000000000000",
      "helper: Reader on test-group",
      "helper: Reader on production-group",
    ])
    error_message = "People must get only these read-only roles."
  }
}

run "name_only_subject_is_refused" {
  command = plan

  variables {
    github_subject_prefix = "repo:owner/repo"
  }

  expect_failures = [var.github_subject_prefix]
}
