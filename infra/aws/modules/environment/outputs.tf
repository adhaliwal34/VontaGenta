output "app_url" {
  value = "https://${trimprefix(one(aws_ecs_express_gateway_service.web.ingress_paths).endpoint, "https://")}"
}

output "postgresql_host" {
  value = aws_db_instance.main.address
}
