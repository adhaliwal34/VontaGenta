# Holds the email and hCaptcha settings, as JSON. It's one secret for each
# environment, because AWS charges for each and a container reads them all.
# PostgreSQL uses IAM sign-in, so there's no database password in it.
#
# Whoever runs this folder sets the values, with set-secrets.sh. Terraform doesn't
# manage them, so they never reach the state.
resource "aws_secretsmanager_secret" "app" {
  for_each = local.environments

  name                    = "${local.base[each.key]}-app"
  description             = "Email and hCaptcha settings for VontaGenta ${each.key}"
  recovery_window_in_days = 7

  tags = { environment = each.key }
}
