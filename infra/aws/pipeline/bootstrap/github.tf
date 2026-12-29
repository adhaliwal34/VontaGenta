# The roles that GitHub Actions uses. AWS trusts only jobs that use the matching
# GitHub environment, so its approval and branch rules decide who can sign in. No
# credential is stored in GitHub.

# An account can only have one for each address. The README says what to do if
# yours has it already.
resource "aws_iam_openid_connect_provider" "github" {
  url            = "https://token.actions.githubusercontent.com"
  client_id_list = ["sts.amazonaws.com"]
}

locals {
  # One role and one GitHub environment for each, named like "aws-test-infra"
  github_roles = merge([
    for environment in local.environments : {
      for activity in ["infra", "deploy"] :
      "${environment}-${activity}" => { environment = environment }
    }
  ]...)

  # The containers' roles in each environment, which the pipeline can give to
  # containers but not change
  container_role_arns = {
    for environment in local.environments : environment => flatten([
      for key, workload in local.workloads : [
        aws_iam_role.workload[key].arn, aws_iam_role.execution[key].arn
      ] if workload.environment == environment
    ])
  }

  in_region = { StringEquals = { "aws:RequestedRegion" = local.region } }

  has_tags = {
    for environment in local.environments : environment => {
      StringEquals = {
        "aws:ResourceTag/app"         = "VontaGenta"
        "aws:ResourceTag/environment" = environment
      }
    }
  }

  adds_tags = {
    for environment in local.environments : environment => {
      StringEquals = {
        "aws:RequestTag/app"         = "VontaGenta"
        "aws:RequestTag/environment" = environment
      }
    }
  }
}

resource "aws_iam_role" "github" {
  for_each = local.github_roles

  name        = "${var.name}-github-${each.key}"
  description = "GitHub Actions jobs that use the environment aws-${each.key}"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Principal = { Federated = aws_iam_openid_connect_provider.github.arn }
      Action    = "sts:AssumeRoleWithWebIdentity"
      Condition = {
        StringEquals = {
          "token.actions.githubusercontent.com:aud" = "sts.amazonaws.com"
          "token.actions.githubusercontent.com:sub" = "${var.github_subject_prefix}:environment:aws-${each.key}"
        }
      }
    }]
  })

  tags = { environment = each.value.environment }
}

# --- infra: creates and destroys the environment -----------------------------

resource "aws_iam_role_policy" "infra_state" {
  for_each = local.environments

  name = "state"
  role = aws_iam_role.github["${each.key}-infra"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid      = "UseItsOwnState"
        Effect   = "Allow"
        Action   = ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"]
        Resource = "${aws_s3_bucket.state.arn}/${each.key}/*"
      },
      {
        Sid       = "FindItsOwnState"
        Effect    = "Allow"
        Action    = "s3:ListBucket"
        Resource  = aws_s3_bucket.state.arn
        Condition = { StringLike = { "s3:prefix" = "${each.key}/*" } }
      },
    ]
  })
}

