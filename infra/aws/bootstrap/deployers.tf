# A group for people who create, deploy to and destroy an environment, but aren't
# administrators. The README explains how to add someone.
#
# They can't read secrets, or change roles, users or this folder's resources. But
# they choose what runs in the containers, so they could reach the environment's
# database and secrets that way. Only add someone you'd trust with those.

locals {
  # The containers' roles in each environment, which the group can give to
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

resource "aws_iam_group" "deployers" {
  for_each = local.environments

  name = "${local.base[each.key]}-deployers"
}

# AWS limits the length of a policy, so there are three
resource "aws_iam_group_policy_attachment" "deployers" {
  for_each = merge([
    for environment in local.environments : {
      "${environment}-access"   = { environment = environment, policy = aws_iam_policy.access[environment].arn }
      "${environment}-network"  = { environment = environment, policy = aws_iam_policy.network[environment].arn }
      "${environment}-services" = { environment = environment, policy = aws_iam_policy.services[environment].arn }
    }
  ]...)

  group      = aws_iam_group.deployers[each.value.environment].name
  policy_arn = each.value.policy
}

resource "aws_iam_policy" "access" {
  for_each = local.environments

  name        = "${local.base[each.key]}-deployers-access"
  description = "Sign in, use the Terraform state and give containers their roles"

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        # Gives the AWS CLI a temporary sign-in from the one in the browser, so nobody
        # needs an access key. AWS also has this as SignInLocalDevelopmentAccess.
        Sid      = "SignInWithAwsLogin"
        Effect   = "Allow"
        Action   = ["signin:AuthorizeOAuth2Access", "signin:CreateOAuth2Token"]
        Resource = "*"
      },
      {
        Sid      = "UseTheEnvironmentsState"
        Effect   = "Allow"
        Action   = ["s3:GetObject", "s3:PutObject", "s3:DeleteObject"]
        Resource = "${aws_s3_bucket.state.arn}/${each.key}/*"
      },
      {
        # The scripts read the account ID and the bucket's name from it. It has no
        # secrets in it.
        Sid      = "ReadTheBootstrapsState"
        Effect   = "Allow"
        Action   = "s3:GetObject"
        Resource = "${aws_s3_bucket.state.arn}/bootstrap/terraform.tfstate"
      },
      {
        Sid      = "ListTheStates"
        Effect   = "Allow"
        Action   = "s3:ListBucket"
        Resource = aws_s3_bucket.state.arn
      },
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

resource "aws_iam_policy" "network" {
  for_each = local.environments

  name        = "${local.base[each.key]}-deployers-network"
  description = "Manage the network of the environment"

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

resource "aws_iam_policy" "services" {
  for_each = local.environments

  name        = "${local.base[each.key]}-deployers-services"
  description = "Manage the containers, database and logs of the environment"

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
        # The group can't read it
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
      {
        Sid       = "RunTheMigrations"
        Effect    = "Allow"
        Action    = "ecs:RunTask"
        Resource  = "${local.arn.ecs}:task-definition/${local.base[each.key]}-migrations:*"
        Condition = { ArnEquals = { "ecs:cluster" = "${local.arn.ecs}:cluster/${local.base[each.key]}" } }
      },
      {
        Sid      = "StopTheMigrations"
        Effect   = "Allow"
        Action   = "ecs:StopTask"
        Resource = "${local.arn.ecs}:task/${local.base[each.key]}/*"
      },
    ]
  })
}
