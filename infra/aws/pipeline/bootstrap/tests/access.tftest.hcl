# Checks who can use each role, and what it can do. Uses a mock provider, so it
# doesn't sign in to AWS or create anything.

mock_provider "aws" {
  mock_resource "aws_s3_bucket" {
    defaults = {
      id  = "state"
      arn = "arn:aws:s3:::state"
    }
  }

  mock_resource "aws_secretsmanager_secret" {
    defaults = { arn = "arn:aws:secretsmanager:eu-west-2:000000000000:secret:app" }
  }

  mock_resource "aws_iam_openid_connect_provider" {
    defaults = { arn = "arn:aws:iam::000000000000:oidc-provider/token.actions.githubusercontent.com" }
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

override_resource {
  target = aws_iam_role.github["test-infra"]
  values = { id = "github-infra", arn = "arn:aws:iam::000000000000:role/github-infra" }
}

override_resource {
  target = aws_iam_role.github["test-deploy"]
  values = { id = "github-deploy", arn = "arn:aws:iam::000000000000:role/github-deploy" }
}

variables {
  account_id    = "000000000000"
  budget_emails = ["test@example.com"]
}

run "access" {
  assert {
    condition = {
      for key, role in aws_iam_role.github : key => jsondecode(role.assume_role_policy).Statement[0].Condition
      } == {
      for activity in ["infra", "deploy"] : "test-${activity}" => {
        StringEquals = {
          "token.actions.githubusercontent.com:aud" = "sts.amazonaws.com"
          "token.actions.githubusercontent.com:sub" = "repo:adhaliwal34@4498359/VontaGenta@1329340985:environment:aws-test-${activity}"
        }
      }
    }
    error_message = "Each GitHub role must trust only this repo's jobs in its own GitHub environment."
  }

  # The names that infra/aws/pipeline/environment expects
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
        values(aws_iam_role_policy.infra_state),
        values(aws_iam_role_policy.infra_network),
        values(aws_iam_role_policy.infra_services),
        values(aws_iam_role_policy.infra_roles),
        values(aws_iam_role_policy.deploy),
      ) : [for statement in jsondecode(policy.policy).Statement : "${policy.role}: ${statement.Sid}"]
      ])) == tolist([
      "app-execution: ReadTheAppsSettings",
      "app-execution: WriteLogs",
      "app: ConnectToAnAdministrator",
      "app: SignInToPostgreSQL",
      "github-deploy: ChooseImages",
      "github-deploy: GiveContainersTheirRoles",
      "github-deploy: RunTheMigrations",
      "github-deploy: UpdateTheApp",
      "github-deploy: WaitForTheMigrations",
      "github-infra: AddTagsWhenCreating",
      "github-infra: ChangeRulesInItsOwnGroups",
      "github-infra: ChangeWhatHasTheTags",
      "github-infra: CreateContainerSettings",
      "github-infra: CreateNetworksWithTheTags",
      "github-infra: CreatePartsWithTheTags",
      "github-infra: FindItsOwnState",
      "github-infra: FindTheAppsSecret",
      "github-infra: GiveContainersTheirRoles",
      "github-infra: GiveEcsTheLoadBalancerRole",
      "github-infra: LetRdsSaveItsFirstPassword",
      "github-infra: ManageContainers",
      "github-infra: ManageLogs",
      "github-infra: ManagePostgreSQL",
      "github-infra: SeeNetworks",
      "github-infra: SeeServices",
      "github-infra: SetUpServicesInANewAccount",
      "github-infra: UseItsOwnState",
      "migrations-execution: ReadTheFirstDatabasePassword",
      "migrations-execution: WriteLogs",
      "migrations: SignInToPostgreSQL",
    ])
    error_message = "What a role can do has changed. If that's intended, update this list."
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

  # Nothing that GitHub can use may read a secret, or change a role
  assert {
    condition = alltrue(flatten([
      for policy in concat(
        values(aws_iam_role_policy.infra_state),
        values(aws_iam_role_policy.infra_network),
        values(aws_iam_role_policy.infra_services),
        values(aws_iam_role_policy.infra_roles),
        values(aws_iam_role_policy.deploy),
        ) : [
        for action in flatten([for statement in jsondecode(policy.policy).Statement : statement.Action]) : (
          !contains(["*", "secretsmanager:GetSecretValue", "ecs:ExecuteCommand"], action) &&
          !endswith(action, ":*") &&
          (!startswith(action, "iam:") || contains(["iam:PassRole", "iam:CreateServiceLinkedRole"], action))
        )
      ]
    ]))
    error_message = "The GitHub roles must not be able to read secrets, change roles or do everything in a service."
  }

  # The only roles that the pipeline can use for something
  assert {
    condition = {
      for name, policy in { infra = aws_iam_role_policy.infra_roles["test"], deploy = aws_iam_role_policy.deploy["test"] } :
      name => sort(flatten([
        for statement in jsondecode(policy.policy).Statement : statement.Resource if statement.Action == "iam:PassRole"
      ]))
      } == {
      infra = tolist([
        "arn:aws:iam::000000000000:role/app",
        "arn:aws:iam::000000000000:role/app-execution",
        "arn:aws:iam::000000000000:role/load-balancer",
        "arn:aws:iam::000000000000:role/migrations",
        "arn:aws:iam::000000000000:role/migrations-execution",
      ])
      deploy = tolist([
        "arn:aws:iam::000000000000:role/app",
        "arn:aws:iam::000000000000:role/app-execution",
        "arn:aws:iam::000000000000:role/migrations",
        "arn:aws:iam::000000000000:role/migrations-execution",
      ])
    }
    error_message = "The pipeline must only be able to pass on the containers' roles, and the load balancer's when it creates it."
  }

  # Each statement about every resource has to be limited in another way
  assert {
    condition = alltrue(flatten([
      for policy in concat(
        values(aws_iam_role_policy.infra_network),
        values(aws_iam_role_policy.infra_services),
        values(aws_iam_role_policy.infra_roles),
        values(aws_iam_role_policy.deploy),
        ) : [
        for statement in jsondecode(policy.policy).Statement :
        can(statement.Condition) if contains(flatten([statement.Resource]), "*")
      ]
    ]))
    error_message = "A statement about every resource must have a condition."
  }

  assert {
    condition     = jsondecode(aws_iam_role_policy.infra_state["test"].policy).Statement[0].Resource == "arn:aws:s3:::state/test/*"
    error_message = "The pipeline must not be able to use the bootstrap's state."
  }

  # AWS's limit for all of a role's inline policies
  assert {
    condition = sum([
      for policy in [
        aws_iam_role_policy.infra_state["test"],
        aws_iam_role_policy.infra_network["test"],
        aws_iam_role_policy.infra_services["test"],
        aws_iam_role_policy.infra_roles["test"],
      ] : length(policy.policy)
    ]) < 10240
    error_message = "The infra role's policies are longer than AWS allows."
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

run "another_repo_with_the_same_name_is_refused" {
  command = plan

  variables {
    github_subject_prefix = "repo:adhaliwal34/VontaGenta"
  }

  expect_failures = [var.github_subject_prefix]
}
