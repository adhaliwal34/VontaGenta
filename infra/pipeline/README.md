# Deployment pipeline

This is a commercial-style deployment from GitHub Actions to a test and a production environment
on Azure. If you just want to try the app, use the quick start in [infra/](../README.md) instead.

It's being built in stages. So far there's only the bootstrap: the one-off set-up that a person runs
so that the pipeline can work. The environments and the deployment workflows come next.

## How access works

- **No stored Azure credentials.** Each job swaps its GitHub token for a short-lived Azure token
  (OpenID Connect). Azure trusts only jobs in this repo that use the matching GitHub environment, so
  that environment's approvals and branch rules decide who can sign in.
- **One identity per activity and environment.** Nothing in test can reach production.
- **The pipeline can't change its own access.** The identities, role assignments, Key Vaults and
  state storage are managed only by the bootstrap, in a resource group where no pipeline identity
  has Contributor.
- **No database passwords.** PostgreSQL will use Entra ID sign-in. The app and the migrations have
  separate identities, so the app never has the rights of the schema owner.

| Identity, one per environment | Used by | Access |
| --- | --- | --- |
| `github-<env>-infra` | Workflow that creates and destroys the environment | Contributor on the environment's resource group, read and write its own Terraform state, attach the two identities below to containers |
| `github-<env>-deploy` | Workflow that releases the app | Manage Container Apps and jobs in the environment's resource group |
| `<env>-app` | The web app | Read the email and hCaptcha secrets |
| `<env>-migrations` | The migrations job | Will own the database schema. No Azure roles |

People can be given two read-only roles: cost viewer (costs of the whole subscription) and
troubleshooter (the resources of both environments).

One limit to know about: an infra identity can't read secrets or grant roles itself, but it can run
a container as the app or migrations identity. Someone who controls it could reach that
environment's secrets and database that way. This is why production needs an approval, and why only
`main` can use the GitHub environments.

## Run the bootstrap

You need the **Owner** role on the subscription, because this creates role assignments. You also need
Terraform 1.9 or later, the Azure CLI (signed in with `az login`) and, for step 3, a bash shell
(Git Bash on Windows). Run the commands from the repo root.

It creates the state storage, a resource group for each environment, the identities and their roles,
two Key Vaults and a budget alert. Between them they should cost pennies a month.

### 1. Create the resources

Copy [terraform.tfvars.example](bootstrap/terraform.tfvars.example) to
`infra/pipeline/bootstrap/terraform.tfvars` (gitignored) and fill it in. In a fork, set
`github_subject_prefix` too, or Azure would trust this repo instead of yours.

```bash
terraform -chdir=infra/pipeline/bootstrap init
terraform -chdir=infra/pipeline/bootstrap apply
```

Even `plan` registers any Azure resource providers that the subscription is missing. That's free.

### 2. Move the state into the storage account

The first run keeps its state on your machine, because the storage account doesn't exist yet. Role
assignments can take a few minutes to work, so if this gives a 403 error, wait and try again.

Copy [backend.tf.example](bootstrap/backend.tf.example) to `infra/pipeline/bootstrap/backend.tf`
(gitignored). Then run this, with the `state_storage_account` name that step 1 printed:

```bash
terraform -chdir=infra/pipeline/bootstrap init -migrate-state -backend-config="storage_account_name=NAME"
```

Answer `yes` to copy the state. Check that `terraform -chdir=infra/pipeline/bootstrap plan` reports
no changes, then delete the local `terraform.tfstate` and `terraform.tfstate.backup`.

### 3. Set the secrets

```bash
bash infra/pipeline/bootstrap/set-secrets.sh production
bash infra/pipeline/bootstrap/set-secrets.sh test
```

Production has registration on, so it needs the real AWS SES and hCaptcha secrets. For test, press
Enter at each question to save placeholders.

### 4. Create the GitHub environments

In the repo's **Settings > Environments**, create `test-infra`, `test-deploy`, `production-infra` and
`production-deploy`. The names must match exactly. For each one:

1. Under **Deployment branches and tags**, choose **Selected branches and tags** and add `main`.
   Without this, a workflow on any branch could sign in to Azure.
2. Add the environment variables that this command lists for it. They're IDs and names, not secrets:

   ```bash
   terraform -chdir=infra/pipeline/bootstrap output github_environment_variables
   ```

For the two production environments, also turn on **Required reviewers** and add yourself. Leave
**Prevent self-review** off if you're the only maintainer, or nobody could approve your runs.

## Change or remove it

To change something, edit the Terraform and run `apply` again as the same person. The person who
applies it gets access to the secrets and to the bootstrap's state, so a different person would
replace them.

`terraform destroy` stops with an error, because the storage account is protected against deletion
(`prevent_destroy` in [state.tf](bootstrap/state.tf)). Destroy both environments before you remove
that, or you'd lose the record of what they contain. Deleted Key Vaults stay recoverable for 7 days.

## Tests

`terraform test` checks who is trusted and which roles each identity gets. It uses a mock provider, so
it needs no Azure sign-in and creates nothing. CI runs it on every pull request. Run it before you
create `backend.tf`, or in a separate clone.

```bash
terraform -chdir=infra/pipeline/bootstrap init -backend=false
terraform -chdir=infra/pipeline/bootstrap test
```
