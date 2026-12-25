# --- GitHub Actions ----------------------------------------------------------

locals {
  # One identity and one GitHub environment for each, named like "test-infra".
  github_identities = merge([
    for environment in keys(local.environments) : {
      for activity in ["infra", "deploy"] :
      "${environment}-${activity}" => { environment = environment }
    }
  ]...)
}

resource "azurerm_user_assigned_identity" "github" {
  for_each = local.github_identities

  name                = "id-${var.name}-github-${each.key}"
  resource_group_name = azurerm_resource_group.pipeline.name
  location            = azurerm_resource_group.pipeline.location
  tags                = merge(local.tags, { environment = each.value.environment })
}

# Trusts tokens only from jobs that use the matching GitHub environment, so the
# environment's approval and branch rules decide who can sign in. No credential
# is stored in GitHub.
resource "azurerm_federated_identity_credential" "github" {
  for_each = local.github_identities

  name                      = "github-${each.key}"
  user_assigned_identity_id = azurerm_user_assigned_identity.github[each.key].id
  issuer                    = "https://token.actions.githubusercontent.com"
  audience                  = ["api://AzureADTokenExchange"]
  subject                   = "${var.github_subject_prefix}:environment:${each.key}"
}

# Creates and destroys the environment. Contributor can't grant roles.
resource "azurerm_role_assignment" "infra_contributor" {
  for_each = local.environments

  scope                = azurerm_resource_group.environment[each.key].id
  role_definition_name = "Contributor"
  principal_id         = azurerm_user_assigned_identity.github["${each.key}-infra"].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "infra_state" {
  for_each = local.environments

  scope                = azurerm_storage_container.environment[each.key].id
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_user_assigned_identity.github["${each.key}-infra"].principal_id
  principal_type       = "ServicePrincipal"
}

# Releases new images and starts the migrations job.
resource "azurerm_role_assignment" "deploy_apps" {
  for_each = local.environments

  scope                = azurerm_resource_group.environment[each.key].id
  role_definition_name = "Container Apps Contributor"
  principal_id         = azurerm_user_assigned_identity.github["${each.key}-deploy"].principal_id
  principal_type       = "ServicePrincipal"
}

resource "azurerm_role_assignment" "deploy_jobs" {
  for_each = local.environments

  scope                = azurerm_resource_group.environment[each.key].id
  role_definition_name = "Container Apps Jobs Contributor"
  principal_id         = azurerm_user_assigned_identity.github["${each.key}-deploy"].principal_id
  principal_type       = "ServicePrincipal"
}

# --- Containers --------------------------------------------------------------

locals {
  # The web app and the migrations job connect to PostgreSQL as different
  # identities, so the app never has the rights of the schema owner.
  workload_identities = merge([
    for environment in keys(local.environments) : {
      for workload in ["app", "migrations"] :
      "${environment}-${workload}" => { environment = environment }
    }
  ]...)
}

# Created here, not with the environment, so they and their roles outlive it.
resource "azurerm_user_assigned_identity" "workload" {
  for_each = local.workload_identities

  name                = "id-${var.name}-${each.key}"
  resource_group_name = azurerm_resource_group.pipeline.name
  location            = azurerm_resource_group.pipeline.location
  tags                = merge(local.tags, { environment = each.value.environment })
}

# Lets the infra identity attach these identities to the containers it creates.
resource "azurerm_role_assignment" "infra_assign_identity" {
  for_each = local.workload_identities

  scope                = azurerm_user_assigned_identity.workload[each.key].id
  role_definition_name = "Managed Identity Operator"
  principal_id         = azurerm_user_assigned_identity.github["${each.value.environment}-infra"].principal_id
  principal_type       = "ServicePrincipal"
}
