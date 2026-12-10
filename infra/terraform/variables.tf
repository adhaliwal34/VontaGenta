variable "subscription_id" {
  description = "Azure subscription to deploy into."
  type        = string
}

variable "name" {
  description = "Short name used as a prefix for every resource. Lowercase letters and digits only."
  type        = string
  default     = "vontagenta"

  validation {
    condition     = can(regex("^[a-z0-9]{3,12}$", var.name))
    error_message = "name must be 3-12 lowercase letters or digits."
  }
}

variable "environment" {
  description = "Environment label, e.g. dev, review, prod."
  type        = string
  default     = "dev"

  validation {
    condition     = can(regex("^[a-z0-9]{2,8}$", var.environment))
    error_message = "environment must be 2-8 lowercase letters or digits."
  }
}

variable "location" {
  description = "Azure region."
  type        = string
  default     = "canadacentral"
}

variable "tags" {
  description = "Extra tags added to every resource."
  type        = map(string)
  default     = {}
}

# --- App Service -----------------------------------------------------------

variable "app_service_sku" {
  description = "App Service plan SKU. B1 is the cheapest tier with Always On."
  type        = string
  default     = "B1"
}

variable "registration_enabled" {
  description = "Value of the RegistrationEnabled app setting. When true, the SES secrets and both hCaptcha keys are required."
  type        = bool
  default     = false

  # Registration sends a confirmation email and checks hCaptcha, so it can't
  # work on the placeholder values.
  validation {
    condition = !var.registration_enabled || alltrue([
      for s in [var.ses_smtp_username, var.ses_smtp_password, var.hcaptcha_secret, var.hcaptcha_site_key] :
      trimspace(s) != "" && s != "not-configured"
    ])
    error_message = "registration_enabled = true needs ses_smtp_username, ses_smtp_password, hcaptcha_site_key and hcaptcha_secret. Set them, or leave registration off and use infra/scripts/create-user.sh."
  }
}

variable "hcaptcha_site_key" {
  description = "Hcaptcha:SiteKey app setting. Public, so it isn't stored in Key Vault."
  type        = string
  default     = "not-configured"
}

variable "from_email" {
  description = "Emails:FromEmail app setting."
  type        = string
  default     = "no-reply@example.com"
}

variable "ses_smtp_endpoint" {
  description = "AWS:SES_SMTP_ENDPOINT app setting."
  type        = string
  default     = "email-smtp.us-east-1.amazonaws.com"
}

variable "ses_smtp_port" {
  description = "AWS:SES_SMTP_PORT app setting."
  type        = string
  default     = "587"
}

# --- Secrets supplied by the deployer (stored in Key Vault) ----------------
# Leave at the placeholder when registration_enabled is false.

variable "ses_smtp_username" {
  description = "AWS SES SMTP username."
  type        = string
  sensitive   = true
  default     = "not-configured"
}

variable "ses_smtp_password" {
  description = "AWS SES SMTP password."
  type        = string
  sensitive   = true
  default     = "not-configured"
}

variable "hcaptcha_secret" {
  description = "hCaptcha secret key."
  type        = string
  sensitive   = true
  default     = "not-configured"
}

# --- PostgreSQL ------------------------------------------------------------

variable "postgres_version" {
  description = "PostgreSQL major version."
  type        = string
  default     = "16"
}

variable "postgres_sku" {
  description = "Flexible Server SKU. B_Standard_B1ms is the cheapest burstable tier."
  type        = string
  default     = "B_Standard_B1ms"
}

variable "postgres_storage_mb" {
  description = "Storage size in MB."
  type        = number
  default     = 32768
}

variable "postgres_admin_login" {
  description = "Server admin login, used only to bootstrap roles and schema."
  type        = string
  default     = "vontaadmin"
}

variable "allowed_client_ips" {
  description = "Public IPs (e.g. your workstation) allowed to reach PostgreSQL, used by init-db.sh."
  type        = list(string)
  default     = []
}
