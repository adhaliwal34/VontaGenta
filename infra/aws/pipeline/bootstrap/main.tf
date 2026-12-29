# Run once by an administrator of the account. Creates what the pipeline needs
# before it can run, and what it must not be able to change: the state storage,
# its own roles, the containers' roles, and the app's secret.

locals {
  # The app's images only have the database certificates for this region
  region = "eu-west-2"

  # Test only. Production would be better in an AWS account of its own.
  environments = toset(["test"])

  # AWS has no resource groups like Azure's, so access is limited by these names
  # and, for the network, by the "app" and "environment" tags.
  base = { for environment in local.environments : environment => "${var.name}-${environment}" }

  # The start of the ARNs in each service
  arn = {
    for service in ["ec2", "ecs", "logs", "rds", "rds-db", "secretsmanager"] :
    service => "arn:aws:${service}:${local.region}:${var.account_id}"
  }
}

# Covers the whole account. The first two budgets in an account are free.
resource "aws_budgets_budget" "monthly" {
  name         = "${var.name}-monthly"
  budget_type  = "COST"
  limit_amount = tostring(var.budget_amount)
  limit_unit   = "USD"
  time_unit    = "MONTHLY"

  dynamic "notification" {
    for_each = [["ACTUAL", 50], ["ACTUAL", 100], ["FORECASTED", 100]]

    content {
      notification_type          = notification.value[0]
      threshold                  = notification.value[1]
      threshold_type             = "PERCENTAGE"
      comparison_operator        = "GREATER_THAN"
      subscriber_email_addresses = var.budget_emails
    }
  }
}
