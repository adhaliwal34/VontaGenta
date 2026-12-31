# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

ASP.NET Core MVC app on .NET 10 (SDK pinned in [global.json](global.json)) with PostgreSQL.

- Build: `dotnet build VontaGenta.sln`
- Run: `dotnet run --project src/VontaGenta/VontaGenta.csproj`
- Tests (xUnit, in [tests/VontaGenta.Tests](tests/VontaGenta.Tests)): `dotnet test VontaGenta.sln`
- Single test: `dotnet test tests/VontaGenta.Tests/VontaGenta.Tests.csproj --filter "FullyQualifiedName~DapperHelperTests"`
- Database tests (xUnit v3, in [tests/VontaGenta.DbTests](tests/VontaGenta.DbTests)) check the row level security policies directly, connected as a non-owner app role. They run as part of `dotnet test` and need the same `PG*` superuser env vars as the browser tests, which they use to create and drop a throwaway database. Without `PGUSER` they're skipped, except in CI (`CI=true`), where they fail. When a table gets RLS, add it to `RlsTables.cs` and its test rows to `TestData.cs`. `RlsSchemaTests` fails until you do.
- Browser acceptance tests (Python, pytest and Selenium, in [tests/VontaGenta.Web.AcceptanceTests](tests/VontaGenta.Web.AcceptanceTests)): `python run_tests.py` from that folder with its `.venv` active. They need the `PGHOST`/`PGPORT`/`PGUSER`/`PGPASSWORD` env vars for a superuser, and they create and drop a throwaway database and build and run their own copy of the app. `dotnet test` doesn't run them. See the folder's README.

- Format check: `dotnet format --verify-no-changes VontaGenta.sln` (run `dotnet format VontaGenta.sln` to fix). Keep it passing.
- CI: [.github/workflows/ci.yml](.github/workflows/ci.yml) runs the build, format check, all the tests and Terraform validation on every pull request and on `main`. Build warnings fail it, and so does changing an existing migration. It uses no secrets, and its actions are pinned to commit SHAs. Keep both that way. It also builds the two container images from the [Dockerfile](Dockerfile) and runs them against a throwaway database. On `main`, once everything else has passed, it publishes them to GitHub's registry, tagged with the commit. The images are public, so `.dockerignore` lets in only what the build needs: never widen it to settings files.
- Reviewer quick start: [infra/terraform](infra/README.md), for someone who tries the project in their own Azure subscription. It must stay quick and simple: Terraform and the Azure CLI only, commands that work in any shell, and no more than the Contributor role unless registration is on. It uses `infra/modules/environment` like the pipeline does, but shares no state, identities or resources with it, so a change to the module affects both. `terraform -chdir=infra/terraform test` checks it offline. It always runs the images in `first_images` in the module's `app.tf`, which nothing updates automatically. After a change to the app or its migrations that a reviewer should see, run Deploy to test and copy the lines from the run's summary. Secrets must use write-only attributes, so that they never reach the state.
- Deployment pipeline: [infra/pipeline](infra/pipeline/README.md), separate from the reviewer quick start in `infra/`. A person with the Owner role applies `infra/pipeline/bootstrap`, never a workflow. `terraform -chdir=infra/pipeline/bootstrap test` checks each identity's roles offline. A change to the role assignments must update the list in `tests/access.tftest.hcl`, and a new role assignment resource must be added to it. Test and production are both `infra/pipeline/environment`, a thin root over `infra/modules/environment`, created and destroyed only by the `change-environment.yml` workflow, which `environments.yml` (by hand and nightly) and `deploy-to-test.yml` call. Anything that uses test must hold the concurrency group `environment-test`, set in the calling workflow only. `deploy-to-test.yml` runs after a merge only if the repo variable `DEPLOY_TO_TEST_AFTER_MERGE` is `true`. `terraform -chdir=infra/pipeline/environment test` checks the module's security settings offline, and a change to PostgreSQL's network rules or the web app's settings must update the lists in `tests/security.tftest.hcl`. `deploy-to-production.yml` runs only by hand, holds the group `environment-production`, and deploys only the image digests in a commit's `test/web` and `test/migrations` statuses, which `test-on-azure.yml` adds. It must never print production's container logs. Both deployments use `.github/actions/deploy-app`, which puts the previous image back if the new version doesn't work. Terraform ignores changes to the app's and the migrations job's images, because deployments choose them. A setting the app reads from Key Vault needs its name in `infra/pipeline/bootstrap/set-secrets.sh` too. The repo and its logs are public: never upload a Terraform plan as an artifact, or pass `vars.AZURE_SUBSCRIPTION_ID` to a step.
- AWS test environment: [infra/aws](infra/aws/README.md), kept separate from Azure and run from a person's own machine, never by a workflow. Read [infra/aws/CLAUDE.md](infra/aws/CLAUDE.md) before changing it or how the app signs in to RDS.

