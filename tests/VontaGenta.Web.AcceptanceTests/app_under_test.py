"""A throwaway database and app instance for one test run.

The database is created on the PostgreSQL server named in the standard libpq
environment variables (PGHOST, PGPORT, PGUSER, PGPASSWORD), loaded with
VontaGenta's schema and seed data, and dropped at the end of the run. The app
is built from the VontaGenta repo this folder sits in and started against it
on a free local port.
"""

import os
import secrets
import socket
import ssl
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
from contextlib import contextmanager
from dataclasses import dataclass
from datetime import datetime
from pathlib import Path

import psycopg
from psycopg import sql

TESTS_DIR = Path(__file__).resolve().parent
REPO_ROOT = TESTS_DIR.parents[1]
BUILD_DIR = TESTS_DIR / ".app-build"
NAME_PREFIX = "vonta_test_"
APP_START_TIMEOUT_SECONDS = 120


def require_env(name):
    value = os.getenv(name)
    if not value:
        raise RuntimeError(f"Environment variable {name} must be set.")
    return value


def project_dir():
    return REPO_ROOT / "src" / "VontaGenta"


def app_working_dir():
    """An empty folder to run the app in, deleted afterwards.

    The app's file log has a relative path, so running it from the project
    folder would add the test run's errors to your own logs/ folder. The
    content root is set to the project folder instead, in app_environment().
    """
    return tempfile.TemporaryDirectory(prefix=NAME_PREFIX, ignore_cleanup_errors=True)


@dataclass(frozen=True)
class ThrowawayDatabase:
    """A database created for one run, and the login role the app uses for it."""
    name: str
    app_role: str
    app_password: str

    def app_connection_string(self):
        host = os.getenv("PGHOST", "localhost")
        port = os.getenv("PGPORT", "5432")
        return (f"Host={host};Port={port};Database={self.name};"
                f"Username={self.app_role};Password={self.app_password}")


CONNECT_TIMEOUT_SECONDS = 10


class ServerUnavailable(Exception):
    """The PostgreSQL server can't be reached or won't accept the login."""


def admin_connect(dbname="postgres"):
    """Connects as the PGUSER superuser. Host, port, user and password come from the PG* variables."""
    return psycopg.connect(dbname=dbname, autocommit=True, connect_timeout=CONNECT_TIMEOUT_SECONDS)


def check_server():
    """Raises ServerUnavailable, with a message saying what to check, if the server can't be used."""
    host = os.getenv("PGHOST", "localhost")
    port = os.getenv("PGPORT", "5432")
    user = os.getenv("PGUSER", "<not set>")
    try:
        with admin_connect() as conn:
            is_superuser = conn.execute("SELECT rolsuper FROM pg_roles WHERE rolname = current_user").fetchone()[0]
    except psycopg.OperationalError as error:
        raise ServerUnavailable(
            f"Can't connect to PostgreSQL at {host}:{port} as {user}.\n"
            f"{str(error).strip()}\n"
            "Check that the server is running and that PGHOST, PGPORT, PGUSER and PGPASSWORD are set."
        ) from error
    if not is_superuser:
        raise ServerUnavailable(
            f"{user} isn't a superuser on {host}:{port}. The tests need one to create and drop "
            "databases and roles. Set PGUSER to a superuser such as postgres."
        )


def create_throwaway_database():
    """Creates a database with the schema and seed data, plus a login role for the app.

    The app role gets the same grants as DatabaseSetup/03-app-user.sql. It
    doesn't own the tables and isn't a superuser, so row level security applies
    to it as it does in production.
    """
    suffix = f"{datetime.now():%Y%m%d_%H%M%S}_{secrets.token_hex(3)}"
    db = ThrowawayDatabase(
        name=f"{NAME_PREFIX}{suffix}",
        app_role=f"{NAME_PREFIX}app_{suffix}",
        app_password=secrets.token_urlsafe(24),
    )
    db_name = sql.Identifier(db.name)
    role = sql.Identifier(db.app_role)
    migrations_dir = REPO_ROOT / "DatabaseSetup" / "migrations"

    try:
        with admin_connect() as conn:
            conn.execute(sql.SQL("CREATE DATABASE {} WITH ENCODING 'UTF8'").format(db_name))
            conn.execute(sql.SQL("CREATE ROLE {} LOGIN PASSWORD {}").format(role, sql.Literal(db.app_password)))
            conn.execute(sql.SQL("GRANT CONNECT ON DATABASE {} TO {}").format(db_name, role))

        with admin_connect(db.name) as conn:
            for script in ("0001_initial_schema.sql", "0002_seed_data.sql"):
                conn.execute((migrations_dir / script).read_text(encoding="utf-8"))

            conn.execute(sql.SQL("GRANT USAGE ON SCHEMA public TO {}").format(role))
            conn.execute(sql.SQL(
                "GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {}").format(role))
            conn.execute(sql.SQL("GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO {}").format(role))
    except BaseException:
        drop_throwaway_database(db)
        raise

    print(f"\nCreated database {db.name}")
    return db


