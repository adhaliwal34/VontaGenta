# Test environment on AWS

This creates a test environment on AWS from GitHub Actions, deploys the app to it, and removes it
again. It's separate from the [Azure pipeline](../pipeline/README.md), which doesn't change. They share
only the app's container images.

**It hasn't been run on a real AWS account yet.** It has passed its offline tests, and a local
imitation of AWS accepted everything except the web app itself, which that imitation doesn't support.
Expect the first run to need a fix or two. The likeliest cause is a [missing permission](#if-the-first-run-fails).

- [bootstrap](pipeline/bootstrap): the one-off set-up that a person runs so that the pipeline can work.
- [environment](pipeline/environment): the AWS resources of the environment, in
  [modules/environment](modules/environment). A workflow creates and destroys them.

## How it compares with Azure

| | Azure | AWS |
| --- | --- | --- |
| Web app | Container Apps | ECS Express Mode on Fargate, with the same CPU and memory |
| Migrations | Container Apps job | ECS task on Fargate |
| HTTPS address | Comes with Container Apps | Comes with Express Mode, through a load balancer |
| Database | PostgreSQL 18 Flexible Server, B1ms, 32 GB | RDS PostgreSQL 18, db.t4g.micro, 20 GB |
| Database sign-in | Entra ID tokens | IAM tokens |
| Email and hCaptcha settings | Key Vault | Secrets Manager |
| Logs | Log Analytics, 30 days | CloudWatch Logs, 30 days |
| Network | Virtual network, network security group | VPC, security groups |
| Container images | GitHub's registry | The same images |
| Containers' access | Managed identities | IAM roles |
| GitHub's access | OpenID Connect, no stored credentials | The same |
| Terraform state | Storage account | S3 bucket |
| Budget alert | Consumption budget | AWS Budgets |
| Region | UK South | London (`eu-west-2`) |

The differences that matter:

- **The app never stops.** Container Apps stops it when nobody is using it, and Express Mode can't. The
  load balancer is also charged for separately, so AWS costs more.
- **The database starts with a password.** RDS insists on one. AWS makes it and keeps it in Secrets
  Manager, and Terraform never sees it. The first migrations run uses it to turn password sign-in off,
  and after that the server accepts only IAM tokens.
- **The containers have public addresses**, to fetch their images without a NAT gateway, which would cost
  more than the app and the database together. Their security groups let in only the load balancer. The
  database has no public address and no route to the internet.
- **The logs have no daily cap**, because CloudWatch doesn't have one. The app logs only warnings and errors.
- **There's only a test environment.** Production would be better in its own AWS account.

## How access works

No AWS credentials are stored in GitHub. Each job swaps its GitHub token for AWS credentials that last an
hour, and AWS trusts only jobs in this repo that use the matching GitHub environment.

| Role | Used by | Access |
| --- | --- | --- |
| `vontagenta-github-test-infra` | Workflow that creates and destroys the environment | Resources with the environment's name or tags, and its own Terraform state |
| `vontagenta-github-test-deploy` | Workflow that releases the app | Update the web app and run the migrations |
| `vontagenta-test-app` | The web app | Sign in to PostgreSQL as the app's limited role |
| `vontagenta-test-migrations` | The migrations | Sign in to PostgreSQL as the owner |
| `…-app-execution`, `…-migrations-execution` | ECS, to start each container | Read that container's secret and write its logs |
| `vontagenta-test-load-balancer` | ECS | Manage the load balancer, certificate and scaling |

The GitHub roles can't read secrets or change any role. As on Azure, both can choose what runs in the
containers, so someone who controls one could reach test's database and secrets that way. That's why only
`main` can use the GitHub environments.

## Run the bootstrap

You need an AWS account, best one that's used for nothing else, and to be signed in as an administrator of
it. You also need [Terraform](https://developer.hashicorp.com/terraform/install) 1.16 or later, the
[AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html), and `jq` and a
bash shell (Git Bash on Windows) for step 3. Run the commands from the repo root.

### 1. Create the resources

Copy [terraform.tfvars.example](pipeline/bootstrap/terraform.tfvars.example) to
`infra/aws/pipeline/bootstrap/terraform.tfvars` (gitignored) and fill it in. In a fork, set
`github_subject_prefix` too, or AWS would trust this repo instead of yours.

```bash
terraform -chdir=infra/aws/pipeline/bootstrap init
terraform -chdir=infra/aws/pipeline/bootstrap apply
```

An account can have only one connection to GitHub. If yours has one already, this stops with
`EntityAlreadyExists`. Import it, then run `apply` again:

```bash
terraform -chdir=infra/aws/pipeline/bootstrap import aws_iam_openid_connect_provider.github arn:aws:iam::ACCOUNT_ID:oidc-provider/token.actions.githubusercontent.com
```

### 2. Move the state into the bucket

Copy [backend.tf.example](pipeline/bootstrap/backend.tf.example) to
`infra/aws/pipeline/bootstrap/backend.tf` (gitignored). Then run this, with the `state_bucket` name that
step 1 printed, and answer `yes`:

```bash
terraform -chdir=infra/aws/pipeline/bootstrap init -migrate-state -backend-config="bucket=NAME"
```

Check that `terraform -chdir=infra/aws/pipeline/bootstrap plan` reports no changes, then delete the local
`terraform.tfstate` and `terraform.tfstate.backup`.

### 3. Set the secrets

```bash
bash infra/aws/pipeline/bootstrap/set-secrets.sh test
```

Press Enter at each question to save placeholders. The app runs with them, but nobody can register and it
can't send email. It can't start without this step.

### 4. Create the GitHub environments

In the repo's **Settings > Environments**, create `aws-test-infra` and `aws-test-deploy`. For each one:

1. Under **Deployment branches and tags**, choose **Selected branches and tags** and add `main`. Without
   this, a workflow on any branch could sign in to AWS.
2. Add the secret `AWS_ACCOUNT_ID` and the variable `STATE_BUCKET`, with the values that this shows. The
   account ID isn't really a secret, but GitHub hides secrets in the public logs.

   ```bash
   terraform -chdir=infra/aws/pipeline/bootstrap output github_environment_settings
   ```

Then, in **Settings > Secrets and variables > Actions > Variables**, add a repository variable called
`AWS_NIGHTLY_DESTROY` with the value `true`. A nightly run then destroys anything left in test.

## Deploy to test

The workflows must be on `main`, and CI must have published images for a commit that includes them.

```bash
gh workflow run aws-deploy-to-test.yml --ref main
gh workflow run aws-deploy-to-test.yml --ref main -f commit=FULL_COMMIT_ID
```

It creates the environment, runs the migrations, switches the app to the commit's image and checks the
same pages as on Azure, and that the app can't be used without HTTPS. Then it destroys everything. If the
new version doesn't work, it goes back to the previous one, shows the containers' logs and destroys test.
Add `-f rehearse-failure=true` to try that.

It never runs by itself after a merge, and passing it doesn't let a commit into Azure's production.

To create or destroy the environment without deploying:

```bash
gh workflow run aws-environments.yml --ref main -f environment=test -f action=create
gh workflow run aws-environments.yml --ref main -f environment=test -f action=destroy
```

### Keep test running

Add `-f keep=true` to leave test running if everything passes. The run's summary shows its address, which
is public, so use made-up data only. It costs money until you destroy it.

With placeholder secrets nobody can register, so create a user yourself. You need the AWS CLI's
[Session Manager plugin](https://docs.aws.amazon.com/systems-manager/latest/userguide/session-manager-working-with-install-plugin.html):

```bash
bash infra/aws/pipeline/create-user.sh test
```

## How long it takes

Every run writes how long it took to its summary, and the log has the time for each resource. These are
**estimates** until the first run:

| | AWS (estimated) | Azure (from its READMEs) |
| --- | --- | --- |
| Create | 10-15 minutes | About 20 minutes, with the migrations |
| Deploy and check | 8-12 minutes | |
| Destroy | 8-15 minutes | About 30 minutes |
| **A whole test run** | **30-40 minutes** | **About 45 minutes** |

PostgreSQL takes the longest to create, and the web app has to wait for it. AWS sends a new version only a
few visitors at first, which slows down each deployment.

## Costs

List prices for London in December 2026, in US dollars before tax. Amazon's free tier and credits aren't
included.

**While the environment exists**, whether or not anyone uses it. All of it stops when you destroy it:

| | An hour | A month, if left on |
| --- | --- | --- |
| Web app (Fargate, 0.5 vCPU and 1 GB) | $0.028 | $20.72 |
| Load balancer | $0.026 | $19.32 |
| PostgreSQL server | $0.018 | $13.14 |
| Three public IPv4 addresses | $0.015 | $10.95 |
| PostgreSQL storage (20 GB) | $0.004 | $2.66 |
| First database password, and an alarm | $0.001 | $0.50 |
| **Total** | **$0.092** | **$67.29** |

Traffic and logs add a few cents. The number of addresses and alarms is what Express Mode is expected to
create.

**For each run of Deploy to test**, about $0.07. There's no charge for creating or destroying anything,
but AWS rounds the load balancer up to an hour.

**Always, once you've run the bootstrap**, about $0.41 a month: $0.40 for the app's secret, and about a
cent for the state bucket. The roles, the connection to GitHub and the budget are free.

To see what you've really spent, open **Billing and Cost Management > Cost Explorer** in the AWS console.
New costs take up to a day to appear.

## If the first run fails

- **`AccessDenied` or `not authorized to perform`**: the message names the action and the role. Add it to
  that role in [github.tf](pipeline/bootstrap/github.tf) or
  [containers.tf](pipeline/bootstrap/containers.tf), limited to the same resources as the actions around
  it, update the list in [access.tftest.hcl](pipeline/bootstrap/tests/access.tftest.hcl) if you add a
  statement, and apply the bootstrap again.
- **The migrations can't read the first password**: check the tag condition on `master_password` in
  [containers.tf](pipeline/bootstrap/containers.tf). It relies on a tag that RDS adds to the secret.
- **`destroy` can't delete the network**: something is still in it, probably a load balancer or a security
  group that ECS made. Delete it in the AWS console and run `destroy` again.
- **The state is locked** after a run was stopped part-way: check that no run is in progress, then delete
  `test/terraform.tfstate.tflock` from the state bucket.

## Remove everything

Destroy test first. Then remove `prevent_destroy` from [state.tf](pipeline/bootstrap/state.tf), move the
bootstrap's state back to your machine by deleting `backend.tf` and running `init -migrate-state`, empty
the bucket, including old versions, and run `destroy` in the bootstrap. The secret stays recoverable for
7 days, without charge.

## Tests

These use a mock provider, so they need no AWS sign-in and create nothing. The **AWS checks** workflow runs
them on pull requests that change this folder. CI doesn't, apart from checking the formatting of everything
in `infra`.

```bash
terraform -chdir=infra/aws/pipeline/bootstrap init -backend=false
terraform -chdir=infra/aws/pipeline/bootstrap test
terraform -chdir=infra/aws/pipeline/environment init -backend=false
terraform -chdir=infra/aws/pipeline/environment test
```
