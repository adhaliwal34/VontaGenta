variable "subscription_id" {
  description = "Azure subscription to create everything in."
  type        = string
}

variable "name" {
  description = "Short name used in every resource name."
  type        = string
  default     = "vontagenta"

  validation {
    condition     = can(regex("^[a-z][a-z0-9]{2,11}$", var.name))
    error_message = "name must be 3-12 lowercase letters or digits, and start with a letter."
  }
}

variable "environment" {
  description = "Second part of every resource name."
  type        = string
  default     = "review"

  validation {
    condition     = can(regex("^[a-z0-9]{2,8}$", var.environment))
    error_message = "environment must be 2-8 lowercase letters or digits."
  }

  # The resource groups would have the same names in a shared subscription
  validation {
    condition     = !contains(["test", "production"], var.environment)
    error_message = "environment can't be test or production, because the deployment pipeline uses those names."
  }
}

variable "location" {
  description = "Azure region."
  type        = string
  default     = "uksouth"
}

variable "tags" {
  description = "Extra tags for every resource."
  type        = map(string)
  default     = {}
}

# --- Registration ----------------------------------------------------------
# Everything below is only used if registration is on.

variable "registration_enabled" {
  description = "Whether visitors can register. This needs AWS SES and hCaptcha."
  type        = bool
  default     = false

  # Registration sends an email and checks hCaptcha, so it can't work without them
  validation {
    condition = !var.registration_enabled || alltrue([
      for value in [var.from_email, var.ses_smtp_username, var.ses_smtp_password, var.hcaptcha_site_key, var.hcaptcha_secret] :
      try(trimspace(value) != "", false)
    ])
    error_message = "registration_enabled = true needs from_email, ses_smtp_username, ses_smtp_password, hcaptcha_site_key and hcaptcha_secret. To destroy the environment without them, add -var registration_enabled=false."
  }
}

variable "ses_smtp_endpoint" {
  description = "AWS SES SMTP server. It must be in the region that the SMTP password was made for."
  type        = string
  default     = "email-smtp.us-east-1.amazonaws.com"
}

variable "from_email" {
  description = "Sender address, verified in AWS SES."
  type        = string
  default     = null
}

variable "hcaptcha_site_key" {
  description = "hCaptcha site key. It's public."
  type        = string
  default     = null
}

# Ephemeral, so Terraform never saves these in its state or a plan.

variable "ses_smtp_username" {
  description = "AWS SES SMTP username."
  type        = string
  default     = null
  sensitive   = true
  ephemeral   = true
}

variable "ses_smtp_password" {
  description = "AWS SES SMTP password."
  type        = string
  default     = null
  sensitive   = true
  ephemeral   = true
}

variable "hcaptcha_secret" {
  description = "hCaptcha secret key."
  type        = string
  default     = null
  sensitive   = true
  ephemeral   = true
}

variable "secrets_version" {
  description = "Increase this when you change any of the values above, or Terraform won't notice."
  type        = number
  default     = 1
}
