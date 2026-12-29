# AWS test environment

A counterpart of the Azure pipeline in `infra/pipeline`, explained in [README.md](README.md). Keep the two separate: AWS work never edits Azure's Terraform, workflows or actions, `ci.yml`, the `Dockerfile` or `.dockerignore`. They share only the app and the images that CI publishes from `main`.

- An administrator applies `pipeline/bootstrap`, never a workflow.
- The workflows in `.github/workflows` are `aws-environments.yml` and `aws-deploy-to-test.yml`, started by hand, and `aws-checks.yml`, which checks this folder on pull requests. Anything that uses test must hold the concurrency group `aws-environment-test`.
- `terraform -chdir=infra/aws/pipeline/bootstrap test` and the same in `infra/aws/pipeline/environment` check the roles and the security settings offline. A change to either must update their lists.
- The account ID comes from the GitHub secret `AWS_ACCOUNT_ID`, so that it's hidden in the public logs.
- A new setting that the app needs in `infra/modules/environment` normally belongs in `modules/environment` here too.
- The app signs in to RDS as the container's IAM role if `Database:AwsRegion` is set (`DatabaseConnection.cs`). For the migrations it's `VONTA_MIGRATIONS_AWS_REGION`, and their first run turns off the RDS master user's password (`RdsSignIn.cs`). Neither is set in Azure.
- Both check the server against `src/certificates/aws-rds-eu-west-2.pem`, which is only for that region.
