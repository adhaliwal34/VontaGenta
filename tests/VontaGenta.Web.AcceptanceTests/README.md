# VontaGenta.Web.AcceptanceTests

Browser-based acceptance tests for the VontaGenta web app. They use pytest and Selenium. The tests log in through the real UI, open pages and check what appears, and POST to actions to check how they respond.

Each run creates its own PostgreSQL database, starts its own copy of the app against it, creates the test users and data, runs the tests, then stops the app and drops the database. Nothing needs to exist beforehand apart from a PostgreSQL server. The app is built from the repo this folder is in, and nothing in the repo is changed apart from the gitignored folders listed at the end.

## Requirements

- Python 3.13 (3.11 or later should work), with the packages in [requirements.txt](requirements.txt) installed in a virtual environment. pytest 9 is the first version that reads `pytest.toml`.
- Firefox, Chrome or Edge. `webdriver-manager` downloads the matching driver on the first run. To use a Chrome driver that's already installed, set `SE_CHROMEDRIVER` to its path.
- The .NET SDK that VontaGenta needs (see `global.json` at the repo root)
- The ASP.NET Core HTTPS development certificate (`dotnet dev-certs https`), unless your settings give the `Https` endpoint its own.
- Optionally, `src/VontaGenta/appsettings.Development.json`. If it exists, the app runs with its settings, except for the ones the tests replace, such as the connection string and the address it listens on. Without any `appsettings` files the tests should still run, but the app logs nothing unless you set Serilog up with environment variables, as [the CI workflow](../../.github/workflows/ci.yml) does.
- A running PostgreSQL server and a superuser login for it, such as `postgres`. Use a server meant for development or testing.

Create a virtual environment in `.venv` (gitignored) in this folder and install the packages into it. In PowerShell, from this folder:

```powershell
py -3.13 -m venv .venv
.venv\Scripts\Activate.ps1
python -m pip install -r requirements.txt
```

