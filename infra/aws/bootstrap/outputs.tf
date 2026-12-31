# So that the scripts can check that you're signed in to the right account
output "account_id" {
  value = var.account_id
}

output "state_bucket" {
  value = aws_s3_bucket.state.id
}

output "app_secrets" {
  value = { for environment, secret in aws_secretsmanager_secret.app : environment => secret.name }
}
