variable "subscription_id" {
  description = "Azure subscription to deploy into."
  type        = string
}

variable "name" {
  description = "Short name used in every resource name. Lowercase letters and digits only."
  type        = string
  default     = "vontagenta"

  validation {
    condition     = can(regex("^[a-z0-9]{3,12}$", var.name))
    error_message = "name must be 3-12 lowercase letters or digits."
  }
}

variable "location" {
  description = "Azure region."
  type        = string
  default     = "uksouth"
}

variable "github_subject_prefix" {
  description = <<-EOT
    Start of the subject claim in the repo's GitHub Actions tokens. It includes the
    owner and repo IDs, so another repo that takes over the name isn't trusted.
    Shown as sub_claim_prefix by:
    gh api repos/OWNER/REPO/actions/oidc/customization/sub
  EOT
  type        = string
  default     = "repo:adhaliwal34@4498359/VontaGenta@1329340985"

  validation {
    condition     = can(regex("^repo:[^/@:*]+@[0-9]+/[^/@:*]+@[0-9]+$", var.github_subject_prefix))
    error_message = "github_subject_prefix must look like repo:OWNER@OWNER_ID/REPO@REPO_ID."
  }
}

variable "budget_amount" {
  description = "Monthly budget for the subscription, in its billing currency. Sends emails only: it doesn't stop spending."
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

# Roles for people. No workflow uses them.

variable "cost_viewer_object_ids" {
  description = "Entra object IDs of the users or groups that can see the subscription's costs."
  type        = set(string)
  default     = []
}

variable "troubleshooter_object_ids" {
  description = "Entra object IDs of the users or groups that can view the resources of both environments, but not change them."
  type        = set(string)
  default     = []
}
