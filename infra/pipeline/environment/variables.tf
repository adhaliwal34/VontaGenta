variable "environment" {
  description = "Environment to create: test or production."
  type        = string

  validation {
    condition     = contains(["test", "production"], var.environment)
    error_message = "environment must be test or production."
  }
}

variable "name" {
  description = "Short name used in every resource name. Must match the bootstrap's."
  type        = string
  default     = "vontagenta"
}
