"""Test data for the VontaGenta Selenium tests.

Works on the throwaway database from app_under_test, which has only the schema
and seed data loaded. Creates the two test users with the app's `create-user`
command (so the passwords are hashed by ASP.NET Identity), gives the admin the
Administrator role, then inserts an org and one of each record for the tests
to work with.
"""

import secrets
from dataclasses import dataclass
from datetime import datetime, date, timedelta

from app_under_test import admin_connect, run_create_user

CURRENCY_CODE = "GBP"
ADMIN_ROLE = "ADMINISTRATOR"


@dataclass(frozen=True)
class UserCredentials:
    email: str
    password: str


def generate_credentials(name):
    """A login for a test user. The password passes ASP.NET Identity's default rules."""
    return UserCredentials(
        email=f"{name}@vontagenta.test",
        password=secrets.token_urlsafe(18) + "aA1!",
    )


@dataclass(frozen=True)
class SeededData:
    """IDs of the users and records created for a test run."""
    user_id: str
    admin_id: str
    org_id: int
    admin_org_id: int
    client_id: int
    project_id: int
    cost_category_id: int
    cost_entry_id: int
    revenue_id: int
    timesheet_id: int


def set_org_context(cursor, org_id):
    """Sets app.orgid for the current transaction, as the app does for row level security.

    The data is inserted as the superuser, which bypasses row level security,
    so this only matters if the inserts are ever run as another role.
    """
    cursor.execute("SELECT set_config('app.orgid', %s, true)", (str(org_id),))


def find_user_id(cursor, email):
    cursor.execute("SELECT id FROM aspnetusers WHERE normalizedemail = upper(%s)", (email,))
    row = cursor.fetchone()
    return row[0] if row else None


def create_user(db, app_dll, credentials, first_names, last_name):
    """Creates the user with the app's create-user command and returns their ID."""
    run_create_user(app_dll, db, credentials.email, credentials.password, first_names, last_name)

    with admin_connect(db.name) as conn, conn.cursor() as cursor:
        user_id = find_user_id(cursor, credentials.email)
    if not user_id:
        raise RuntimeError(f"create-user reported success but {credentials.email} isn't in aspnetusers.")
    return user_id


def add_admin_role(cursor, user_id):
    cursor.execute(
        """INSERT INTO aspnetuserroles (userid, roleid)
           SELECT %s, id FROM aspnetroles WHERE normalizedname = %s""",
        (user_id, ADMIN_ROLE),
    )
    if cursor.rowcount != 1:
        raise RuntimeError("The Administrator role is missing from the seed data.")


def create_org_membership(cursor, user_id, name, is_active):
    """Creates an org with the user as its admin and a member, active or not.

    Call it inside a transaction: the database checks at commit that the admin is a member.
    """
    cursor.execute(
        "INSERT INTO orgs (name, description, appuserid, adminuserid) VALUES (%s, %s, %s, %s) RETURNING id",
        (name, "test", user_id, user_id),
    )
    org_id = cursor.fetchone()[0]

    cursor.execute(
        "INSERT INTO userorgs (appuserid, orgid, isactive) VALUES (%s, %s, %s)",
        (user_id, org_id, is_active),
    )
    return org_id


def create_active_org(cursor, user_id, name):
    """Creates an org for the user and makes it their active org."""
    return create_org_membership(cursor, user_id, name, is_active=True)


def has_column(cursor, table, column):
    cursor.execute(
        """SELECT 1 FROM information_schema.columns
           WHERE table_schema = 'public' AND table_name = %s AND column_name = %s""",
        (table, column),
    )
    return cursor.fetchone() is not None


def insert_returning_id(cursor, sql, params):
    cursor.execute(sql + " RETURNING id", params)
    return cursor.fetchone()[0]


