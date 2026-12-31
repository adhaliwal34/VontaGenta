# Where the web app and the migrations in app.tf run. It costs nothing itself.
resource "aws_ecs_cluster" "main" {
  name = var.name

  setting {
    name  = "containerInsights"
    value = "disabled" # Its metrics are charged for
  }
}

resource "aws_cloudwatch_log_group" "web" {
  name              = "/${var.name}/web"
  retention_in_days = 30
}

resource "aws_cloudwatch_log_group" "migrations" {
  name              = "/${var.name}/migrations"
  retention_in_days = 30
}
