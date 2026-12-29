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

  # The workflow adds the bucket, and a key that starts with the environment's
  # name. The infra role can only use that part of the bucket.
  backend "s3" {
    region       = "eu-west-2"
    encrypt      = true
    use_lockfile = true
  }
}

# The workflow sets the sign-in details in AWS_* environment variables.
provider "aws" {
  # The app's images only have the database certificates for this region
  region = "eu-west-2"

  # The infra role can only change network resources with the first two tags
  default_tags {
    tags = {
      app         = "VontaGenta"
      environment = var.environment
      managed_by  = "terraform-pipeline"
    }
  }
}
