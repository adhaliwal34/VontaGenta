variable "name" {
  description = "Used in every resource name, for example \"vontagenta-test\"."
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,26}[a-z0-9]$", var.name))
    error_message = "name must be 3-28 lowercase letters, digits or hyphens, and start with a letter."
  }
}

variable "app_role_arn" {
  description = "IAM role that the web app runs as. It must be able to sign in to PostgreSQL as the app's role only."
  type        = string
}

variable "app_execution_role_arn" {
  description = "IAM role that ECS uses to start the web app. It must be able to read the app's secret and write its logs."
  type        = string
}

variable "migrations_role_arn" {
  description = "IAM role that the migrations run as. It must be able to sign in to PostgreSQL as the master user."
  type        = string
}

variable "migrations_execution_role_arn" {
  description = "IAM role that ECS uses to start the migrations. It must be able to read the master user's password, which works once, and write their logs."
  type        = string
}

variable "infrastructure_role_arn" {
  description = "IAM role that ECS uses to manage the web app's load balancer, certificate and scaling."
  type        = string
}

variable "app_secret_arn" {
  description = "Secrets Manager secret that holds the email and hCaptcha settings, as JSON. The app can't start if one of them is missing."
  type        = string
}

variable "ses_smtp_endpoint" {
  description = "AWS SES SMTP server. It must be in the region that the SMTP password was made for."
  type        = string
  default     = "email-smtp.us-east-1.amazonaws.com"
}
