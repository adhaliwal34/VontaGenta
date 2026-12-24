# Deploying VontaGenta to Azure

This folder sets up a complete VontaGenta environment on Azure and deploys the
app to it.

| Resource | Purpose |
| --- | --- |
| Resource group `rg-<name>-<env>` | Holds everything; delete it to remove the environment |
| App Service plan (Linux, B1) and Web App (.NET 10) | Runs the app, HTTPS only, user-assigned identity |
| PostgreSQL Flexible Server (B1ms, v16) and `vonta_genta_db` | App database |
| Key Vault (RBAC) | DB passwords, connection string, SES and hCaptcha secrets |

The web app never sees a secret in plain text. Its app settings are
[Key Vault references](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)
such as `ConnectionStrings__ApplicationDbContext = @Microsoft.KeyVault(...)`.
They override the same keys that `appsettings.json` uses locally.

At the default SKUs in UK South, the environment costs roughly £24–28 a month. Destroy it when
you're done.

## Before you start: this is a review environment

This setup is built so you can stand the project up quickly and look around. It isn't hardened
for production, so treat it as short-lived:

- **Destroy it when you've finished reviewing** (`terraform destroy`, see
  [Operating it](#operating-it)). That limits both the cost and how long it's exposed.
- **Use test data only.** Don't put real or personal data in it.
- **Protect `infra/terraform/terraform.tfstate`.** It holds every generated password in plain
  text. Don't commit it, share it or copy it anywhere else.
- **PostgreSQL and Key Vault are reachable from the internet.** PostgreSQL accepts
  connections from any Azure IP (`AllowAzureServices`) and from the IPs in
  `allowed_client_ips`, protected by a strong generated password. Key Vault needs an
  authorised Azure identity.
- **The account that runs Terraform can read every secret** (Key Vault Secrets Officer) for
  as long as the environment exists.
- **There's no monitoring, alerting, audit logging or high availability.** Backups are kept
  for 7 days. Key Vault purge protection is off, so someone with enough rights can permanently
  delete secrets straight away instead of waiting out the 7-day soft-delete period.

[Hardening for production](#hardening-for-production) lists what would change for a real
deployment.

## Prerequisites

- [Terraform](https://developer.hashicorp.com/terraform/install) 1.9 or later
- [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), signed in with `az login`
- `psql` 14 or later, needed only once to set up the database (see step 2)
- .NET SDK from [global.json](../global.json), used to build the app for deploys
- A bash shell to run the scripts in [scripts/](scripts/). On Windows, use
  **Git Bash**, which comes with Git for Windows. macOS, Linux, WSL and Azure
  Cloud Shell already have bash.

### What needs Git Bash on Windows

| Step | Shell |
| --- | --- |
| `terraform` and `az` commands | Any shell: PowerShell, Command Prompt or Git Bash |
| `infra/scripts/init-db.sh`, `infra/scripts/deploy-app.sh`, `infra/scripts/create-user.sh` and `infra/scripts/costs.sh` | Git Bash only. They are bash scripts and don't run in PowerShell |

The commands in this README are written for bash. If you use Git Bash for
everything, you can copy them as they are. The tools the scripts call
(`terraform`, `az`, `psql`, `dotnet`) must be on your `PATH` in Git Bash.
Windows installers normally add them, but open a new Git Bash window after
installing so it picks them up.

Terraform creates the resources and two Key Vault role assignments, so the account that runs it
needs two roles on the subscription:

- **Contributor**, to create and delete the resources.
- **Role Based Access Control Administrator**, to create the role assignments. Ideally, add a
  condition to this assignment that lets it grant only *Key Vault Secrets Officer* and *Key Vault
  Secrets User*.

Owner also works, but it's broader than needed. User Access Administrator alone isn't enough: it
can grant roles but can't create resources, and it can grant any role, including Owner.

## 1. Create the infrastructure

Run these from the repo root, in any shell.

1. Copy [terraform.tfvars.example](terraform/terraform.tfvars.example) to
   `infra/terraform/terraform.tfvars` and edit the copy. At minimum, set:
   - `subscription_id`: your Azure subscription ID (`az account show --query id -o tsv`).
   - `allowed_client_ips`: your public IP, so step 2 can reach the database.

   `terraform.tfvars` is gitignored, so it stays on your machine.

2. Choose how users get accounts:
   - **Registration off** (`registration_enabled = false`, the default). This
     needs no email or hCaptcha setup. Key Vault gets a `not-configured`
     placeholder for those secrets, and you create a user in step 4.
   - **Registration on** (`registration_enabled = true`). Visitors sign up on
     the site, which sends a confirmation email through AWS SES and checks
     hCaptcha. Set `from_email` and `hcaptcha_site_key`, and set
     `ses_smtp_endpoint` and `ses_smtp_port` if they differ from the
     defaults. Then supply the three
     secrets `ses_smtp_username`, `ses_smtp_password` and `hcaptcha_secret`
     in one of these ways:
     - Add them to `terraform.tfvars`.
     - Set them as environment variables named `TF_VAR_<name>`, which Terraform
       reads automatically. This keeps them out of any file. In Git Bash:
       `export TF_VAR_hcaptcha_secret=...`

     `terraform plan` stops with an error if registration is on and the site
     key or any of the three secrets is missing.

3. Create everything:

   ```bash
   terraform -chdir=infra/terraform init
   terraform -chdir=infra/terraform apply
   ```

Terraform generates the database passwords and stores them in Key Vault. It
records what it created in a state file, `infra/terraform/terraform.tfstate`.
That file also contains the passwords, so keep it private and don't delete it.
Terraform needs it to update or destroy the environment, and the scripts below
read resource names from it.

## 2. Set up the database (once, in Git Bash)

```bash
bash infra/scripts/init-db.sh
```

Azure Database for PostgreSQL is a managed service, so unlike a Docker container
there is nothing to `exec` into. The script connects to it over the network from
your machine, which is why it needs a local `psql` client and why your IP has to
be in `allowed_client_ips`.

The script creates two roles. `vonta_genta_db_user` owns the schema and
`vonta_genta_app_user` is the role the app logs in as. It then gives the app role
access and runs the [migrations](../DatabaseSetup/migrations) as the owner. You can
run it more than once: it resets the role passwords to the values in Key Vault and
only runs migrations that the database hasn't had.

## 3. Deploy the app (in Git Bash)

```bash
bash infra/scripts/deploy-app.sh
```

The script publishes a Release build, zips it, pushes it with `az webapp deploy`
and prints the site URL. Your local `appsettings*.json` files are removed from
the package, so local secrets never reach Azure.

## 4. Create a user (registration off, in Git Bash)

```bash
bash infra/scripts/create-user.sh
```

The script asks for an email address, a name, a time zone and a password. It
runs the app's `create-user` command on your machine against the Azure
database, using the connection string from Key Vault, so your IP must be in
`allowed_client_ips`. ASP.NET Identity checks the password against its rules and
hashes it, as it does on the Register page. The account's email is marked as
confirmed, so you can sign in straight away. After you sign in, create an org.

## 5. Close the database firewall to your IP

Only `init-db.sh` and `create-user.sh` connect to PostgreSQL from your machine. Once they've run,
set `allowed_client_ips = []` in `terraform.tfvars` and apply again, which removes the `client-*`
firewall rules:

```bash
terraform -chdir=infra/terraform apply
```

The web app still reaches the database through the `AllowAzureServices` rule. If you need to run
either script again later, add your IP back, apply, run the script, and remove the IP again.

## Operating it

- **Logs:** Serilog writes to `/home/LogFiles/vontagenta/`. Run `az webapp log tail -g <rg> -n <app>`
  to stream them, or browse the files in Kudu.
- **Costs:** run `bash infra/scripts/costs.sh` in Git Bash to see month-to-date
  costs by resource group. It calls the Cost Management API, so it's much faster
  than the portal's cost analysis pages. Options include `--by service`,
  `--period last-month`, `--from`/`--to`, `--daily`, `--rg <name>` and
  `--forecast`. Run it with `--help` for the full list. Cost data lags 8–24
  hours, and the API is rate-limited, so the script retries if it gets a 429
  error. Your account needs the Cost Management Reader or Reader role on the
  subscription.
- **Tearing down:** run `terraform -chdir=infra/terraform destroy` from the repo root in any shell.

## Hardening for production

These defaults favour quick, cheap review environments. For production:

- Replace the `AllowAzureServices` firewall rule, which admits any Azure
  tenant's traffic, with VNet integration on the web app and private access
  (delegated subnet and private DNS zone) on PostgreSQL. The plan must be B1 or above.
- Put the Key Vault behind a private endpoint and turn off public network access on
  both the Key Vault and PostgreSQL, so neither can be reached from the internet,
  even by someone with valid credentials.
- Turn on Microsoft Entra ID authentication on PostgreSQL and have the app connect as
  its user-assigned managed identity. Then no database password exists to store,
  leak or rotate, and password authentication can be turned off.
- Don't leave workstation IPs in `allowed_client_ips` (see step 5).
- Send Key Vault audit logs and App Service logs to Log Analytics through diagnostic
  settings, and turn on Microsoft Defender for Cloud.
- Turn on `purge_protection_enabled` on the Key Vault and use a
  zone-redundant PostgreSQL SKU with `high_availability`.
- Move Terraform state to a locked remote backend.
