# Checks who can use each role, and what it can do. Uses a mock provider, so it
# doesn't sign in to AWS or create anything.

mock_provider "aws" {
  mock_resource "aws_s3_bucket" {
    defaults = {
      id  = "state"
      arn = "arn:aws:s3:::state"
    }
  }

  mock_resource "aws_iam_policy" {
    defaults = { arn = "arn:aws:iam::000000000000:policy/deployers" }
  }

  mock_resource "aws_secretsmanager_secret" {
    defaults = { arn = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:app" }
  }
}

# Each group of roles needs different ARNs, so the assertions can tell them apart

override_resource {
  target = aws_iam_role.workload["test-app"]
  values = { id = "app", arn = "arn:aws:iam::000000000000:role/app" }
}

override_resource {
  target = aws_iam_role.workload["test-migrations"]
  values = { id = "migrations", arn = "arn:aws:iam::000000000000:role/migrations" }
}

override_resource {
  target = aws_iam_role.execution["test-app"]
  values = { id = "app-execution", arn = "arn:aws:iam::000000000000:role/app-execution" }
}

override_resource {
  target = aws_iam_role.execution["test-migrations"]
  values = { id = "migrations-execution", arn = "arn:aws:iam::000000000000:role/migrations-execution" }
}

override_resource {
  target = aws_iam_role.load_balancer["test"]
  values = { id = "load-balancer", arn = "arn:aws:iam::000000000000:role/load-balancer" }
}

variables {
  account_id    = "000000000000"
  budget_emails = ["test@example.com"]
}

run "access" {
  assert {
    condition = alltrue([
      for role in concat(values(aws_iam_role.workload), values(aws_iam_role.execution)) :
      jsondecode(role.assume_role_policy).Statement == [{
        Effect    = "Allow"
        Principal = { Service = "ecs-tasks.amazonaws.com" }
        Action    = "sts:AssumeRole"
        Condition = {
          StringEquals = { "aws:SourceAccount" = "000000000000" }
          ArnLike      = { "aws:SourceArn" = "arn:aws:ecs:eu-west-2:000000000000:*" }
        }
      }]
    ])
    error_message = "Only containers in this account may use the containers' roles."
  }

  # The names that infra/aws/environment expects
  assert {
    condition = sort(concat(
      [for role in aws_iam_role.workload : role.name],
      [for role in aws_iam_role.execution : role.name],
      [for role in aws_iam_role.load_balancer : role.name],
      [for secret in aws_secretsmanager_secret.app : secret.name],
      )) == tolist([
      "vontagenta-test-app",
      "vontagenta-test-app",
      "vontagenta-test-app-execution",
      "vontagenta-test-load-balancer",
      "vontagenta-test-migrations",
      "vontagenta-test-migrations-execution",
    ])
    error_message = "The names must be the ones that the environment looks for."
  }

  # Every policy and what each statement is for, so a new one fails here
  assert {
    condition = sort(flatten([
      for policy in concat(
        values(aws_iam_role_policy.workload_database),
        values(aws_iam_role_policy.app_commands),
        values(aws_iam_role_policy.execution_logs),
        values(aws_iam_role_policy.app_secret),
        values(aws_iam_role_policy.master_password),
      ) : [for statement in jsondecode(policy.policy).Statement : "${policy.role}: ${statement.Sid}"]
      ])) == tolist([
      "app-execution: ReadTheAppsSettings",
      "app-execution: WriteLogs",
      "app: ConnectToAnAdministrator",
      "app: SignInToPostgreSQL",
      "migrations-execution: ReadTheFirstDatabasePassword",
      "migrations-execution: WriteLogs",
      "migrations: SignInToPostgreSQL",
    ])
    error_message = "What a role can do has changed. If that's intended, update this list."
  }

  # The same for the people who deploy
  assert {
    condition = {
      for policy in [aws_iam_policy.access["test"], aws_iam_policy.network["test"], aws_iam_policy.services["test"]] :
      policy.name => sort(jsondecode(policy.policy).Statement[*].Sid)
      } == {
      vontagenta-test-deployers-access = tolist([
        "GiveContainersTheirRoles",
        "GiveEcsTheLoadBalancerRole",
        "ListTheStates",
        "ReadTheBootstrapsState",
        "SetUpServicesInANewAccount",
        "SignInWithAwsLogin",
        "UseTheEnvironmentsState",
      ])
      vontagenta-test-deployers-network = tolist([
        "AddTagsWhenCreating",
        "ChangeRulesInItsOwnGroups",
        "ChangeWhatHasTheTags",
        "CreateNetworksWithTheTags",
        "CreatePartsWithTheTags",
        "SeeNetworks",
      ])
      vontagenta-test-deployers-services = tolist([
        "CreateContainerSettings",
        "FindTheAppsSecret",
        "LetRdsSaveItsFirstPassword",
        "ManageContainers",
        "ManageLogs",
        "ManagePostgreSQL",
        "RunTheMigrations",
        "SeeServices",
        "StopTheMigrations",
      ])
    }
    error_message = "What the deployers can do has changed. If that's intended, update this list."
  }

  assert {
    condition = alltrue(flatten([
      for policy in [aws_iam_policy.access["test"], aws_iam_policy.network["test"], aws_iam_policy.services["test"]] : [
        for action in flatten(jsondecode(policy.policy).Statement[*].Action) : (
          !contains(["*", "secretsmanager:GetSecretValue", "ecs:ExecuteCommand"], action) &&
          !endswith(action, ":*") &&
          (!startswith(action, "iam:") || contains(["iam:PassRole", "iam:CreateServiceLinkedRole"], action))
        )
      ]
    ]))
    error_message = "The deployers must not be able to read secrets, change roles or do everything in a service."
  }

  # The only roles that they can give to something
  assert {
    condition = toset(flatten([
      for statement in jsondecode(aws_iam_policy.access["test"].policy).Statement : statement.Resource if statement.Action == "iam:PassRole"
      ])) == toset([
      for role in ["app", "app-execution", "load-balancer", "migrations", "migrations-execution"] : "arn:aws:iam::000000000000:role/${role}"
    ])
    error_message = "The deployers must only be able to pass on the containers' roles and the load balancer's."
  }

  # They can read the bootstrap's state, but only change the environment's
  assert {
    condition = [
      for statement in jsondecode(aws_iam_policy.access["test"].policy).Statement : statement.Resource
      if contains(flatten([statement.Action]), "s3:PutObject")
    ] == ["arn:aws:s3:::state/test/*"]
    error_message = "The deployers must not be able to change the bootstrap's state."
  }

  # Signing in can't be limited
  assert {
    condition = alltrue(flatten([
      for policy in [aws_iam_policy.access["test"], aws_iam_policy.network["test"], aws_iam_policy.services["test"]] : [
        for statement in jsondecode(policy.policy).Statement :
        can(statement.Condition) || statement.Sid == "SignInWithAwsLogin" if contains(flatten([statement.Resource]), "*")
      ]
    ]))
    error_message = "A statement about every resource must have a condition."
  }

  # AWS's limit for each policy
  assert {
    condition = alltrue([
      for policy in [aws_iam_policy.access["test"], aws_iam_policy.network["test"], aws_iam_policy.services["test"]] :
      length(policy.policy) <= 6144
    ])
    error_message = "One of the deployers' policies is longer than AWS allows."
  }

  assert {
    condition = {
      for key, policy in aws_iam_role_policy.workload_database : key => jsondecode(policy.policy).Statement[0].Resource
      } == {
      test-app        = "arn:aws:rds-db:eu-west-2:000000000000:dbuser:*/vonta_genta_app_user"
      test-migrations = "arn:aws:rds-db:eu-west-2:000000000000:dbuser:*/vonta_genta_migrations"
    }
    error_message = "The app must not be able to sign in as the owner of the database."
  }

  assert {
    condition = alltrue([
      aws_s3_bucket_public_access_block.state.block_public_acls,
      aws_s3_bucket_public_access_block.state.block_public_policy,
      aws_s3_bucket_public_access_block.state.ignore_public_acls,
      aws_s3_bucket_public_access_block.state.restrict_public_buckets,
      aws_s3_bucket_versioning.state.versioning_configuration[0].status == "Enabled",
    ])
    error_message = "The state must be private and recoverable."
  }
}