Linting uses the Roslyn analyzers, configured by `AnalysisLevel` and `EnforceCodeStyleInBuild` in [VontaGenta.csproj](src/VontaGenta/VontaGenta.csproj) and by [.editorconfig](.editorconfig). Analyzer findings show up as warnings in `dotnet build`, so check it for new ones. `Migrations` and `Areas/Identity` are marked as generated code and skipped. CA1848 (LoggerMessage delegates) is turned off on purpose. Line endings are LF (`.gitattributes` and `.editorconfig`), apart from `.sln`, `.bat` and `.cmd`, which are CRLF.

Use current C# features (the SDK in `global.json` sets the language version), for example the `field` keyword, collection expressions and primary constructors, unless they make the code harder to read.

### Database migrations

The schema and seed data are the numbered scripts in [DatabaseSetup/migrations](DatabaseSetup/migrations). `dotnet run --project src/VontaGenta.Migrations` applies the ones a database hasn't had, using DbUp. It connects with `VONTA_MIGRATIONS_CONNECTION_STRING`, as the role that owns the tables. Development, the tests, CI and Azure all build the database this way.

In the pipeline's Azure environments it also signs in with a managed identity (`VONTA_MIGRATIONS_CLIENT_ID`) and creates the database and the app's role if they're missing (`VONTA_MIGRATIONS_APP_OBJECT_ID`, in `FirstTimeSetup.cs`). The role's rights there must match `DatabaseSetup/02-app-user.sql`.

- Change the schema by adding the next script, named like `0003_add_client_notes.sql`. Never edit, rename or delete one that's on `main`, because databases that have run it won't get the change. CI fails if you do. To fix a mistake, add another script.
- Don't put `BEGIN` or `COMMIT` in a script. Each one runs in its own transaction.
- Migrations run before the new version of the app is deployed, so each must also work with the version that's already running. For example, to rename a column, add the new one first and drop the old one in a later release.
- Row level security doesn't apply to the owner, so a script that changes data affects the rows of every org.
- The app role gets access to new tables in `public` automatically, through default privileges. The record of the scripts that have run is in the `migrations` schema, which the app role can't use. Never give the app the owner's login.

## Architecture

The web app is in `src/VontaGenta`, the migration runner in `src/VontaGenta.Migrations`, the xUnit tests in `tests/VontaGenta.Tests` and the browser tests in `tests/VontaGenta.Web.AcceptanceTests`. Paths below are relative to `src/VontaGenta`.

Layering: `Controllers` → `Services` → `Data` (repos) → PostgreSQL. Each feature (Clients, Projects, CostEntries, Revenues, Timesheets, Orgs, ...) has a file set in each layer, plus `Models/<Feature>` (view models), `Mapping/<Feature>Mappings.cs` (manual extension-method mapping, no AutoMapper) and `DependencyInjection/<Feature>ServicesExtensions.cs`. A new feature must be registered with an `Add<Feature>Services()` call in [Program.cs](src/VontaGenta/Program.cs).

