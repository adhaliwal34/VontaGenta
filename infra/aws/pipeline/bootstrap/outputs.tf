output "state_bucket" {
  value = aws_s3_bucket.state.id
}

output "app_secrets" {
  value = { for environment, secret in aws_secretsmanager_secret.app : environment => secret.name }
}

# These identify things but grant no access. The account ID goes in a GitHub
# secret only because GitHub then hides it in the public logs.
output "github_environment_settings" {
  description = "Settings to add to each GitHub environment."
  value = {
    for name in keys(local.github_roles) : "aws-${name}" => {
      secrets   = { AWS_ACCOUNT_ID = var.account_id }
      variables = { STATE_BUCKET = aws_s3_bucket.state.id }
    }
  }
}