def insert_test_data(db, app_dll, user, admin):
    """Creates the test users and records in the throwaway database, and returns their IDs."""
    user_id = create_user(db, app_dll, user, "Test", "User")
    admin_id = create_user(db, app_dll, admin, "Test", "Admin")

    today_date = date.today()
    future_date = today_date + timedelta(days=30)
    now = datetime.now().replace(microsecond=0)
    future_time = now + timedelta(hours=2)

    # autocommit is off inside the transaction block, which commits on success
    with admin_connect(db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        add_admin_role(cursor, admin_id)

        cursor.execute("SELECT id FROM currencies WHERE code = %s", (CURRENCY_CODE,))
        row = cursor.fetchone()
        if row is None:
            raise RuntimeError(f"Currency {CURRENCY_CODE} is missing from the seed data.")
        currency_id = row[0]

        # The admin needs an active org to open /Admin
        admin_org_id = create_active_org(cursor, admin_id, "Admin test org")
        org_id = create_active_org(cursor, user_id, "Test org")

        set_org_context(cursor, org_id)

        client_id = insert_returning_id(cursor,
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Test client", "test", user_id, org_id))

        # projects.orgid only exists in schemas with row level security on projects
        if has_column(cursor, "projects", "orgid"):
            project_id = insert_returning_id(cursor,
                """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
                   VALUES (%s, %s, %s, %s, %s, %s, %s)""",
                ("Test project", "test", today_date, future_date, user_id, client_id, org_id))
        else:
            project_id = insert_returning_id(cursor,
                """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid)
                   VALUES (%s, %s, %s, %s, %s, %s)""",
                ("Test project", "test", today_date, future_date, user_id, client_id))

        cost_category_id = insert_returning_id(cursor,
            "INSERT INTO costcategories (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Test cost category", "test", user_id, org_id))

        # costentries.orgid only exists in schemas with row level security on cost entries
        if has_column(cursor, "costentries", "orgid"):
            cost_entry_id = insert_returning_id(cursor,
                """INSERT INTO costentries (entrydate, name, description, categoryid, amount, appuserid, projectid, currencyid, orgid)
                   VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s)""",
                (today_date, "Test cost entry", "test", cost_category_id, "10.00", user_id, project_id, currency_id, org_id))
        else:
            cost_entry_id = insert_returning_id(cursor,
                """INSERT INTO costentries (entrydate, name, description, categoryid, amount, appuserid, projectid, currencyid)
                   VALUES (%s, %s, %s, %s, %s, %s, %s, %s)""",
                (today_date, "Test cost entry", "test", cost_category_id, "10.00", user_id, project_id, currency_id))

        # revenues.orgid only exists in schemas with row level security on revenues
        if has_column(cursor, "revenues", "orgid"):
            revenue_id = insert_returning_id(cursor,
                """INSERT INTO revenues (description, entrydate, amount, appuserid, projectid, currencyid, orgid)
                   VALUES (%s, %s, %s, %s, %s, %s, %s)""",
                ("test", today_date, "10.00", user_id, project_id, currency_id, org_id))
        else:
            revenue_id = insert_returning_id(cursor,
                """INSERT INTO revenues (description, entrydate, amount, appuserid, projectid, currencyid)
                   VALUES (%s, %s, %s, %s, %s, %s)""",
                ("test", today_date, "10.00", user_id, project_id, currency_id))

        # timesheets.orgid only exists in schemas with row level security on timesheets
        if has_column(cursor, "timesheets", "orgid"):
            timesheet_id = insert_returning_id(cursor,
                """INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid, orgid)
                   VALUES (%s, %s, %s, %s, %s, %s, %s)""",
                ("Test timesheet", "test", now, future_time, user_id, project_id, org_id))
        else:
            timesheet_id = insert_returning_id(cursor,
                """INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid)
                   VALUES (%s, %s, %s, %s, %s, %s)""",
                ("Test timesheet", "test", now, future_time, user_id, project_id))

    data = SeededData(
        user_id=user_id,
        admin_id=admin_id,
        org_id=org_id,
        admin_org_id=admin_org_id,
        client_id=client_id,
        project_id=project_id,
        cost_category_id=cost_category_id,
        cost_entry_id=cost_entry_id,
        revenue_id=revenue_id,
        timesheet_id=timesheet_id,
    )
    print(f"\nTest data inserted successfully: {data}")
    return data


def disable_active_orgs(db, user_ids):
    """Deactivates every org for the given users.

    Returns the IDs of the userorgs rows that were active, for restore_active_orgs().
    """
    with admin_connect(db.name) as conn:
        rows = conn.execute(
            """UPDATE userorgs SET isactive = false
               WHERE appuserid = ANY(%s) AND isactive
               RETURNING id""",
            (list(user_ids),),
        ).fetchall()

    print("Active orgs disabled successfully")
    return [row[0] for row in rows]


def restore_active_orgs(db, userorg_ids):
    """Reactivates the userorgs rows that disable_active_orgs() deactivated."""
    with admin_connect(db.name) as conn:
        conn.execute(
            "UPDATE userorgs SET isactive = true WHERE id = ANY(%s)",
            (list(userorg_ids),),
        )

    print("Active orgs restored successfully")

# cSpell:ignore psycopg orgid appuserid userorgs isactive costcategories costentries entrydate categoryid currencyid projectid clientid startdate enddate datetimestart datetimeend aspnetusers aspnetuserroles aspnetroles roleid userid normalizedname normalizedemail rowcount