resource "aws_iam_role_policy" "infra_network" {
  for_each = local.environments

  name = "network"
  role = aws_iam_role.github["${each.key}-infra"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid       = "SeeNetworks"
        Effect    = "Allow"
        Action    = "ec2:Describe*"
        Resource  = "*"
        Condition = local.in_region
      },
      {
        Sid       = "CreateNetworksWithTheTags"
        Effect    = "Allow"
        Action    = "ec2:CreateVpc"
        Resource  = "${local.arn.ec2}:vpc/*"
        Condition = local.adds_tags[each.key]
      },
      {
        Sid    = "CreatePartsWithTheTags"
        Effect = "Allow"
        Action = [
          "ec2:CreateInternetGateway",
          "ec2:CreateRouteTable",
          "ec2:CreateSecurityGroup",
          "ec2:CreateSubnet",
        ]
        Resource  = [for type in ["internet-gateway", "route-table", "security-group", "subnet"] : "${local.arn.ec2}:${type}/*"]
        Condition = local.adds_tags[each.key]
      },
      {
        Sid      = "AddTagsWhenCreating"
        Effect   = "Allow"
        Action   = "ec2:CreateTags"
        Resource = "${local.arn.ec2}:*/*"
        Condition = {
          StringEquals = {
            "ec2:CreateAction" = [
              "AuthorizeSecurityGroupEgress",
              "AuthorizeSecurityGroupIngress",
              "CreateInternetGateway",
              "CreateRouteTable",
              "CreateSecurityGroup",
              "CreateSubnet",
              "CreateVpc",
            ]
          }
        }
      },
      {
        Sid    = "ChangeWhatHasTheTags"
        Effect = "Allow"
        Action = [
          "ec2:AssociateRouteTable",
          "ec2:AttachInternetGateway",
          "ec2:AuthorizeSecurityGroupEgress",
          "ec2:AuthorizeSecurityGroupIngress",
          "ec2:CreateRoute",
          "ec2:CreateRouteTable",
          "ec2:CreateSecurityGroup",
          "ec2:CreateSubnet",
          "ec2:DeleteInternetGateway",
          "ec2:DeleteRoute",
          "ec2:DeleteRouteTable",
          "ec2:DeleteSecurityGroup",
          "ec2:DeleteSubnet",
          "ec2:DeleteVpc",
          "ec2:DetachInternetGateway",
          "ec2:DisassociateRouteTable",
          "ec2:ModifySecurityGroupRules",
          "ec2:ModifySubnetAttribute",
          "ec2:ModifyVpcAttribute",
          "ec2:ReplaceRoute",
          "ec2:RevokeSecurityGroupEgress",
          "ec2:RevokeSecurityGroupIngress",
        ]
        Resource  = "${local.arn.ec2}:*/*"
        Condition = local.has_tags[each.key]
      },
      {
        # AWS also checks the rule itself, which may have no tags. These still need
        # the security group to have them.
        Sid    = "ChangeRulesInItsOwnGroups"
        Effect = "Allow"
        Action = [
          "ec2:AuthorizeSecurityGroupEgress",
          "ec2:AuthorizeSecurityGroupIngress",
          "ec2:ModifySecurityGroupRules",
          "ec2:RevokeSecurityGroupEgress",
          "ec2:RevokeSecurityGroupIngress",
        ]
        Resource = "${local.arn.ec2}:security-group-rule/*"
      },
    ]
  })
}

resource "aws_iam_role_policy" "infra_services" {
  for_each = local.environments

  name = "services"
  role = aws_iam_role.github["${each.key}-infra"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "SeeServices"
        Effect = "Allow"
        Action = [
          "ecs:Describe*",
          "ecs:List*",
          "elasticloadbalancing:Describe*",
          "kms:DescribeKey",
          "logs:DescribeLogGroups",
          "rds:Describe*",
          "rds:ListTagsForResource",
        ]
        Resource  = "*"
        Condition = local.in_region
      },
      {
        Sid    = "ManagePostgreSQL"
        Effect = "Allow"
        Action = [
          "rds:AddTagsToResource",
          "rds:CreateDBInstance",
          "rds:CreateDBParameterGroup",
          "rds:CreateDBSubnetGroup",
          "rds:DeleteDBInstance",
          "rds:DeleteDBParameterGroup",
          "rds:DeleteDBSubnetGroup",
          "rds:ModifyDBInstance",
          "rds:ModifyDBParameterGroup",
          "rds:ModifyDBSubnetGroup",
          "rds:RebootDBInstance",
          "rds:RemoveTagsFromResource",
          "rds:ResetDBParameterGroup",
        ]
        Resource = [
          "${local.arn.rds}:db:${local.base[each.key]}-*",
          "${local.arn.rds}:pg:${local.base[each.key]}",
          "${local.arn.rds}:subgrp:${local.base[each.key]}",
          "${local.arn.rds}:og:default:postgres-*", # AWS's own option group
        ]
      },
      {
        # It can't read it
        Sid      = "LetRdsSaveItsFirstPassword"
        Effect   = "Allow"
        Action   = ["secretsmanager:CreateSecret", "secretsmanager:TagResource"]
        Resource = "${local.arn.secretsmanager}:secret:rds!db-*"
      },
      {
        # Not its value
        Sid      = "FindTheAppsSecret"
        Effect   = "Allow"
        Action   = ["secretsmanager:DescribeSecret", "secretsmanager:GetResourcePolicy"]
        Resource = aws_secretsmanager_secret.app[each.key].arn
      },
      {
        Sid    = "ManageLogs"
        Effect = "Allow"
        Action = [
          "logs:CreateLogGroup",
          "logs:DeleteLogGroup",
          "logs:FilterLogEvents",
          "logs:ListTagsForResource",
          "logs:PutRetentionPolicy",
          "logs:TagResource",
          "logs:UntagResource",
        ]
        Resource = [
          "${local.arn.logs}:log-group:/${local.base[each.key]}/*",
        ]
      },
      {
        Sid    = "ManageContainers"
        Effect = "Allow"
        Action = [
          "ecs:CreateExpressGatewayService",
          "ecs:DeleteCluster",
          "ecs:DeleteExpressGatewayService",
          "ecs:TagResource",
          "ecs:UntagResource",
          "ecs:UpdateCluster",
          "ecs:UpdateClusterSettings",
          "ecs:UpdateExpressGatewayService",
        ]
        Resource = [
          "${local.arn.ecs}:cluster/${local.base[each.key]}",
          "${local.arn.ecs}:service/${local.base[each.key]}/*",
          "${local.arn.ecs}:task-definition/${local.base[each.key]}-*:*",
        ]
      },
      {
        # These don't all accept a resource. None of them starts anything.
        Sid    = "CreateContainerSettings"
        Effect = "Allow"
        Action = [
          "ecs:AssociateGatewayWithCluster",
          "ecs:CreateCluster",
          "ecs:CreateGateway",
          "ecs:DeregisterTaskDefinition",
          "ecs:RegisterTaskDefinition",
        ]
        Resource  = "*"
        Condition = local.in_region
      },
    ]
  })
}

