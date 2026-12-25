output "state_storage_account" {
  value = azurerm_storage_account.state.name
}

output "key_vaults" {
  value = { for environment, vault in azurerm_key_vault.environment : environment => vault.name }
}

# These identify things but grant no access, so they are GitHub variables, not
# secrets.
output "github_environment_variables" {
  description = "Variables to add to each GitHub environment."
  value = {
    for name, identity in local.github_identities : name => {
      AZURE_CLIENT_ID       = azurerm_user_assigned_identity.github[name].client_id
      AZURE_TENANT_ID       = data.azurerm_client_config.current.tenant_id
      AZURE_SUBSCRIPTION_ID = var.subscription_id
      STATE_STORAGE_ACCOUNT = azurerm_storage_account.state.name
      KEY_VAULT_NAME        = azurerm_key_vault.environment[identity.environment].name
    }
  }
}
