variable "environment" {
  description = "Environment to create: test or production."
  type        = string

  validation {
    condition     = contains(["test", "production"], var.environment)
    error_message = "environment must be test or production."
  }
}

variable "key_vault_name" {
  description = "The environment's Key Vault, which the bootstrap created. A GitHub variable has its name."
  type        = string
}

variable "name" {
  description = "Short name used in every resource name. Must match the bootstrap's."
  type        = string
  default     = "vontagenta"
}
