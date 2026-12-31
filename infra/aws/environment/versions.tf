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

  # scripts/test-environment.sh adds the bucket, and a key that starts with the
  # environment's name
  backend "s3" {
    region       = "eu-west-2"
    encrypt      = true
    use_lockfile = true
  }
}

# Signs in the same way as the AWS CLI does
provider "aws" {
  # The app's images only have the database certificates for this region
  region = "eu-west-2"

  # The script finds what's left after a destroy by the first two tags
  default_tags {
    tags = {
      app         = "VontaGenta"
      environment = var.environment
      managed_by  = "terraform-environment"
    }
  }
}
