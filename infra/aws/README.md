# Test environment on AWS

This creates a test environment on AWS, releases the app to it, and removes it again, all from your own
machine. GitHub Actions has no part in it and can't sign in to AWS. It's separate from the
[Azure pipeline](../pipeline/README.md), and shares only the app's container images with it.

It was first run on a real AWS account on 31 December 2026, from Windows. A deployer created the
environment, deployed to it and destroyed it, and registration and email worked. If something fails for you,
see [If a command fails](#if-a-command-fails).

- [bootstrap](bootstrap): the one-off set-up. It stays when you destroy the environment.
- [environment](environment): the AWS resources of the environment, in [modules/environment](modules/environment).
- [scripts](scripts): the commands to create it, deploy to it and destroy it.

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
| Started from | GitHub Actions | Your machine |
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

Two kinds of people use this:

| Who | Can | Can't |
| --- | --- | --- |
| An administrator | Do everything, including the bootstrap, the secrets and [creating a user](#create-a-user) in the app | |
| A deployer, in the group `vontagenta-test-deployers` | Create, deploy to and destroy test, and read its logs | Read secrets, or change roles, users or the bootstrap |

Only the bootstrap needs an administrator, because it creates roles. After that, use a
[deployer](#4-add-a-deployer) for everyday work. A deployer chooses what runs in the containers, and so could
reach test's database and secrets that way. Only add someone you'd trust with those.

Both should sign in with `aws login`, which gives the AWS CLI and Terraform a temporary sign-in. Don't create
an access key, and never put one in this repo. The scripts stop if you're signed in to a different account
from the bootstrap's.

What runs in AWS has only the access it needs:

| Role | Used by | Access |
| --- | --- | --- |
| `vontagenta-test-app` | The web app | Sign in to PostgreSQL as the app's limited role |
| `vontagenta-test-migrations` | The migrations | Sign in to PostgreSQL as the owner |
| `…-app-execution`, `…-migrations-execution` | ECS, to start each container | Read that container's secret and write its logs |
| `vontagenta-test-load-balancer` | ECS | Manage the load balancer, certificate and scaling |

## Run the bootstrap

You need an AWS account, best one that's used for nothing else, and to be signed in as an administrator of
it. You also need:

- [Terraform](https://developer.hashicorp.com/terraform/install) 1.16 or later
- the [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) 2.32 or later
- `git`, `curl`, [`jq`](https://jqlang.org/download/) and a bash shell (Git Bash on Windows)

Run the commands from the repo root.

Sign in as the administrator. `--profile` is only what your computer calls this sign-in:

```bash
aws login --profile vontagenta-admin --region eu-west-2
```

Make this terminal use it, and check that the answer shows the right account and user. Without this,
Terraform stops with `No valid credential sources found`:

```bash
export AWS_PROFILE=vontagenta-admin
aws sts get-caller-identity
```

The `export` lasts until you close the terminal, so run it again in a new one.

### 1. Create the resources

Copy [terraform.tfvars.example](bootstrap/terraform.tfvars.example) to
`infra/aws/bootstrap/terraform.tfvars` (gitignored) and fill it in.

```bash
terraform -chdir=infra/aws/bootstrap init
terraform -chdir=infra/aws/bootstrap apply
```

### 2. Move the state into the bucket

Copy [backend.tf.example](bootstrap/backend.tf.example) to
`infra/aws/bootstrap/backend.tf` (gitignored). Then run this, with the `state_bucket` name that
step 1 printed, and answer `yes`:

```bash
terraform -chdir=infra/aws/bootstrap init -migrate-state -backend-config="bucket=NAME"
```

Check that `terraform -chdir=infra/aws/bootstrap plan` reports no changes, then delete the local
`terraform.tfstate` and `terraform.tfstate.backup`.

### 3. Set the secrets

```bash
bash infra/aws/scripts/set-secrets.sh test
```

Press Enter at each question to save placeholders. The app runs with them, but nobody can register and it
can't send email. It can't start without this step.

### 4. Add a deployer

The bootstrap made the group. In the AWS console, still as an administrator:

1. Open **IAM > Users > Create user** and choose a name, for example `vontagenta-deployer`.
2. Tick the box that gives them access to the AWS Management Console, and set a password.
3. Under **Permissions**, choose **Add user to group** and tick `vontagenta-test-deployers`. Add nothing else.
4. Create the user and note the sign-in address, which includes the account ID.
5. Open the user's **Security credentials** and assign an MFA device. Don't create an access key.

Then sign in as the deployer. Use a separate or private browser window, or the browser may pick the
administrator you're already signed in as. The profile doesn't have to match the user's name, but it's
easier to follow if it does:

```bash
aws login --profile vontagenta-deployer --region eu-west-2
```

Make this terminal use it, and check that the answer ends with `user/vontagenta-deployer`:

```bash
export AWS_PROFILE=vontagenta-deployer
aws sts get-caller-identity
```

The sign-in lasts up to 12 hours. On another computer, the deployer also needs the bootstrap's `backend.tf`
(step 2), and to run this once with the bucket's name:

```bash
terraform -chdir=infra/aws/bootstrap init -backend-config="bucket=NAME"
```

## Create, deploy and destroy

Sign in as a deployer or an administrator first.

```bash
bash infra/aws/scripts/test-environment.sh create
```

Terraform shows what it will create and waits for you to type `yes`. **It costs money from then until you
destroy it**, and nothing destroys it for you.

```bash
bash infra/aws/scripts/test-environment.sh deploy
```

This releases the latest commit on `main`. Add the full ID of another commit on `main` to release that one.
CI must have published its images, which it does when a merge to `main` has passed every check.

It runs the migrations, switches the app to the new image and checks the same pages as on Azure, and that the
app can't be used without HTTPS. If the new version doesn't work, or you press Ctrl+C, it goes back to the
previous one. It ends with the app's address, which is public, so use made-up data only.

```bash
bash infra/aws/scripts/test-environment.sh logs
bash infra/aws/scripts/test-environment.sh destroy
```

`destroy` also checks that nothing is left that would go on costing money. It deletes the logs, so read them
first if something went wrong.

### Create a user

With placeholder secrets nobody can register, so create a user yourself, signed in as
an administrator. If this terminal is using the deployer, run `export AWS_PROFILE=vontagenta-admin` first.
You need the AWS CLI's
[Session Manager plugin](https://docs.aws.amazon.com/systems-manager/latest/userguide/session-manager-working-with-install-plugin.html):

```bash
bash infra/aws/scripts/create-user.sh test
```

## How long it takes

Each command ends with how long it took, and Terraform shows the time for each resource. For `create`
and `destroy` that includes how long you take to answer `yes`. These are from the first run, and leave out a
long wait for that answer in `create`:

| | AWS | Azure (from its READMEs) |
| --- | --- | --- |
| Create | About 14 minutes | About 20 minutes, with the migrations |
| Deploy and check | About 10 minutes | |
| Destroy | About 10 minutes | About 30 minutes |
| **A whole test run** | **About 35 minutes** | **About 45 minutes** |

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

**To create, deploy and destroy once**, about $0.07. There's no charge for creating or destroying anything,
but AWS rounds the load balancer up to an hour.

**Always, once you've run the bootstrap**, about $0.41 a month: $0.40 for the app's secret, and about a
cent for the state bucket. The roles and the budget are free.

To see what you've really spent, open **Billing and Cost Management > Cost Explorer** in the AWS console.
New costs take up to a day to appear.

## If a command fails

- **`AccessDenied` or `not authorized to perform`**: the message names the action and the role. If it's
  the deployer, add the action in [deployers.tf](bootstrap/deployers.tf), or use an administrator for now. If it's one of the roles above, add the action to it in
  [containers.tf](bootstrap/containers.tf), limited to the same resources as the actions around it,
  update the list in [access.tftest.hcl](bootstrap/tests/access.tftest.hcl) if you add a
  statement, and apply the bootstrap again.
- **The migrations can't read the first password**: check the tag condition on `master_password` in
  [containers.tf](bootstrap/containers.tf). It relies on a tag that RDS adds to the secret.
- **`destroy` can't delete the network**: something is still in it, probably a load balancer or a security
  group that ECS made. Delete it in the AWS console and run `destroy` again.
- **The state is locked** after Terraform was stopped part-way: check that it isn't still running, then delete
  `test/terraform.tfstate.tflock` from the state bucket.

## Remove everything

Destroy test first, and delete any users in the deployers' group. Then remove `prevent_destroy` from [state.tf](bootstrap/state.tf), move the
bootstrap's state back to your machine by deleting `backend.tf` and running `init -migrate-state`, empty
the bucket, including old versions, and run `destroy` in the bootstrap. The secret stays recoverable for
7 days, without charge.

## Tests

These use a mock provider, so they need no AWS sign-in and create nothing. Run them yourself after a change,
because CI only checks the formatting of these files, with everything else in `infra`.

```bash
terraform -chdir=infra/aws/bootstrap init -backend=false
terraform -chdir=infra/aws/bootstrap test
terraform -chdir=infra/aws/environment init -backend=false
terraform -chdir=infra/aws/environment test
```
