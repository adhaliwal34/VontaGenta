data "aws_region" "current" {}

data "aws_availability_zones" "available" {
  state = "available"

  filter {
    name   = "opt-in-status"
    values = ["opt-in-not-required"]
  }
}

locals {
  # A load balancer and an RDS subnet group each need two zones. Azure needs
  # only one subnet for each.
  zones = slice(data.aws_availability_zones.available.names, 0, 2)
}

resource "aws_vpc" "main" {
  cidr_block           = "10.0.0.0/16"
  enable_dns_hostnames = true

  tags = { Name = var.name }
}

# For the load balancer and the containers. The containers have public addresses,
# because they need the internet to fetch their images and a NAT gateway would
# cost more than the rest of the environment. Their security groups let nothing
# in from the internet.
resource "aws_subnet" "containers" {
  count = 2

  vpc_id            = aws_vpc.main.id
  cidr_block        = cidrsubnet("10.0.0.0/23", 1, count.index)
  availability_zone = local.zones[count.index]

  tags = { Name = "${var.name}-containers-${count.index + 1}" }
}

# No route to the internet in either direction. PostgreSQL's backups don't need one.
resource "aws_subnet" "postgresql" {
  count = 2

  vpc_id            = aws_vpc.main.id
  cidr_block        = cidrsubnet("10.0.2.0/27", 1, count.index)
  availability_zone = local.zones[count.index]

  tags = { Name = "${var.name}-postgresql-${count.index + 1}" }
}

resource "aws_internet_gateway" "main" {
  vpc_id = aws_vpc.main.id

  tags = { Name = var.name }
}

resource "aws_route_table" "containers" {
  vpc_id = aws_vpc.main.id

  tags = { Name = "${var.name}-containers" }
}

resource "aws_route" "internet" {
  route_table_id         = aws_route_table.containers.id
  destination_cidr_block = "0.0.0.0/0"
  gateway_id             = aws_internet_gateway.main.id
}

resource "aws_route_table_association" "containers" {
  count = 2

  subnet_id      = aws_subnet.containers[count.index].id
  route_table_id = aws_route_table.containers.id
}

# --- Network rules -----------------------------------------------------------
# A security group refuses whatever isn't listed, in both directions. Terraform
# removes the rule that AWS adds to let everything out.

resource "aws_security_group" "web" {
  name        = "${var.name}-web"
  description = "The web app"
  vpc_id      = aws_vpc.main.id

  tags = { Name = "${var.name}-web" }
}

resource "aws_security_group" "migrations" {
  name        = "${var.name}-migrations"
  description = "The migrations"
  vpc_id      = aws_vpc.main.id

  tags = { Name = "${var.name}-migrations" }
}

resource "aws_security_group" "postgresql" {
  name        = "${var.name}-postgresql"
  description = "PostgreSQL"
  vpc_id      = aws_vpc.main.id

  tags = { Name = "${var.name}-postgresql" }
}

# From the load balancer, whose own group ECS creates, so this names its subnets
resource "aws_vpc_security_group_ingress_rule" "web_from_load_balancer" {
  count = 2

  security_group_id = aws_security_group.web.id
  description       = "From the load balancer"
  cidr_ipv4         = aws_subnet.containers[count.index].cidr_block
  ip_protocol       = "tcp"
  from_port         = 8080
  to_port           = 8080
}

# The image registry, AWS and hCaptcha, which have no fixed addresses
resource "aws_vpc_security_group_egress_rule" "https" {
  for_each = {
    web        = aws_security_group.web.id
    migrations = aws_security_group.migrations.id
  }

  security_group_id = each.value
  description       = "HTTPS"
  cidr_ipv4         = "0.0.0.0/0"
  ip_protocol       = "tcp"
  from_port         = 443
  to_port           = 443
}

resource "aws_vpc_security_group_egress_rule" "web_to_smtp" {
  security_group_id = aws_security_group.web.id
  description       = "Email, through AWS SES"
  cidr_ipv4         = "0.0.0.0/0"
  ip_protocol       = "tcp"
  from_port         = 587
  to_port           = 587
}

resource "aws_vpc_security_group_egress_rule" "to_postgresql" {
  for_each = {
    web        = aws_security_group.web.id
    migrations = aws_security_group.migrations.id
  }

  security_group_id            = each.value
  description                  = "PostgreSQL"
  referenced_security_group_id = aws_security_group.postgresql.id
  ip_protocol                  = "tcp"
  from_port                    = 5432
  to_port                      = 5432
}

resource "aws_vpc_security_group_ingress_rule" "postgresql" {
  for_each = {
    web        = aws_security_group.web.id
    migrations = aws_security_group.migrations.id
  }

  security_group_id            = aws_security_group.postgresql.id
  description                  = "From the ${each.key} container"
  referenced_security_group_id = each.value
  ip_protocol                  = "tcp"
  from_port                    = 5432
  to_port                      = 5432
}
