# Trying VontaGenta on Azure

This sets up a complete, temporary copy of VontaGenta in your own Azure subscription, for reviewing
the project. You don't build anything: it runs the container images that
[CI](../.github/workflows/ci.yml) publishes.

Allow about 20 minutes, mostly waiting for Azure. Removing it takes about 30, which you can
leave running in the background. It costs 4-5p an hour while it exists. Remember to treat
this version as short-lived as it is not hardened for production.

The project's own test and production environments are created by the
[deployment pipeline](pipeline/README.md) instead. They use the same
[Terraform module](modules/environment), but nothing here touches them.

## What it creates

Everything is in one resource group, `rg-vontagenta-review`:

- **The web app**, on Azure Container Apps with a public HTTPS address. It stops when nobody is using
  it, so the first visit is slow.
- **A migrations job**, which creates the database and its tables when you start it.
- **PostgreSQL 18**, on a private network that only the containers can reach. It has no passwords: the
  app and the migrations each sign in with their own managed identity.
- **A Log Analytics workspace** for the containers' logs.
- **A Key Vault** for the email and hCaptcha settings, only if you
  [let visitors register](#let-visitors-register).

Azure also adds a second group, whose name starts with `ME_`, for the network parts it manages itself.
It's deleted along with the rest.

## Before you start

- **Use made-up data only.** The app's address is public, and there's no monitoring, alerting or high
  availability.
- **[Remove it](#remove-everything) when you've finished**, so that you stop paying for it.
- **If you have an environment from when this used App Service**, destroy it first, with the version
  of this repo that you created it with. Applying this version to it would delete its database.

You need:

- [Terraform](https://developer.hashicorp.com/terraform/install) 1.16 or later.
- The [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli).
- The **Contributor** role on an Azure subscription. Owner also works.

Every command works in PowerShell, Command Prompt or bash. Run them from the root of the repo.

## 1. Create the environment

1. Sign in, and make sure the Azure CLI is using the right subscription:

   ```bash
   az login
   az account show
   ```

   To change it, run `az account set --subscription ID`.

2. Copy [terraform.tfvars.example](terraform/terraform.tfvars.example) to
   `infra/terraform/terraform.tfvars` and set `subscription_id` to the `id` that the last command
   showed. The file is gitignored.

3. Create everything. Terraform shows what it will create, then asks you to confirm:

   ```bash
   terraform -chdir=infra/terraform init
   terraform -chdir=infra/terraform apply
   ```

Terraform records what it created in `infra/terraform/terraform.tfstate`. Keep that file until you've
removed the environment. It has no passwords in it.

## 2. Set up the database and create a user

Terraform finishes by printing the four next steps, with the commands filled in. To see them again:

```bash
terraform -chdir=infra/terraform output -raw next_steps
```

1. Start the migrations job. Until it has finished, most pages show an error.

   ```bash
   az containerapp job start --name caj-vontagenta-review --resource-group rg-vontagenta-review
   ```

2. Check that it worked. Repeat this until it says `Succeeded`, which can take a few minutes:

   ```bash
   az containerapp job execution list --name caj-vontagenta-review --resource-group rg-vontagenta-review --query "[].properties.status" --output tsv
   ```

   It shows one line for each time you started the job. If it says `Failed`, look at the
   [logs](#logs). It's safe to start it again.
3. Open the app's address, and wait for the page to appear.
4. Create a user. The command runs inside the app's container, so the app must be running: if it says
   there's no replica, open the address again. It asks for an email address, a name, a time zone and a
   password. The address doesn't have to be real.

Then sign in and create an org.

## Remove everything

```bash
terraform -chdir=infra/terraform destroy
```

It takes about 30 minutes. It warns that a PostgreSQL administrator "will no longer be managed by
Terraform", which is expected: that goes when the server does.

If you turned on registration with environment variables that aren't set any more, add
`-var registration_enabled=false`.

If you've lost the state file, or `destroy` was interrupted and won't continue, delete the resource
group instead:

```bash
az group delete --name rg-vontagenta-review
```

To check that nothing is left, run `az group list --output table`. There should be no
`rg-vontagenta-review`, and no group that starts with `ME_cae-vontagenta-review`. You may see
`NetworkWatcherRG`, which Azure adds to a subscription by itself the first time it has a virtual network.
It costs nothing here, and you can leave it.

If you deleted the group with `az group delete`, delete `infra/terraform/terraform.tfstate` before you
create another environment.

## Let visitors register

Registration is off by default, which needs no other accounts. You create users with the command above,
and the app can't send email, so password resets don't arrive.

To turn it on, you need an [AWS SES](https://docs.aws.amazon.com/ses/latest/dg/smtp-credentials.html)
SMTP sign-in with a verified sender address, and an [hCaptcha](https://www.hcaptcha.com/) site key and
secret. You also need a role that can create role assignments, because the app has to be allowed to read
its Key Vault: **Role Based Access Control Administrator** as well as Contributor, or Owner alone.

1. In `terraform.tfvars`, set `registration_enabled = true`, `from_email` and `hcaptcha_site_key`. If
   your SES region isn't `us-east-1`, set `ses_smtp_endpoint` too.
2. Set the three secrets, `ses_smtp_username`, `ses_smtp_password` and `hcaptcha_secret`, in the same
   file. To keep them out of any file, set environment variables called `TF_VAR_ses_smtp_username` and
   so on instead, each time you run Terraform.
3. Run `apply`. It stops with an error if one is missing.
4. If your hCaptcha site key allows only certain domains, add the app's address to it.

Terraform sends the values to the Key Vault without saving them in its state. That also means it can't
tell when one changes, so when you change one, increase `secrets_version` in `terraform.tfvars` too.
Azure can take up to 30 minutes to pass a new value to the app.

## Logs

In the Azure portal, open the Log Analytics workspace `log-vontagenta-review`, choose **Logs** and run
one of these. New messages can take a few minutes to arrive.

```kusto
ContainerAppConsoleLogs | order by TimeGenerated desc | project TimeGenerated, Log | take 100
ContainerAppSystemLogs | order by TimeGenerated desc | project TimeGenerated, Log | take 100
```

The first has the app's and the migrations' own messages. The second has Azure's, for example if a
container didn't start.

Errors from before you ran the migrations are expected, such as `password authentication failed for user
"vonta_genta_app_user"`. The app starts as soon as Azure creates it, before its database and role exist.
No password is involved: PostgreSQL gives the same message when a role doesn't exist.

## Costs

Left on, the environment costs about £33-35 a month (list prices, December 2026). Most of that is
charged whether or not anyone uses the app.

[costs.sh](scripts/costs.sh) shows what a subscription has cost this month, by resource group. It's
optional, and needs bash (Git Bash on Windows):

```bash
bash infra/scripts/costs.sh
```

Add `--help` to see its options. New costs take 8-24 hours to appear.

## Which version of the app it runs

It runs the two images named in [the module](modules/environment/app.tf), which passed
[Deploy to test](pipeline/README.md#deploy-to-test) on Azure. They can be slightly older than the code
in `main`. Pulling a newer version of this repo doesn't update an environment that exists already, so
remove it and create it again.

To move to newer images, run Deploy to test and copy the two lines from the summary of a run that
passed into the module.

## Tests

These use a mock provider, so they need no Azure sign-in and create nothing. CI runs them on every pull
request. The settings of the shared module are checked by the
[pipeline's tests](pipeline/README.md#tests).

```bash
terraform -chdir=infra/terraform init -backend=false
terraform -chdir=infra/terraform test
```
