resource "azurerm_service_plan" "main" {
  name                = "asp-${local.base}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  os_type             = "Linux"
  sku_name            = var.app_service_sku
  tags                = local.tags
}

locals {
  # Builds "@Microsoft.KeyVault(SecretUri=...)". The versionless URI means the
  # app picks up rotated secrets on restart (or within 24h).
  kv_ref = {
    for name, secret in azurerm_key_vault_secret.secrets :
    name => "@Microsoft.KeyVault(SecretUri=${secret.versionless_id})"
  }
}

# User-assigned, so it exists and can be granted Key Vault access before the
# web app is created. A system-assigned identity only appears with the site,
# so the site would first start with unresolved Key Vault references, then
# restart once access arrived. A deploy landing during that restart is lost.
resource "azurerm_user_assigned_identity" "webapp" {
  name                = "id-${local.base}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  tags                = local.tags
}

resource "azurerm_linux_web_app" "main" {
  name                = "app-${local.base}-${local.suffix}"
  resource_group_name = azurerm_resource_group.main.name
  location            = azurerm_resource_group.main.location
  service_plan_id     = azurerm_service_plan.main.id
  https_only          = true

  # Deploys go through Entra ID (az CLI login), not publish profiles.
  ftp_publish_basic_authentication_enabled       = false
  webdeploy_publish_basic_authentication_enabled = false

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.webapp.id]
  }
  # Without this, App Service resolves Key Vault references with a
  # system-assigned identity, which this site doesn't have.
  key_vault_reference_identity_id = azurerm_user_assigned_identity.webapp.id

  site_config {
    always_on           = var.app_service_sku != "F1"
    ftps_state          = "Disabled"
    minimum_tls_version = "1.2"
    http2_enabled       = true
    # No app_command_line: the .NET image runs the DLL named by the
    # *.runtimeconfig.json in wwwroot. A fixed "dotnet VontaGenta.dll" makes the
    # site crash-loop between `terraform apply` and the first deploy, because
    # wwwroot is still empty.

    application_stack {
      dotnet_version = "10.0"
    }
  }

  # Double underscore maps to ':' in ASP.NET Core configuration, so these
  # override the same keys as appsettings.json.
  app_settings = {
    ASPNETCORE_ENVIRONMENT              = "Production"
    ASPNETCORE_FORWARDEDHEADERS_ENABLED = "true"

    ConnectionStrings__ApplicationDbContext = local.kv_ref["db-connection-string"]

    RegistrationEnabled = tostring(var.registration_enabled)
    Emails__FromEmail   = var.from_email

    AWS__SES_SMTP_ENDPOINT = var.ses_smtp_endpoint
    AWS__SES_SMTP_PORT     = var.ses_smtp_port
    AWS__SES_SMTP_USERNAME = local.kv_ref["ses-smtp-username"]
    AWS__SES_SMTP_PASSWORD = local.kv_ref["ses-smtp-password"]

    Hcaptcha__SiteKey = var.hcaptcha_site_key
    Hcaptcha__Secret  = local.kv_ref["hcaptcha-secret"]

    # wwwroot can be read-only after a package deploy; /home/LogFiles is
    # persistent and visible in Kudu / the Log stream.
    Serilog__WriteTo__0__Args__path = "/home/LogFiles/vontagenta/app-log-.txt"
  }

  # No logs block. Its http_logs (web server logs) are Windows-only, so it did
  # nothing here, and the provider writes it in a separate call after creating
  # the site, which restarted the new site. Container and Serilog logs don't
  # depend on it.

  tags = local.tags

  # The app settings already wait for the secrets, which wait for this. Kept
  # explicit so the site can't start before its Key Vault access works.
  depends_on = [time_sleep.kv_rbac]
}
