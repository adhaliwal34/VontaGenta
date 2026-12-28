# Deployment pipeline

This is a commercial-style deployment from GitHub Actions to a test and a production environment
on Azure. If you just want to try the app, use the quick start in [infra/](../README.md) instead.

It has four parts:

- [bootstrap](bootstrap): the one-off set-up that a person runs so that the pipeline can work.
- [environment](environment): the Azure resources of one environment, which a workflow creates and
  destroys. Test and production use the same code, in [infra/modules/environment](../modules/environment),
  and so does the quick start.
- [Deploy to test](#deploy-to-test): a workflow that tries a commit on Azure, then normally
  removes everything.
- [Deploy to production](#deploy-to-production): a workflow that deploys a commit to Azure's production
  environment.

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
everything in it.** Neither deploys the app, so a new environment has no database yet and most of its
pages show an error.

- **Test** runs without an approval. A nightly run destroys anything left in it, and so does a run of
  [Deploy to test](#deploy-to-test).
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

## Deploy to test

The **Deploy to test** workflow creates the test environment, runs the migrations, switches the app to
the commit's image, and checks that `/health/ready` and the login and registration pages work. It
destroys test afterwards, unless you [ask it not to](#keep-test-running). A run takes about 45
minutes, mostly creating and destroying, and costs a few pence.

**After each merge** it runs only while you want it to. In **Settings > Secrets and variables >
Actions > Variables**, add a repository variable called `DEPLOY_TO_TEST_AFTER_MERGE`:

- `true`: every merge to `main` is deployed to test, once CI has passed. A merge that changes only
  documentation is skipped.
- Anything else, or no variable: merges aren't deployed. This is the default. CI still runs its own tests.

**By hand** it works whatever the variable says, for the latest commit on `main` or one you choose. The
commit must have images, so CI must have passed for it:

```bash
gh workflow run deploy-to-test.yml --ref main
gh workflow run deploy-to-test.yml --ref main -f commit=FULL_COMMIT_ID
```

Only one run at a time uses test, including the nightly destroy. If you merge again while a run is
waiting, GitHub cancels the waiting one and keeps the newest.

If a commit passes, it gets two statuses, `test/web` and `test/migrations`. Each contains the digest
of the image that was tested, so production can deploy exactly that image. The run's summary also has
the lines that make new environments, and the quick start, begin with those images. If it fails, the run shows
the containers' logs before it destroys test. They're public, like the rest of the log, so don't put
real secrets in test while you're investigating a problem that might show them.

It doesn't check that email or hCaptcha work, so test needs only the placeholder secrets.

### If the new version doesn't work

If the new version doesn't start, or one of the pages doesn't work, the deployment switches the app
back to the image that was running before and checks `/health/ready` again. The run still fails, and
says whether the previous version works. If the migrations fail, the app isn't changed at all.

Going back doesn't undo the migrations, which is why each one must also work with the version that's
already running. If the new version starts but one of its pages doesn't work, visitors get it until the
switch back.

To rehearse this, start the workflow by hand and tick **Rehearse a failed deployment**, or:

```bash
gh workflow run deploy-to-test.yml --ref main -f rehearse-failure=true
```

The run deploys the commit, checks it, then fails on purpose. It should go back to the early version
that a new environment starts with, show the containers' logs and destroy test. The commit doesn't
get the statuses.

### Keep test running

To try the app yourself, start the workflow by hand and tick **Keep test running if it passes**, or:

```bash
gh workflow run deploy-to-test.yml --ref main -f keep=true
```

If everything passes, the run's summary page shows the app's address. If anything fails, test is
destroyed as usual. The address is public, so use made-up data only.

You can't register with placeholder secrets, because hCaptcha and the confirmation email don't work.
Create a user inside the app's container instead. You need the Azure CLI, signed in as someone with
the Owner or Contributor role. Open the app's address first, because the container stops when nobody
is using it, then run:

```bash
az containerapp exec --name ca-vontagenta-test --resource-group rg-vontagenta-test \
  --command "dotnet /app/VontaGenta.dll create-user"
```

It costs 4-5p an hour until you destroy it, with the `destroy` action
[above](#create-or-destroy-an-environment). The nightly run also destroys it, and so does the next run
of this workflow, unless that one is asked to keep it too.

## Deploy to production

The **Deploy to production** workflow only runs when someone starts it. It deploys the exact images that
passed [Deploy to test](#deploy-to-test), and refuses a commit without the `test/web` and
`test/migrations` statuses.

### Before the first deployment

1. Save the real secrets with [set-secrets.sh](#3-set-the-secrets). Do this before you create
   production, because the app reads them as soon as it exists. If you don't have the hCaptcha keys
   yet, press Enter at those two questions. The app will run, but nobody can register.
2. [Create production](#create-or-destroy-an-environment).
3. If your hCaptcha site key allows only certain domains, add production's address to it. The address
   changes if you destroy production and create it again.

### Deploy a commit

```bash
gh workflow run deploy-to-production.yml --ref main
gh workflow run deploy-to-production.yml --ref main -f commit=FULL_COMMIT_ID
```

Without a commit it takes the newest one on `main` that passed test. The run's summary page shows which
commit and images it chose. Read that before you approve the deployment.

It runs the migrations, switches the app to the new image and checks the same pages as on test. If
the new version doesn't work, [it goes back](#if-the-new-version-doesnt-work) to the previous one. In
the very first deployment, that's the early version that a new environment starts with.

It can't check email or hCaptcha, so after the first deployment, register a user yourself. If
registration doesn't work yet, use the `create-user` command [above](#keep-test-running), with
`production` instead of `test` in both names.

If you find a problem later, deploy an earlier commit the same way. That doesn't undo the migrations
that have run since, so check first that the earlier version works with them.

### Change the secrets later

Run `set-secrets.sh production` again, with only the names that changed. Azure can take up to 30 minutes
to pass the new values to the app.

### Read production's logs

They can contain users' details, so the workflow never shows them. In the Azure portal, open the Log
Analytics workspace `log-vontagenta-production`, choose **Logs** and run one of these:

```kusto
ContainerAppConsoleLogs | order by TimeGenerated desc | project TimeGenerated, Log | take 100
ContainerAppSystemLogs | order by TimeGenerated desc | project TimeGenerated, Log | take 100
```

The first has the app's and the migrations' own messages, and the second has Azure's, for example if a
container didn't start. They can take a few minutes to arrive. You need the troubleshooter,
Contributor or Owner role.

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