resource "aws_iam_role_policy" "infra_roles" {
  for_each = local.environments

  name = "roles"
  role = aws_iam_role.github["${each.key}-infra"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid       = "GiveContainersTheirRoles"
        Effect    = "Allow"
        Action    = "iam:PassRole"
        Resource  = local.container_role_arns[each.key]
        Condition = { StringEquals = { "iam:PassedToService" = ["ecs-tasks.amazonaws.com", "ecs.amazonaws.com"] } }
      },
      {
        Sid       = "GiveEcsTheLoadBalancerRole"
        Effect    = "Allow"
        Action    = "iam:PassRole"
        Resource  = aws_iam_role.load_balancer[each.key].arn
        Condition = { StringEquals = { "iam:PassedToService" = "ecs.amazonaws.com" } }
      },
      {
        # Roles that AWS defines for its own services. An account gets each one the
        # first time it uses the service.
        Sid      = "SetUpServicesInANewAccount"
        Effect   = "Allow"
        Action   = "iam:CreateServiceLinkedRole"
        Resource = "arn:aws:iam::${var.account_id}:role/aws-service-role/*"
        Condition = {
          StringEquals = {
            "iam:AWSServiceName" = [
              "ecs.amazonaws.com",
              "ecs.application-autoscaling.amazonaws.com",
              "elasticloadbalancing.amazonaws.com",
              "rds.amazonaws.com",
            ]
          }
        }
      },
    ]
  })
}

# --- deploy: releases new images and runs the migrations ---------------------

resource "aws_iam_role_policy" "deploy" {
  for_each = local.environments

  name = "deploy"
  role = aws_iam_role.github["${each.key}-deploy"].id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid    = "UpdateTheApp"
        Effect = "Allow"
        Action = [
          "ecs:DescribeExpressGatewayService",
          "ecs:DescribeServiceDeployments",
          "ecs:ListServiceDeployments",
          "ecs:UpdateExpressGatewayService",
        ]
        Resource = [
          "${local.arn.ecs}:service/${local.base[each.key]}/${local.base[each.key]}-web",
          "${local.arn.ecs}:service-deployment/${local.base[each.key]}/${local.base[each.key]}-web/*",
        ]
      },
      {
        Sid       = "RunTheMigrations"
        Effect    = "Allow"
        Action    = "ecs:RunTask"
        Resource  = "${local.arn.ecs}:task-definition/${local.base[each.key]}-migrations:*"
        Condition = { ArnEquals = { "ecs:cluster" = "${local.arn.ecs}:cluster/${local.base[each.key]}" } }
      },
      {
        Sid      = "WaitForTheMigrations"
        Effect   = "Allow"
        Action   = ["ecs:DescribeTasks", "ecs:StopTask"]
        Resource = "${local.arn.ecs}:task/${local.base[each.key]}/*"
      },
      {
        # These don't all accept a resource
        Sid    = "ChooseImages"
        Effect = "Allow"
        Action = [
          "ec2:DescribeSecurityGroups",
          "ec2:DescribeSubnets",
          "ecs:AssociateGatewayWithCluster",
          "ecs:CreateGateway",
          "ecs:DeregisterTaskDefinition",
          "ecs:DescribeTaskDefinition",
          "ecs:RegisterTaskDefinition",
        ]
        Resource  = "*"
        Condition = local.in_region
      },
      {
        Sid       = "GiveContainersTheirRoles"
        Effect    = "Allow"
        Action    = "iam:PassRole"
        Resource  = local.container_role_arns[each.key]
        Condition = { StringEquals = { "iam:PassedToService" = ["ecs-tasks.amazonaws.com", "ecs.amazonaws.com"] } }
      },
    ]
  })
}