### Data access: Dapper, not EF, for app data
- Entity Framework (`ApplicationDbContext`) is used only for ASP.NET Identity (`AppUser`, roles), Identity UI under `Areas/Identity`, and the Data Protection keys.
- Every connection comes from the one `NpgsqlDataSource` that `AddDatabaseServices` registers (`AddAwsDatabaseServices` on AWS). Don't create an `NpgsqlConnection` from the connection string: in Azure that has no password, because the data source signs in as the managed identity in `Database:ManagedIdentityClientId`.
- All domain queries are raw SQL through Dapper over an `NpgsqlConnection` held by `UnitOfWork` ([Data/UnitofWork.cs](src/VontaGenta/Data/UnitofWork.cs)). SQL uses lowercase Postgres table and column names (`clients`, `aspnetusers`, `userorgs`).
- The user on an entity, such as `Project.User`, is an `ApplicationUser`, not the Identity `AppUser`. Select only the user columns that are needed, never `aspnetusers.*` or `*` with a join to it, which would load password hashes.
- Repos derive from `RepoBase`, which exposes `Connection` and `Transaction` from the unit of work. `IUnitOfWork` and the repo interfaces don't refer to Npgsql, so keep it out of them. Services reach repos only through `IUnitOfWork` (for example `_unitOfWork.Clients`). Repos are created lazily inside `UnitOfWork`, not by dependency injection. Adding a repo means editing `IUnitOfWork` and `UnitOfWork` (field, property and lazy initialiser).
- Services open transactions explicitly (`BeginTransactionAsync` / `CommitAsync` / `RollbackAsync`), for reads as well as writes on feature tables, because RLS needs the active org set in the transaction (see below). Roll back with `CancellationToken.None`, so the rollback in a `catch` block can't throw and hide the original error when the request is cancelled.
- `Helpers/DapperHelper.cs` builds bulk-insert SQL.
- `Program.cs` sets `Npgsql.EnableLegacyTimestampBehavior`. Keep it when touching date/time code.

### Authorisation: row level security on the active org
- The app connects as `vonta_genta_app_user`, which doesn't own the tables, so Postgres row level security (RLS) applies. Every feature table (`clients`, `projects`, `costcategories`, `costentries`, `revenues`, `timesheets`) has an `orgid` column and an `org_member` policy that only matches rows whose `orgid` equals the `app.orgid` setting. `orgs`, `userorgs`, `userorgroles` and `orginvites` have no RLS. They hold memberships and roles, and are used to work out the active org and what the user can do in it.
- The `[LoadCurrentUser]` filter on `BaseController` loads the logged-in user and their time zone before each action, as `BaseController.CurrentUser`. It runs first, and covers the actions with `[AllowNoActiveOrg]` too. Someone whose account has been deleted is logged out and sent to the login page. `CurrentUser` is an `ApplicationUser`, which has no login details. `AppUser` is the Identity account, for `UserManager` and `SignInManager`.
- The `[RequireActiveOrg]` filter (`Filters/RequireActiveOrgAttribute.cs`), applied at controller level, loads the user's active org before each action and exposes it as `BaseController.ActiveOrg`. It redirects to `Orgs/Index?error=1` when there's no active org. Actions that must work without one opt out with `[AllowNoActiveOrg]` and go on the allow-list in `RequireActiveOrgTests`, which fails for any action that is neither covered nor listed. Controllers pass `ActiveOrg.ID` to every service method, and the service does its work inside `_unitOfWork.BeginTransactionAsync(activeOrgId, …)`, which sets `app.orgid` for that transaction only. Outside such a transaction a feature table returns no rows.
- Repo SQL doesn't join `userorgs` to check membership, because RLS does the org filtering. A row in another org is simply missing, and services report it as "Error: Not found".
- Inserts are written as `INSERT … SELECT … FROM <parent> WHERE <parent>.id = @ParentID`, so a parent in another org is invisible and nothing is inserted (the repo returns 0). Composite FKs such as `(projectid, orgid) → projects (id, orgid)` stop an update from pointing a row at another org's parent.
- Creator-only rules are checked in services by comparing the stored row's `AppUserID` with the current user. Only the creator can update or delete projects, cost entries and timesheets. Any org member can update or delete clients. The timesheets list shows only the user's own rows. Revenues have no creator-only rule (see the finance role below).
- Each org has exactly one admin, in `orgs.adminuserid` (`orgs.appuserid` is the creator). This is separate from the site-wide `Administrator` Identity role. Only the org admin can edit or delete the org, send invites, hand the role to another member (`Orgs/ChangeAdmin`), and create, update or delete cost categories. Other members can view cost categories. Check it with `Org.IsAdmin(userId)`: in the service, which is what enforces it, and in the controller, to refuse the pages and hide the links. Refused members get "Error: Action not allowed".
- The composite FK `(adminuserid, id) → userorgs (appuserid, orgid)` makes sure the admin is a member. It's deferred, so a violation is thrown by `CommitAsync`, not by the statement. Insert an org and its first `userorgs` row in the same transaction. The admin can't leave until they've handed the role over.
- `userorgroles` holds the roles members have in an org, one row per member, org and role. The values are in `Entities/OrgRoles.cs`, and the table's CHECK constraint must allow each one. `finance` is the only role so far. The FK to `userorgs` means only members can hold a role, and leaving the org removes it. The org admin has the rights of every role without a row, so check a role with `UserOrgRoles.HasRoleOrIsAdmin`. The admin chooses the finance members on `Orgs/FinanceMembers`.
- Only finance members and the org admin can use revenues, and they can view, create, update and delete every revenue in the org. Updating one never changes its creator. The `[RequireFinance]` filter on `RevenuesController` runs after `[RequireActiveOrg]`, which sets `BaseController.HasFinanceAccess`, and sends anyone else to the orgs page with "Error: Action not allowed". `RevenuesService` checks again inside the transaction, which is what enforces it. The layout hides the Revenues link when `HasFinanceAccess` is false, but still shows it on pages that don't load the active org.
- A new feature table gets the same `orgid`, policy and composite FKs, and must be added to the database tests (see Commands).