The commands below assume the environment is activated. Check that `python` comes from `.venv` (`python -c "import sys; print(sys.executable)"`). The `py` launcher uses whatever `VIRTUAL_ENV` points to, so a terminal that inherited another environment (for example MozillaBuild's `mach` venv) would install there instead.

## Configuration

The PostgreSQL server comes from environment variables:

| Variable | Used for |
| --- | --- |
| `PGHOST`, `PGPORT`, `PGUSER`, `PGPASSWORD` | The PostgreSQL server and superuser. These are the standard libpq variables, so `psql` uses them too. `PGHOST` defaults to `localhost` and `PGPORT` to `5432`. |

PowerShell, for the current session:

```powershell
$env:PGHOST = "..."
$env:PGPORT = "5432"
$env:PGUSER = "postgres"
$env:PGPASSWORD = "..."
```

`setx NAME "value"` keeps a value for new terminals, but stores it in plain text in the registry. For the password, a [`pgpass.conf`](https://www.postgresql.org/docs/current/libpq-pgpass.html) file is an alternative.

## What a run does

The fixtures in [conftest.py](conftest.py) set everything up the first time a test needs a browser. The code is in [app_under_test.py](app_under_test.py) and [db_data_management.py](db_data_management.py).

1. **Build.** Builds `src/VontaGenta` into `.app-build/` in this folder, so the build doesn't clash with a copy of the app you're running from its normal `bin` folder.
2. **Database.** As the superuser, creates a database named `vonta_test_<timestamp>_<random>` and a role that owns it, `vonta_test_owner_<same suffix>`. Builds `src/VontaGenta.Migrations` into `.migrations-build/` and runs it as that role, which applies the scripts in `DatabaseSetup/migrations`. Also creates a login role for the app, `vonta_test_app_<same suffix>`, with a random password and the same grants as `DatabaseSetup/02-app-user.sql`. The app connects as this role. It isn't a superuser and doesn't own the tables, so row level security applies as it does in production.
3. **App.** Starts the built app with `ASPNETCORE_ENVIRONMENT=Development`. It runs in an empty temporary folder, so its file log doesn't add the test run's errors to `src/VontaGenta/logs/`, and `ASPNETCORE_CONTENTROOT` points it at the project folder for `appsettings*.json` and `wwwroot`. Two more settings are passed as environment variables of the app process, which override `appsettings*.json`:
   - `ConnectionStrings__ApplicationDbContext`: the throwaway database and role
   - `Kestrel__Endpoints__Https__Url`: `https://127.0.0.1:<free port>`, so it doesn't clash with another running copy. If your settings define the `Https` endpoint, it keeps its certificate. Otherwise the ASP.NET development certificate is used. The certificate won't match `127.0.0.1`, so the browsers are set to accept it.

   The app's output, which at the `Warning` log level is just its warnings and errors, goes to `reports/app_<timestamp>.log`. If the app started and logged nothing, the file is deleted when the run ends.
4. **Users.** Generates an email and random password for a normal user and an admin, and creates them with the app's `create-user` command. Gives the admin the `Administrator` role.
5. **Data.** Creates an active org for each user (the admin needs one to open `/Admin`). In the normal user's org, inserts a client, project, cost category, cost entry, revenue and timesheet. Amounts use the `GBP` currency, looked up by code.
6. **Tests.** Each browser logs in once with its generated credentials.
7. **Clean up.** When the session ends, logs out, closes the browsers, stops the app, and drops the database and its roles. This happens even when tests fail.

The records get IDs from the database. The `seeded_data` fixture returns them in a `SeededData` object (`client_id`, `project_id`, `timesheet_id` and so on), and the tests build their URLs from it. Paths in [active_org_required_links.json](active_org_required_links.json) use placeholders such as `{client_id}` for the same IDs.

Before creating anything, the run checks that it can log in to the server as a superuser. If it can't, it stops straight away with a message saying what to check, and `run_tests.py` exits with code 4 (pytest's usage error). The connection attempt times out after 10 seconds.

If a run is killed before it cleans up, a database and its roles can be left behind. Remove them with:

```sql
SELECT 'DROP DATABASE "' || datname || '" WITH (FORCE);' FROM pg_database WHERE datname LIKE 'vonta\_test\_%';
SELECT 'DROP ROLE "' || rolname || '";' FROM pg_roles WHERE rolname LIKE 'vonta\_test\_%';
```

Run the statements these produce, databases first.

## Test files

| File | What it covers | Marker |
| --- | --- | --- |
| [test_00_no_active_organisation.py](test_00_no_active_organisation.py) | Behaviour when a user has no active org, for both users. Pages in [active_org_required_links.json](active_org_required_links.json) must redirect to `/Orgs` with a warning. Pages in [active_org_not_required_links.json](active_org_not_required_links.json) must load normally. Also checks the org details page and access to `/Admin`. Each class deactivates both users' orgs and reactivates them when it finishes. | `requiresDb`, `activeOrgTest` |
| [test_00_timesheet_pages.py](test_00_timesheet_pages.py) | Timesheets as a normal user: nav link; list, create, edit and details pages; create, edit and delete through the UI | `requiresDb` |
| [test_05_health_pages.py](test_05_health_pages.py) | `/health/live` and `/health/ready` report `Healthy` without a login | `requiresDb` |
| [test_10_revenue_pages.py](test_10_revenue_pages.py) | Revenues: the same checks as timesheets, plus row level security and the finance rule. The user mustn't see or change a revenue in another org they belong to, or point one of their own at that org's project. The org's admin and finance members can use every revenue in the active org, and editing one keeps its creator. Any other member is refused, even for a revenue they created, and the nav link is hidden from them. | `requiresDb` |
| [test_20_project_pages.py](test_20_project_pages.py) | Projects: the same checks as timesheets, plus row level security and the creator-only rule. A module fixture adds a second org that the user belongs to but hasn't made active, with its own client and project, and a project in the user's active org created by the admin. It removes them when the module finishes. The user mustn't see the other org's project in the list or open its details, edit or delete pages, and POSTs to edit or delete it must leave it unchanged. The admin's project is listed, but the user can't edit or delete it. A project with other data can't be deleted, and one with a missing client can't be saved. | `requiresDb` |
| [test_25_cost_category_pages.py](test_25_cost_category_pages.py) | Cost categories: the same checks as timesheets, plus row level security. The user mustn't see or change a cost category in another org they belong to. As the admin of their active org, they can edit and delete one created by someone else. When another member is the org's admin, they can view its cost categories but not create, edit or delete them. A cost category with a cost entry can't be deleted. | `requiresDb` |
| [test_30_cost_entry_pages.py](test_30_cost_entry_pages.py) | Cost entries: the same checks as timesheets, plus row level security and the creator-only rule. The user mustn't see or change a cost entry in another org they belong to, or point one of their own at that org's project or category. The admin's cost entry in the active org is listed, but the user can't edit or delete it. A cost entry with a missing project, category or currency can't be saved. | `requiresDb` |
| [test_50_org_delete_pages.py](test_50_org_delete_pages.py) | Deleting an org also deletes its unanswered invites. An org that still has a client isn't deleted, and keeps its invite and membership. | `requiresDb` |
| [test_55_org_admin_pages.py](test_55_org_admin_pages.py) | Org admin rules, in an org the normal user created but the admin user is the admin of. The normal user can't edit or delete it or send invites, through the pages or by POST, but can leave. The admin user can edit and delete it, but can't leave until they've made another member the admin, which moves the rights to that member. Someone outside the org can't be made its admin. Only the admin can see the finance members page, and give a member the finance role or take it away. | `requiresDb` |
| [test_70_redirects_if_no_active_org_on_post_actions.py](test_70_redirects_if_no_active_org_on_post_actions.py) | With the normal user's orgs deactivated, POSTs to each action that needs an active org (create, edit and delete for each feature, plus the org edit, delete, invite, change admin, finance member and leave actions) and checks it redirects to `/Orgs?error=1`. The POST is sent from the logged-in browser with `fetch`, carrying only the antiforgery token from the page's logout form. `SetActiveOrg`, `Orgs/Create` and `AcceptInvite` aren't checked, as they must work without an active org. | `requiresDb`, `activeOrgRedirectOnPostTest` |
| [test_80_client_pages.py](test_80_client_pages.py) | Clients: the same checks as timesheets. Delete is checked for a client with no projects, one with a project, which must be kept, and one in another org the user belongs to, which must be kept and reported as not found. | `requiresDb` |
| [test_90_admin_pages.py](test_90_admin_pages.py) | Admin nav link and admin dashboard as the admin user | `requiresDb` |
| [test_97_deleted_account.py](test_97_deleted_account.py) | Someone whose account is deleted while they're logged in is logged out and sent to the login page, on a page that needs an active org and one that doesn't. Uses HTTP requests instead of a browser. | `requiresDb` |

The markers are registered in [pytest.toml](pytest.toml), which also turns on `--strict-markers`.

## Running the tests

### Using `run_tests.py`

```sh
python run_tests.py                                  # every test, Firefox
python run_tests.py --browser chrome                 # chrome | firefox | edge
python run_tests.py --headed                         # show the browser windows
python run_tests.py -m "not activeOrgTest"           # any pytest marker expression
python run_tests.py -m activeOrgRedirectOnPostTest   # POST redirect checks only
```

The browsers run headless, so no windows open or take the focus. Use `--headed` to watch or debug a test.

The script runs pytest quietly. It writes a self-contained HTML report to `reports/report_<timestamp>_<browser>.html` and exits with pytest's exit code. It can be run from any folder.

### Using pytest directly

```sh
python -m pytest --browser firefox --html reports/report.html --self-contained-html
python -m pytest test_10_revenue_pages.py --headed
python -m pytest -k test_client_edit_page_loads_correctly_for_logged_in_user
```

### Running order and side effects

- Within a file, the create, edit and delete tests depend on each other. Run each file in full, in file order.
- Each test session starts two browser sessions, one per user. Each logs in once and logs out when the session ends.

## Other folders

- `reports/`: HTML reports and app logs (gitignored)
- `.app-build/` and `.migrations-build/`: the builds of the app and the migration runner used by the tests (gitignored)
- `.venv/`: the Python virtual environment (gitignored)
