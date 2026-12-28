# Holds the email and hCaptcha settings, so it only exists if registration is
# on. There are no database passwords to keep.

locals {
  # The names that the module expects
  secrets = {
    from-email        = var.from_email
    ses-smtp-username = var.ses_smtp_username
    ses-smtp-password = var.ses_smtp_password
    hcaptcha-site-key = var.hcaptcha_site_key
    hcaptcha-secret   = var.hcaptcha_secret
  }

  # Listed literally, because for_each can't use a map with ephemeral values
  secret_names = var.registration_enabled ? toset([
    "from-email",
    "ses-smtp-username",
    "ses-smtp-password",
    "hcaptcha-site-key",
    "hcaptcha-secret",
  ]) : toset([])
}

# Key Vault names are global and have a limit of 24 characters.
resource "random_string" "key_vault_suffix" {
  count = var.registration_enabled ? 1 : 0

  length  = 5
  upper   = false
  special = false
}

resource "azurerm_key_vault" "main" {
  count = var.registration_enabled ? 1 : 0

  name                = "kv-${var.name}-${random_string.key_vault_suffix[0].result}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tenant_id           = data.azurerm_client_config.current.tenant_id
  sku_name            = "standard"

  rbac_authorization_enabled = true
  soft_delete_retention_days = 7
  purge_protection_enabled   = false # So that destroy removes it completely

  tags = local.tags
}

# Whoever runs Terraform saves the secrets.
resource "azurerm_role_assignment" "secrets_officer" {
  count = var.registration_enabled ? 1 : 0

  scope                = azurerm_key_vault.main[0].id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = data.azurerm_client_config.current.object_id
}

resource "azurerm_role_assignment" "app_secrets" {
  count = var.registration_enabled ? 1 : 0

  scope                = azurerm_key_vault.main[0].id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.app.principal_id
  principal_type       = "ServicePrincipal"
}

# Role assignments take a little while to work.
resource "time_sleep" "role_assignments" {
  count = var.registration_enabled ? 1 : 0

  create_duration = "60s"

  depends_on = [
    azurerm_role_assignment.secrets_officer,
    azurerm_role_assignment.app_secrets,
  ]
}

# Terraform sends write-only values to Azure without saving them in its state.
# It can't tell when one changes, so secrets_version does.
resource "azurerm_key_vault_secret" "app" {
  for_each = local.secret_names

  name             = each.key
  key_vault_id     = azurerm_key_vault.main[0].id
  value_wo         = local.secrets[each.key]
  value_wo_version = var.secrets_version

  depends_on = [time_sleep.role_assignments]
}
