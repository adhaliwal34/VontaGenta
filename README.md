# VontaGenta

A multi-organisation project and finance tracker built with ASP.NET Core MVC (.NET 10) and PostgreSQL. It tracks clients, projects, cost entries, revenues and timesheets, and users only see data for the organisations they belong to.

## Tech stack

- ASP.NET Core MVC on .NET 10
- PostgreSQL with Dapper for application data
- Entity Framework Core and ASP.NET Identity for users and roles only
- Serilog for logging, AWS SES for email, hCaptcha for sign-up protection

## Architecture

`Controllers` → `Services` → `Data` (repositories) → PostgreSQL.

- Each feature has a file set in every layer, with manual extension-method mapping (no AutoMapper).
- Services return result DTOs with an `IsSuccess` flag and an `Error` string instead of throwing.
- Authorisation checks live in the data layer as SQL `userorgs` membership checks.

See [CLAUDE.md](CLAUDE.md) for a fuller description.

## Getting started

Prerequisites: the .NET SDK pinned in [global.json](global.json) and PostgreSQL.

1. Set up Postgres (an example is given below).
2. Create the tables and seed data by running the migrations, from the repo root in PowerShell:

   ```powershell
   $env:VONTA_MIGRATIONS_CONNECTION_STRING = "Host=<host>;Database=vonta_genta_db;Username=vonta_genta_db_user;Password=<VONTA_DB_USER_PASSWORD>"
   dotnet run --project src/VontaGenta.Migrations
   ```

   This connects as `vonta_genta_db_user`, which owns the tables. The app uses `vonta_genta_app_user`, which doesn't, so don't put this connection string in the app's settings. Run the command again whenever `DatabaseSetup/migrations` has new scripts. It only runs the ones the database hasn't had.
3. Copy `src/VontaGenta/appsettings.example.json` to `src/VontaGenta/appsettings.json` (and `appsettings.Development.json` if you want) and fill in your connection string (using the `vonta_genta_app_user` and its password), AWS SES credentials and hCaptcha site key and secret. These files are gitignored, so keep secrets out of tracked files.
4. Run the app:

   ```bash
   dotnet run --project src/VontaGenta/VontaGenta.csproj
   ```

Registration is controlled by the `RegistrationEnabled` setting. No user is registered on initial start up.

With registration off, you don't need the `AWS` or `Hcaptcha` settings. Create a user from the command line instead:

   ```bash
   dotnet run --project src/VontaGenta/VontaGenta.csproj -- create-user
   ```

The command asks for an email address, a name, a time zone and a password, then adds a user with a confirmed email address to the database in `ConnectionStrings:ApplicationDbContext`. ASP.NET Identity hashes the password, as it does on the Register page. Sign in, then create an org.

For local development, you can create several users and their orgs in one go. Add a `DevUsers` list to `src/VontaGenta/appsettings.Development.json`:

   ```json
   "DevUsers": [
     {
       "Email": "admin@example.com",
       "FirstNames": "Ada",
       "LastName": "Admin",
       "Password": "your-dev-password",
       "TimeZone": "Europe/London",
       "Org": "Dev Org"
     },
     {
       "Email": "finance@example.com",
       "FirstNames": "Fin",
       "LastName": "Member",
       "Password": "your-dev-password",
       "Org": "Dev Org",
       "Finance": true
     }
   ]
   ```

Then run:

   ```bash
   dotnet run --project src/VontaGenta/VontaGenta.csproj -- create-dev-users
   ```

- Every user needs `Email`, `FirstNames`, `LastName` and `Password`. Passwords must have at least six characters, with an upper case letter, a lower case letter, a digit and a symbol. Don't use a password you use anywhere else, because the file isn't encrypted.
- `TimeZone` is an IANA ID, and is `Europe/London` if you leave it out.
- The first user listed for a new `Org` creates it and becomes its admin, and the others join as members. Without an `Org`, the user isn't in any org.
- `"Finance": true` gives the user the finance role when they join. The org's admin doesn't need it.
- Users, orgs and memberships that already exist aren't changed, so you can add to the list and run the command again.
- If any entry isn't valid, the command lists the problems and changes nothing.

Keep the list in that one file. .NET merges lists from different settings files by position, which would mix up the users.

The command only runs in the Development environment, which `dotnet run` uses by default.

### Example Postgres setup

These are the steps for creating a Postgres DB in a docker container in a Ubuntu VM that is run using VirtualBox and Vagrant. Any working Postgres instance will do. This is the setup AJ uses.

