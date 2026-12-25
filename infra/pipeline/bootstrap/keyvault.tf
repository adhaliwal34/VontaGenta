# Holds the email and hCaptcha secrets only. PostgreSQL uses Entra ID sign-in,
# so there are no database passwords. Kept out of the environment's resource
# group, because Contributor there could change who can read the secrets.
resource "azurerm_key_vault" "environment" {
  for_each = local.environments

  # Max 24 characters.
  name                = "kv-${var.name}${each.value.short}${local.suffix}"
  resource_group_name = azurerm_resource_group.pipeline.name
  location            = azurerm_resource_group.pipeline.location
  tenant_id           = data.azurerm_client_config.current.tenant_id
  sku_name            = "standard"

  rbac_authorization_enabled = true
  soft_delete_retention_days = 7
  purge_protection_enabled   = true

  tags = merge(local.tags, { environment = each.key })
}

resource "azurerm_role_assignment" "app_secrets" {
  for_each = local.environments

  scope                = azurerm_key_vault.environment[each.key].id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.workload["${each.key}-app"].principal_id
  principal_type       = "ServicePrincipal"
}

# Whoever runs this folder sets the secrets, with set-secrets.sh. Terraform
# doesn't manage them, so their values never reach the state.
resource "azurerm_role_assignment" "secrets_officer" {
  for_each = local.environments

  scope                = azurerm_key_vault.environment[each.key].id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = data.azurerm_client_config.current.object_id
}
