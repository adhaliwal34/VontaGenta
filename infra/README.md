# Deploying VontaGenta to Azure

This folder sets up a complete VontaGenta environment on Azure and deploys the
app to it.

| Resource | Purpose |
| --- | --- |
| Resource group `rg-<name>-<env>` | Holds everything; delete it to remove the environment |
| App Service plan (Linux, B1) and Web App (.NET 10) | Runs the app, HTTPS only, system-assigned identity |
| PostgreSQL Flexible Server (B1ms, v16) and `vonta_genta_db` | App database |
| Key Vault (RBAC) | DB passwords, connection string, SES and hCaptcha secrets |

The web app never sees a secret in plain text. Its app settings are
[Key Vault references](https://learn.microsoft.com/azure/app-service/app-service-key-vault-references)
such as `ConnectionStrings__ApplicationDbContext = @Microsoft.KeyVault(...)`.
They override the same keys that `appsettings.json` uses locally.

At the default SKUs in UK South, the environment costs roughly £24–28 a month. Destroy it when
you're done.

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

Your Azure account must be able to create role assignments on the resource group, which needs the
Owner role or User Access Administrator.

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
`vonta_genta_app_user` is the role the app logs in as. It then loads
[DatabaseSetup](../DatabaseSetup) and gives the app role access. You can run it
more than once: if the schema is already loaded, it skips the load and resets the
role passwords to the values in Key Vault.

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
- Turn on `purge_protection_enabled` on the Key Vault and use a
  zone-redundant PostgreSQL SKU with `high_availability`.
- Move Terraform state to a locked remote backend.