### Services return DTOs, not exceptions
Services return per-operation DTOs (`Services/<Feature>/*DTOs.cs`) with an `AppError` string, an `AppErrorList` of validation errors and an `IsSuccess` property, which is false when either is set. Controllers surface them through `BaseController.SetError` / `SetStatus` (TempData).

Repos have no try/catch, so every exception reaches the caller. A repo returning null means only "no such row", and 0 only "no rows affected". Services handle the errors:
- `BeginTransactionAsync` goes inside the `try`.
- Catch in this order: `OperationCanceledException when (ct.IsCancellationRequested)` (roll back and rethrow, without logging), then expected errors as `DbException` with a `when` filter that compares `SqlState` with the codes in `Services/SqlStates.cs` (`LogWarning` and a specific message), then `Exception` (`LogError` and a generic message). Never show the user raw exception text. Services don't refer to Npgsql, so don't catch `PostgresException`.
- Log before rolling back, so a failed rollback can't hide the original error.
- A delete blocked by `ON DELETE RESTRICT` gives `RestrictViolation` on Postgres 18 and `ForeignKeyViolation` on older versions, so catch both. Inserts and updates with a missing parent give `ForeignKeyViolation`.
- `ApplicationUsersService.GetAppUserAndRelatedFields`, `UserOrgsService.GetActiveOrg`, `OrgsService.GetOrgs` and `TimeZoneListService.GetTimeZones` have no catch on purpose. Their errors go to the error page, which doesn't need the database. The `create-user` command catches time zone errors itself.

### Other notes
- The Data Protection keys, which protect login cookies, form tokens and emailed links, are in the `dataprotectionkeys` table, so that a restarted container doesn't log everyone out. They aren't encrypted. Never show or log that table.
- `/health/live` says the app is running and `/health/ready` says it can also read the database. Both are public, so they show only `Healthy` or `Unhealthy`.
- Serilog writes to `logs/` and is configured in `appsettings.json`.
- Select lists for views are built by `ViewHelpers/SelectListHelpers.cs` via the `IHas*SelectLists` interfaces in `Models/Interfaces`.
- Registration is gated by the `RegistrationEnabled` setting, and hCaptcha and AWS SES email are wired in via the `Hcaptcha` and `Emails` services.
- `create-user` adds one user from console answers, and is also used by the browser tests and, inside the app's container, in the Azure environments. `create-dev-users` adds the users in the `DevUsers` configuration list with their orgs, for local development only, and refuses to run outside the Development environment. `DevUsersService` adds members without an invite or an admin check, so don't call it from a controller.
- `appsettings.*` is gitignored and holds the local DB connection string, AWS SES credentials and the hCaptcha secret. A fresh clone has no config, so you must create it yourself. Keep secrets out of tracked files.

## Commits

- Make one logical change per commit. Don't mix refactors with behaviour changes.
- Keep diffs small enough for a reviewer to read in a few minutes. Split larger work into a series of commits with clear messages.
- `main` must always build and run without errors.
- Treat every branch except `main` as work-in-progress.
- On work-in-progress branches that aren't ready to merge, a commit may leave the app partly broken. For example, adding row-level security to `clients` may break `projects` until that feature is updated too. Everything must work again before the branch is merged into `main`.
- When a commit knowingly breaks something, say what in the commit message.
