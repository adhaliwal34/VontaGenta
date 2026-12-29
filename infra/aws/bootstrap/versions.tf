terraform {
  required_version = ">= 1.16"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.70"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.6"
    }
  }

  # The first run uses local state, because the bucket for remote state doesn't
  # exist yet. See backend.tf.example.
}

provider "aws" {
  region = local.region

  # Refuses to run if you're signed in to a different account
  allowed_account_ids = [var.account_id]

  default_tags {
    tags = {
      app        = "VontaGenta"
      managed_by = "terraform-bootstrap"
    }
  }
}
