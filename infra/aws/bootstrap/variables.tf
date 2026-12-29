variable "account_id" {
  description = "AWS account to deploy into. Best one that's used for nothing else."
  type        = string

  validation {
    condition     = can(regex("^[0-9]{12}$", var.account_id))
    error_message = "account_id must be 12 digits."
  }
}

variable "name" {
  description = "Short name used in every resource name. Lowercase letters and digits only."
  type        = string
  default     = "vontagenta"

  validation {
    condition     = can(regex("^[a-z][a-z0-9]{2,11}$", var.name))
    error_message = "name must be 3-12 lowercase letters or digits, and start with a letter."
  }
}

variable "budget_amount" {
  description = "Monthly budget for the account, in US dollars. Sends emails only: it doesn't stop spending."
  type        = number
  default     = 10
}

variable "budget_emails" {
  description = "Email addresses that get the budget alerts."
  type        = list(string)

  validation {
    condition     = length(var.budget_emails) > 0
    error_message = "budget_emails needs at least one address."
  }
}
