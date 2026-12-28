variable "name" {
  description = "Used in every resource name, for example \"vontagenta-test\"."
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,26}[a-z0-9]$", var.name))
    error_message = "name must be 3-28 lowercase letters, digits or hyphens, and start with a letter. Container names have a limit of 32."
  }
}

variable "resource_group_name" {
  description = "Existing resource group to create everything in."
  type        = string
}

variable "location" {
  description = "Azure region."
  type        = string
}

variable "tenant_id" {
  description = "Entra tenant whose identities can sign in to PostgreSQL."
  type        = string
}

variable "app_identity" {
  description = "Managed identity that the web app runs as. It must be able to read the Key Vault's secrets."
  type = object({
    id           = string
    client_id    = string
    principal_id = string
  })
}

variable "migrations_identity" {
  description = "Managed identity that the migrations run as. It administers PostgreSQL, and the name is also its PostgreSQL user name."
  type = object({
    id           = string
    name         = string
    client_id    = string
    principal_id = string
  })
}

variable "registration_enabled" {
  description = "Whether visitors can register. If not, the app needs no Key Vault, and it can't send email."
  type        = bool
  default     = true
}

variable "key_vault_name" {
  description = "Key Vault that holds the email and hCaptcha settings. Only needed if registration is on."
  type        = string
  default     = null

  validation {
    condition     = var.key_vault_name == null || can(regex("^[a-zA-Z][a-zA-Z0-9-]{1,22}[a-zA-Z0-9]$", var.key_vault_name))
    error_message = "key_vault_name must be the name of a Key Vault, without .vault.azure.net."
  }

  validation {
    condition     = !var.registration_enabled || var.key_vault_name != null
    error_message = "registration_enabled needs key_vault_name."
  }
}

variable "ses_smtp_endpoint" {
  description = "AWS SES SMTP server. It must be in the region that the SMTP password was made for."
  type        = string
  default     = "email-smtp.us-east-1.amazonaws.com"
}

variable "log_daily_cap_gb" {
  description = "Log Analytics stops collecting for the day after this much data, which limits the cost."
  type        = number
  default     = 0.1

  validation {
    condition     = var.log_daily_cap_gb > 0
    error_message = "log_daily_cap_gb must be more than 0. In Azure, -1 means no cap."
  }
}

variable "tags" {
  description = "Tags for every resource."
  type        = map(string)
  default     = {}
}