def drop_throwaway_database(db):
    """Drops the database, ending any connections still open to it, then the app role."""
    with admin_connect() as conn:
        conn.execute(sql.SQL("DROP DATABASE IF EXISTS {} WITH (FORCE)").format(sql.Identifier(db.name)))
        conn.execute(sql.SQL("DROP ROLE IF EXISTS {}").format(sql.Identifier(db.app_role)))
    print(f"\nDropped database {db.name}")


def build_app():
    """Builds the app into a folder of its own and returns the path to its DLL.

    A separate output folder means the build doesn't touch the files of a copy
    of the app you may already be running from the normal bin folder.
    """
    result = subprocess.run(
        ["dotnet", "build", str(project_dir() / "VontaGenta.csproj"),
         "--output", str(BUILD_DIR), "--nologo", "--verbosity", "quiet"],
        capture_output=True,
        text=True,
        timeout=600,
    )
    if result.returncode != 0:
        raise RuntimeError(f"dotnet build failed (exit code {result.returncode}).\n{result.stdout}\n{result.stderr}")
    return BUILD_DIR / "VontaGenta.dll"


def app_environment(db, url=None):
    """Environment for the app: Development settings, pointed at the throwaway database.

    Environment variables override appsettings*.json, so nothing on disk changes.
    """
    env = os.environ.copy()
    env["ASPNETCORE_ENVIRONMENT"] = "Development"
    # appsettings*.json and wwwroot are found in the project folder, as they are
    # with dotnet run, while the process runs in app_working_dir()
    env["ASPNETCORE_CONTENTROOT"] = str(project_dir())
    env["ConnectionStrings__ApplicationDbContext"] = db.app_connection_string()
    # Turn the Register page on, whatever your own settings say. It needs a site key to load, so use a dummy.
    env["RegistrationEnabled"] = "true"
    env["Hcaptcha__SiteKey"] = "test-site-key"
    if url:
        # A Kestrel endpoint in appsettings takes priority over --urls, so set
        # the address of the endpoint named Https instead. If appsettings defines it, it
        # keeps its certificate. Otherwise it's created with the ASP.NET
        # development certificate.
        env["Kestrel__Endpoints__Https__Url"] = url
    return env


def run_create_user(app_dll, db, email, password, first_names, last_name):
    """Runs the app's create-user command, answering its prompts on stdin."""
    # Blank time zone means Etc/UTC; the password is asked for twice.
    answers = [email, first_names, last_name, "", password, password]

    with app_working_dir() as work_dir:
        result = subprocess.run(
            ["dotnet", str(app_dll), "create-user"],
            input="\n".join(answers) + "\n",
            capture_output=True,
            text=True,
            cwd=work_dir,
            env=app_environment(db),
            timeout=300,
        )
    if result.returncode != 0:
        raise RuntimeError(
            f"create-user failed for {email} (exit code {result.returncode}).\n"
            f"stdout:\n{result.stdout}\nstderr:\n{result.stderr}"
        )


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


@contextmanager
def running_app(app_dll, db, log_path):
    """Starts the app against the database and yields its URL. Stops it on exit.

    The app listens on HTTPS on 127.0.0.1, so its certificate won't match the
    host name. The browsers and wait_for_app() accept it anyway.
    """
    url = f"https://127.0.0.1:{free_port()}"
    started = False

    # The log is written from the start, so it catches a startup failure that
    # the app's own logging never sees, such as a bad setting or a port in use
    with app_working_dir() as work_dir, open(log_path, "w", encoding="utf-8") as log:
        process = subprocess.Popen(
            ["dotnet", str(app_dll)],
            cwd=work_dir,
            env=app_environment(db, url),
            stdout=log,
            stderr=subprocess.STDOUT,
        )
        try:
            wait_for_app(process, url, log_path)
            started = True
            print(f"\nApp running at {url}, warnings and errors logged to {log_path}")
            yield url
        finally:
            process.terminate()
            try:
                process.wait(timeout=30)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()

    # The app only logs warnings and errors, so an empty log means there were none
    if started and log_path.stat().st_size == 0:
        log_path.unlink()
        print(f"\nThe app logged no warnings or errors, so {log_path.name} was deleted")


def wait_for_app(process, url, log_path):
    deadline = time.monotonic() + APP_START_TIMEOUT_SECONDS
    # The certificate is for another host name, or self-signed
    context = ssl._create_unverified_context()
    while time.monotonic() < deadline:
        if process.poll() is not None:
            raise RuntimeError(f"The app exited with code {process.returncode}. See {log_path}.")
        try:
            urllib.request.urlopen(url, timeout=5, context=context).close()
            return
        except urllib.error.HTTPError:
            # Any HTTP response means the app is up
            return
        except (urllib.error.URLError, ConnectionError, TimeoutError):
            time.sleep(1)
    raise RuntimeError(f"The app didn't respond at {url} within {APP_START_TIMEOUT_SECONDS}s. See {log_path}.")

# cSpell:ignore psycopg libpq dbname PGHOST PGPORT PGUSER PGPASSWORD wwwroot nologo urlopen getsockname
