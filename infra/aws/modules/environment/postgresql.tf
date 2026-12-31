# RDS keeps a deleted server's backups under its name for a while, so a new
# server gets a different one.
resource "random_string" "suffix" {
  length  = 5
  upper   = false
  special = false
}

resource "aws_db_subnet_group" "postgresql" {
  name       = var.name
  subnet_ids = aws_subnet.postgresql[*].id
}

resource "aws_db_parameter_group" "postgresql" {
  name   = var.name
  family = "postgres18"

  # Refuses a connection that isn't encrypted. It's also the default.
  parameter {
    name  = "rds.force_ssl"
    value = "1"
  }
}

resource "aws_db_instance" "main" {
  identifier     = "${var.name}-${random_string.suffix.result}"
  engine         = "postgres"
  engine_version = "18"
  instance_class = "db.t4g.micro"

  storage_type      = "gp3"
  allocated_storage = 20 # The minimum
  storage_encrypted = true

  # Reachable only from the containers
  db_subnet_group_name   = aws_db_subnet_group.postgresql.name
  vpc_security_group_ids = [aws_security_group.postgresql.id]
  publicly_accessible    = false
  parameter_group_name   = aws_db_parameter_group.postgresql.name
  ca_cert_identifier     = "rds-ca-rsa2048-g1" # The images trust it

  # The containers sign in with IAM tokens. Unlike Azure, RDS can't be created
  # without a password, so AWS makes one and keeps it in Secrets Manager. The
  # first migrations run uses it to turn password sign-in off.
  iam_database_authentication_enabled = true
  username                            = "vonta_genta_migrations"
  manage_master_user_password         = true

  backup_retention_period = 7

  # Destroying the environment deletes everything, as in Azure
  skip_final_snapshot      = true
  delete_automated_backups = true
}
