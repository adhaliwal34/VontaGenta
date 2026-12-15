resource "azurerm_key_vault" "main" {
  # Key Vault names are global and max 24 chars.
  name                = substr("kv-${var.name}${var.environment}-${local.suffix}", 0, 24)
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tenant_id           = data.azurerm_client_config.current.tenant_id
  sku_name            = "standard"

  rbac_authorization_enabled = true
  soft_delete_retention_days = 7
  # Off so review environments can be destroyed and recreated freely.
  # Turn on for production.
  purge_protection_enabled = false

  tags = local.tags
}

# Whoever runs Terraform can write secrets (and read them for init-db.sh).
resource "azurerm_role_assignment" "kv_deployer" {
  scope                = azurerm_key_vault.main.id
  role_definition_name = "Key Vault Secrets Officer"
  principal_id         = data.azurerm_client_config.current.object_id
}

# The web app's managed identity can read secrets for Key Vault references.
# Granted before the web app exists (see appservice.tf).
resource "azurerm_role_assignment" "kv_webapp" {
  scope                = azurerm_key_vault.main.id
  role_definition_name = "Key Vault Secrets User"
  principal_id         = azurerm_user_assigned_identity.webapp.principal_id
  principal_type       = "ServicePrincipal"
}

# RBAC assignments take a little while to take effect. The secrets and the
# web app both wait on this.
resource "time_sleep" "kv_rbac" {
  depends_on = [
    azurerm_role_assignment.kv_deployer,
    azurerm_role_assignment.kv_webapp,
  ]
  create_duration = "60s"
}

locals {
  pg_host = azurerm_postgresql_flexible_server.main.fqdn

  secrets = {
    "pg-admin-password" = random_password.pg_admin.result
    "db-owner-password" = random_password.db_owner.result
    "db-app-password"   = random_password.db_app.result
    "db-connection-string" = join(";", [
      "Host=${local.pg_host}",
      "Port=5432",
      "Database=${local.db_name}",
      "Username=${local.db_app_user}",
      "Password=${random_password.db_app.result}",
      "SSL Mode=Require",
    ])
    "ses-smtp-username" = var.ses_smtp_username
    "ses-smtp-password" = var.ses_smtp_password
    "hcaptcha-secret"   = var.hcaptcha_secret
  }
}

resource "azurerm_key_vault_secret" "secrets" {
  # Listed literally because for_each can't take keys from a map whose
  # values are sensitive.
  for_each = toset([
    "pg-admin-password",
    "db-owner-password",
    "db-app-password",
    "db-connection-string",
    "ses-smtp-username",
    "ses-smtp-password",
    "hcaptcha-secret",
  ])

  name         = each.key
  value        = local.secrets[each.key]
  key_vault_id = azurerm_key_vault.main.id

  depends_on = [time_sleep.kv_rbac]
}
