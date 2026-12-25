data "azurerm_subscription" "current" {}

resource "azurerm_role_assignment" "cost_viewer" {
  for_each = var.cost_viewer_object_ids

  scope                = data.azurerm_subscription.current.id
  role_definition_name = "Cost Management Reader"
  principal_id         = each.value
}

locals {
  troubleshooters = {
    for pair in setproduct(keys(local.environments), var.troubleshooter_object_ids) :
    "${pair[0]}-${pair[1]}" => { environment = pair[0], object_id = pair[1] }
  }
}

resource "azurerm_role_assignment" "troubleshooter" {
  for_each = local.troubleshooters

  scope                = azurerm_resource_group.environment[each.value.environment].id
  role_definition_name = "Reader"
  principal_id         = each.value.object_id
}

# Fixes the budget's start date at the first run. Changing it replaces the budget.
resource "time_static" "budget_start" {}

# Covers the whole subscription, because Container Apps puts some of its
# resources in a group of its own.
resource "azurerm_consumption_budget_subscription" "monthly" {
  name            = "budget-${var.name}"
  subscription_id = data.azurerm_subscription.current.id
  amount          = var.budget_amount
  time_grain      = "Monthly"

  time_period {
    start_date = formatdate("YYYY-MM-01'T'00:00:00Z", time_static.budget_start.rfc3339)
  }

  dynamic "notification" {
    for_each = [50, 100]

    content {
      operator       = "GreaterThanOrEqualTo"
      threshold      = notification.value
      threshold_type = "Actual"
      contact_emails = var.budget_emails
    }
  }

  notification {
    operator       = "GreaterThan"
    threshold      = 100
    threshold_type = "Forecasted"
    contact_emails = var.budget_emails
  }
}