1. Copy the file `DatabaseSetup/.env.example` to `DatabaseSetup/.env` and add your chosen passwords.
2. Map the folder `DatabaseSetup` to the folder `/vonta-db-setup` in the VM by adding these lines to the Vagrantfile

   ```ruby
   Vagrant.configure("2") do |config|
     # ... existing config ...
     config.vm.synced_folder "<path to folder>/DatabaseSetup",
                             "/vonta-db-setup"
   end
   ```

3. Start the VM by changing directory to the folder with the Vagrantfile and using `vagrant up`.
4. SSH to the VM using `vagrant ssh`
5. Create a docker volume so that data is retained after container shutdown and restart: `sudo docker volume create pg_data`
6. Start the container:

   ```bash
   sudo docker run --name vonta_postgres --env-file /vonta-db-setup/.env \
     -v /vonta-db-setup/01-init-db.sql:/docker-entrypoint-initdb.d/01-init-db.sql:ro \
     -v /vonta-db-setup/02-app-user.sql:/docker-entrypoint-initdb.d/02-app-user.sql:ro \
     -v pg_data:/var/lib/postgresql \
     -p 5432:5432 --restart always -d postgres:18
   ```

The `-p 5432:5432` option exposes Postgres to all the VM's network interfaces. Restrict access with a firewall rule or bind to a specific IP if the VM is reachable beyond your machine.

7. Run `sudo docker logs vonta_postgres | grep "PostgreSQL init process complete"` and look for the line "PostgreSQL init process complete". If the line is missing, check the rest of the output from `sudo docker logs vonta_postgres` and fix any errors raised. Then run the rebuild script from "Example of starting with a clean Postgres db", which deletes the container and volume and starts again.

8. Continue from step 2 of the "Getting started" section above.

### Example of starting with a clean Postgres db

If you already have a Postgres db set up as described in the "Example Postgres setup" section and you want a fresh db, follow these instructions. You don't need to for a schema change, because the migrations update the db you have. These steps drop all data, including users and orgs.

1. Start the VM using `vagrant up`
2. SSH to the VM using `vagrant ssh`
3. Run the rebuild script. It asks before deleting anything (pass `--yes` to skip the question), recreates the container with an empty database and its roles, and waits for the init scripts to finish:

   ```bash
   sudo bash /vonta-db-setup/rebuild-dev-db.sh
   ```

   Then run the migrations and create your users again with the `create-dev-users` or `create-user` command, as in the "Getting started" section.

To do the same by hand instead of step 3:

1. Execute the following lines to stop the existing docker container, delete it, and delete the volume

   ```bash
   sudo docker stop vonta_postgres
   sudo docker rm vonta_postgres
   sudo docker volume rm pg_data
   ```
2. Continue from step 5 of the "Example Postgres setup" section.

## Tests

The xUnit tests are in [tests/VontaGenta.Tests](tests/VontaGenta.Tests):

   ```bash
   dotnet test VontaGenta.sln
   ```

The same command runs the database tests in [tests/VontaGenta.DbTests](tests/VontaGenta.DbTests), which check the row level security policies. They need the `PGHOST`, `PGPORT`, `PGUSER` and `PGPASSWORD` environment variables for a PostgreSQL superuser, and are skipped without `PGUSER`. The browser tests are described in [their own README](tests/VontaGenta.Web.AcceptanceTests/README.md).

[GitHub Actions](.github/workflows/ci.yml) runs all of these on every pull request and on `main`, along with a format check and Terraform validation. It treats build warnings as errors and fails if the database tests can't run.

## Deploying to Azure

To try the app in your own Azure subscription, follow [infra/](infra/README.md). It uses Terraform to
create a temporary copy on Azure Container Apps, with a private PostgreSQL database, and runs the
images that CI publishes. You need only Terraform and the Azure CLI.

A separate deployment pipeline, with GitHub Actions, test and production environments and no stored
Azure credentials, is being built in [infra/pipeline/](infra/pipeline/README.md).

[infra/aws/](infra/aws/README.md) creates a test environment on AWS from your own machine. It's separate,
and Azure doesn't depend on it.

## Licence

Licensed under the [Apache License, Version 2.0](LICENSE). Copyright 2026 Ajit Singh Dhaliwal.

Apache-2.0 grants no trademark rights, so please don't use the name "VontaGenta" for forks.

## How this was built

The initial code was written by AJ Dhaliwal and represents years of his work and study in the field of Project Management software. This repo was created as a portfolio project and an opportunity to experiment with AI-Assisted coding. Commits that include AI assistance carry a `Co-Authored-By` trailer.

## Third-party software

Dependencies keep their own licences. Vendored front-end libraries under `wwwroot/lib` ship with their licence files.
