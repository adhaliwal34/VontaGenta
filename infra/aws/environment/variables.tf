variable "environment" {
  description = "Environment to create. The bootstrap must have the same one."
  type        = string

  validation {
    condition     = contains(["test"], var.environment)
    error_message = "environment must be test. There's no production environment on AWS."
  }
}

variable "name" {
  description = "Short name used in every resource name. Must match the bootstrap's."
  type        = string
  default     = "vontagenta"
}
