# Deployment pipeline

This is a commercial-style deployment from GitHub Actions to a test and a production environment
on Azure. If you just want to try the app, use the quick start in [infra/](../README.md) instead.

It's being built in stages. So far there are two parts:

- [bootstrap](bootstrap): the one-off set-up that a person runs so that the pipeline can work.
- [environment](environment): the Azure resources of one environment, which a workflow creates and
  destroys. Test and production use the same code, in [infra/modules/environment](../modules/environment).

The workflows that deploy the app come next. Until then, a new environment has the app but not its
database, so its pages show an error. The images they'll deploy are ready: see
[Container images](#container-images).

## How access works

- **No stored Azure credentials.** Each job swaps its GitHub token for a short-lived Azure token
  (OpenID Connect). Azure trusts only jobs in this repo that use the matching GitHub environment, so
  that environment's approvals and branch rules decide who can sign in.
- **One identity per activity and environment.** Nothing in test can reach production.
- **The pipeline can't change its own access.** The identities, role assignments, Key Vaults and
  state storage are managed only by the bootstrap, in a resource group where no pipeline identity
  has Contributor.
- **No database passwords.** PostgreSQL accepts only Entra ID sign-in. The app and the migrations have
  separate identities, so the app never has the rights of the schema owner.

| Identity, one per environment | Used by | Access |
| --- | --- | --- |
| `github-<env>-infra` | Workflow that creates and destroys the environment | Contributor on the environment's resource group, read and write its own Terraform state, attach the two identities below to containers |
| `github-<env>-deploy` | Workflow that releases the app | Manage Container Apps and jobs in the environment's resource group |
| `<env>-app` | The web app | Read the email and hCaptcha settings in Key Vault |
| `<env>-migrations` | The migrations job | Administers PostgreSQL and will own the database schema. No Azure roles |

People can be given two read-only roles: cost viewer (costs of the whole subscription) and
troubleshooter (the resources of both environments).

One limit to know about: neither GitHub identity can grant roles, but both can choose what runs in the
containers, which have the app and migrations identities. Someone who controls one could reach that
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

It asks for the sender address, the AWS SES sign-in and the hCaptcha keys. Registration is on in both
environments. Production needs the real values. For test, press Enter at each question to save
placeholders: the app runs, but nobody can register and it can't send email.

The app can't start if one of the names is missing from the Key Vault. To set only some of them, add
their names:

```bash
bash infra/pipeline/bootstrap/set-secrets.sh test from-email hcaptcha-site-key
```

SES passwords work in one region only. If yours isn't `us-east-1`, change `ses_smtp_endpoint` in
[variables.tf](../modules/environment/variables.tf).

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

## What an environment contains

- **A private network** with one subnet for the containers and one for PostgreSQL. PostgreSQL has no
  public address. Its network rules accept connections only from the containers' subnet, on port 5432,
  and let it reach only Entra ID (for sign-in) and Azure Storage (for its backups).
- **PostgreSQL 18** on the smallest size, B1ms. The environment's migrations identity is the
  administrator. There's no password to leak, because password sign-in is off.
- **A Container Apps environment**, where the app and the migrations job run. Azure keeps its load
  balancer and public IP addresses in an extra resource group, `ME_...`.
- **The web app**, on a public HTTPS address. It stops when nobody is using it, so the first visit
  takes longer. Terraform sets everything except the image, which the deployments choose. A new
  environment starts with an early version of the app, because it can start without a database.
- **The migrations job**, which sets up the database. It only runs when a deployment starts it.
- **A Log Analytics workspace** for the containers' logs, with a daily cap to limit the cost. It
  refuses shared keys, so reading the logs needs an Azure role.

## Create or destroy an environment

Do the bootstrap first. Then, in the repo's **Actions** tab, choose **Azure environments** >
**Run workflow**, keep the branch as `main`, and choose the environment and the action. Or:

```bash
gh workflow run environments.yml --ref main -f environment=test -f action=create
gh workflow run environments.yml --ref main -f environment=test -f action=destroy
```

`create` also updates an environment that already exists. **`destroy` deletes the database and
everything in it.**

- **Test** runs without an approval. A nightly run destroys anything left in it.
- **Production** needs two approvals: one to make the plan and one to apply it. Read the plan in the
  first job's log before you give the second. Nothing destroys production automatically.

Each environment costs about 4-5p an hour, or £33-35 a month if it's left on (list prices, December
2026). GitHub turns off scheduled workflows in a public repo after 60 days without activity, so don't
rely on the nightly run alone. The budget alert is the backstop.

The repo's logs are public, so the subscription ID is masked in them. The saved plan can contain
sensitive values, so it goes from one job to the next through the private state storage, not a GitHub
artifact.

If a run is stopped part-way, the state can stay locked and the next run says so. Check that no run
is in progress, then break the lease on `environment.tfstate` in the environment's container in the
Azure portal. You need the Storage Blob Data Contributor role on that container, which an Owner can
give themselves and remove afterwards.

## Container images

CI builds two images from the [Dockerfile](../../Dockerfile), for the web app and the migrations, and
runs them against a throwaway database. After a merge to `main`, once every other check has passed, it
publishes them to GitHub's registry, tagged with the commit:

- `ghcr.io/adhaliwal34/vontagenta-web`
- `ghcr.io/adhaliwal34/vontagenta-migrations`

They're public, so Azure needs no registry password. They contain no settings or secrets, have no shell,
and don't run as root.

A package first published by a workflow gets the visibility of its repo, so these were public from the
start. In a private copy of this repo they'd be private, and Azure couldn't pull them without a password.

Nobody can reach PostgreSQL from outside the private network, so the migrations image also sets up a new
server. It creates the database, which its own identity owns, and a role with limited rights that only
the web app's identity can sign in as. Then it runs the migrations.

## Change or remove the bootstrap

To change something, edit the Terraform and run `apply` again as the same person. The person who
applies it gets access to the secrets and to the bootstrap's state, so a different person would
replace them.

`terraform destroy` stops with an error, because the storage account is protected against deletion
(`prevent_destroy` in [state.tf](bootstrap/state.tf)). Destroy both environments before you remove
that, or you'd lose the record of what they contain. Deleted Key Vaults stay recoverable for 7 days.

## Tests

`terraform test` uses a mock provider, so it needs no Azure sign-in and creates nothing. CI runs it on
every pull request. The bootstrap's tests check who is trusted and which roles each identity gets.
The environment's check that PostgreSQL has no public access or passwords, its network rules, who
administers it, and which identity, settings and secrets each container gets.

Run the bootstrap's before you create `backend.tf`, or in a separate clone.

```bash
terraform -chdir=infra/pipeline/bootstrap init -backend=false
terraform -chdir=infra/pipeline/bootstrap test
terraform -chdir=infra/pipeline/environment init -backend=false
terraform -chdir=infra/pipeline/environment test
```
