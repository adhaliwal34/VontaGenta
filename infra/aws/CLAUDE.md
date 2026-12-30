# AWS test environment

A counterpart of the Azure pipeline in `infra/pipeline`, explained in [README.md](README.md). A person runs all of it from their own machine. Keep it separate: AWS work never adds a GitHub workflow or action, and never edits Azure's Terraform, workflows or actions, `ci.yml`, the `Dockerfile` or `.dockerignore`. They share only the app and the images that CI publishes from `main`.

- `bootstrap` holds what stays when the environment is destroyed. `scripts/test-environment.sh` creates, deploys to and destroys `environment`. Never run any of them against a real account unless asked to.
- `terraform -chdir=infra/aws/bootstrap test` and the same in `infra/aws/environment` check the roles and the security settings offline. A change to either must update their lists. CI doesn't run them, so run them yourself, and `shellcheck -x -P SCRIPTDIR infra/aws/scripts/*.sh`.
- The scripts must also work in Git Bash on Windows, and read the account ID from the bootstrap's state. Keep it out of tracked files.
- A new setting that the app needs in `infra/modules/environment` normally belongs in `modules/environment` here too.
- The app signs in to RDS as the container's IAM role if `Database:AwsRegion` is set: `Program.cs` then calls `AddAwsDatabaseServices` in place of `AddDatabaseServices`. Keep AWS code out of the second, and out of `DatabaseConnection.cs`. For the migrations it's `VONTA_MIGRATIONS_AWS_REGION`, and their first run turns off the RDS master user's password (`RdsSignIn.cs`). The migrations' AWS code is in `src/VontaGenta.Migrations/Aws`. `AwsFirstTimeSetup.cs` there only creates the app's role, and `FirstTimeSetup.cs` does the rest for both clouds. Keep AWS code out of the second. Neither is set in Azure.
- Both check the server against `src/certificates/aws-rds-eu-west-2.pem`, which is only for that region.
