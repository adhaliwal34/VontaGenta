variable "name" {
  description = "Used in every resource name, for example \"vontagenta-test\"."
  type        = string

  validation {
    condition     = can(regex("^[a-z][a-z0-9-]{1,38}[a-z0-9]$", var.name))
    error_message = "name must be 3-40 lowercase letters, digits or hyphens, and start with a letter."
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

variable "postgresql_administrator" {
  description = "Managed identity that administers PostgreSQL. The name is also its PostgreSQL user name."
  type = object({
    name         = string
    principal_id = string
  })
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
