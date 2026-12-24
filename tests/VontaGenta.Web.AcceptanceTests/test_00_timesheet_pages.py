"""Timesheet pages, including row level security and the creator-only rule.

The first tests use the seeded timesheet in the normal user's active org. The row
level security tests use extra records created by the rls_timesheets fixture:

- a second org the user is a member of but hasn't made active, with its own
  client, project and timesheet. Timesheets are scoped to the active org, so the
  user must not see or change this timesheet, and can't point one of their own
  timesheets at that org's project.
- a timesheet in the user's active org created by the admin. Any org member can
  view a timesheet, but only its creator can change it, so the user can open its
  Details page but can't edit or delete it. The list only shows the user's own
  timesheets.
"""

import re
from dataclasses import dataclass
from datetime import date, datetime, timedelta
from urllib.parse import urlsplit

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

OTHER_ORG_TIMESHEET_NAME = "Other org timesheet"
ADMIN_TIMESHEET_NAME = "Admin's timesheet"
PROJECT_NOT_FOUND_MESSAGE = "Error: Project not found"

# Too high for any record in the throwaway database. 0 means no project was chosen.
MISSING_ID = 999999999


@dataclass(frozen=True)
class RlsTimesheets:
    other_org_project_id: int
    other_org_timesheet_id: int
    admin_timesheet_id: int


@pytest.fixture(scope="module")
def rls_timesheets(test_db, seeded_data):
    """Creates the extra org and timesheets for this module, and removes them afterwards."""
    today_date = date.today()
    future_date = today_date + timedelta(days=30)
    now = datetime.now().replace(microsecond=0)
    future_time = now + timedelta(hours=2)

    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Second timesheet test org", is_active=False)
        other_client_id = insert_returning_id(cursor,
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Other org client", "test", seeded_data.user_id, other_org_id))
        other_org_project_id = insert_returning_id(cursor,
            """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            ("Other org project", "test", today_date, future_date, seeded_data.user_id, other_client_id, other_org_id))
        other_org_timesheet_id = insert_returning_id(cursor,
            """INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (OTHER_ORG_TIMESHEET_NAME, "test", now, future_time, seeded_data.user_id, other_org_project_id,
             other_org_id))

        admin_timesheet_id = insert_returning_id(cursor,
            """INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (ADMIN_TIMESHEET_NAME, "test", now, future_time, seeded_data.admin_id, seeded_data.project_id,
             seeded_data.org_id))

    yield RlsTimesheets(
        other_org_project_id=other_org_project_id,
        other_org_timesheet_id=other_org_timesheet_id,
        admin_timesheet_id=admin_timesheet_id,
    )

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM timesheets WHERE id = ANY(%s)", ([other_org_timesheet_id, admin_timesheet_id],))
        cursor.execute("DELETE FROM projects WHERE id = %s", (other_org_project_id,))
        cursor.execute("DELETE FROM clients WHERE id = %s", (other_client_id,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


def get_timesheet(test_db, timesheet_id):
    """The timesheet's (name, projectid) straight from the database, or None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            "SELECT name, projectid FROM timesheets WHERE id = %s", (timesheet_id,)
        ).fetchone()


def get_timesheet_name(test_db, timesheet_id):
    row = get_timesheet(test_db, timesheet_id)
    return row[0] if row else None


def count_timesheets_named(test_db, name):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT count(*) FROM timesheets WHERE name = %s", (name,)).fetchone()[0]


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def open_list_page(driver, app_url):
    """Today's timesheets, which hold every timesheet these tests create."""
    driver.get(f"{app_url}/Timesheets")
    WebDriverWait(driver, timeout=10).until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Timesheets/Create')]"))
    )


def list_page_cells(driver):
    """The text of every cell in the timesheets list."""
    return [cell.text for cell in driver.find_elements(By.XPATH, "//table//td")]


# Runs in the page. fetch follows the redirect, so the result's url is where it
# ended up and its text is that page, with any status or error message.
POST_SCRIPT = """
const [path, fields, done] = arguments;
const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
if (!tokenInput) {
    done({error: 'No antiforgery token on ' + location.pathname});
    return;
}
fetch(path, {
    method: 'POST',
    credentials: 'same-origin',
    body: new URLSearchParams({...fields, __RequestVerificationToken: tokenInput.value}),
})
    .then(async response => done({status: response.status, url: response.url, text: await response.text()}))
    .catch(error => done({error: String(error)}));
"""


def post_from_browser(driver, app_url, path, fields):
    """POSTs a form to the app from the logged-in browser and returns where it ended up."""
    # Any page that renders the layout has a token in its logout form
    driver.get(f"{app_url}/Timesheets")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    return result


def valid_form_fields(seeded_data, name, project_id=None):
    """Form fields that pass model validation, so the POST reaches the service."""
    return {
        "Name": name,
        "Description": "test",
        "DateStart": date.today().isoformat(),
        "TimeStart": "09:00",
        "DateEnd": date.today().isoformat(),
        "TimeEnd": "10:00",
        "ProjectID": str(project_id or seeded_data.project_id),
    }


# Start from home page and click on timesheets link
@pytest.mark.requiresDb
def test_timesheets_nav_link_for_logged_in_user(user_driver, app_url):
    # Get app url
    user_driver.get(app_url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    nav_link = wait.until(
        EC.element_to_be_clickable(user_driver.find_element(By.XPATH, "//a[starts-with(@href, '/Timesheets')]"))
    )

    nav_link.click()

    assert "/Timesheets" in user_driver.current_url

@pytest.mark.requiresDb
def test_timesheet_list_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Timesheets"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Timesheets/Create')]"))
    )

    assert "/Timesheets" in user_driver.current_url

@pytest.mark.requiresDb
def test_timesheet_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Timesheets/Create"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert "/Timesheets/Create" in user_driver.current_url

@pytest.mark.requiresDb
def test_timesheet_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Timesheets/Edit/{seeded_data.timesheet_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert f"/Timesheets/Edit/{seeded_data.timesheet_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_timesheet_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Timesheets/Details/{seeded_data.timesheet_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Timesheets/Edit')]"))
    )

    assert f"/Timesheets/Details/{seeded_data.timesheet_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_create_timesheet_from_list_page_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Timesheets"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Timesheets/Create')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest timesheet'
    # Locate the input field and type the data
    name_input = user_driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(new_name)

    submit_button.click()

    notification_text = 'Item saved'

    # Wait until the element is visible
    wait.until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
    )

    # Check table element
    user_driver.find_element(By.XPATH, f"//td[contains(., '{new_name}')]")

    assert "/Timesheets" in user_driver.current_url

@pytest.mark.requiresDb
def test_edit_timesheet_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Timesheets"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Timesheets/Edit/{seeded_data.timesheet_id}' or starts-with(@href, '/Timesheets/Edit/{seeded_data.timesheet_id}?')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest edited timesheet'
    # Locate the input field and type the data
    name_input = user_driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(new_name)

    submit_button.click()

    notification_text = 'Item updated'

    # Wait until the element is visible
    wait.until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
    )

    # Check table element
    user_driver.find_element(By.XPATH, f"//td[contains(., '{new_name}')]")

    assert "/Timesheets" in user_driver.current_url

@pytest.mark.requiresDb
def test_create_timesheet_is_saved_in_active_org(user_driver, app_url, seeded_data, test_db):
    with admin_connect(test_db.name) as conn:
        row = conn.execute(
            "SELECT orgid, appuserid FROM timesheets WHERE name = %s", ("pytest timesheet",)
        ).fetchone()
    assert row == (seeded_data.org_id, seeded_data.user_id)


@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
def test_timesheet_ending_before_it_starts_shows_an_error(user_driver, app_url, seeded_data, test_db, action):
    path = "/Timesheets/Create" if action == "Create" else f"/Timesheets/Edit/{seeded_data.timesheet_id}"
    name = f"pytest {action} ending before it starts"
    fields = valid_form_fields(seeded_data, name) | {"TimeStart": "09:00", "TimeEnd": "08:00"}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert urlsplit(result["url"]).path == path, result["url"]
    assert "End time cannot be less than the start time." in result["text"]
    assert count_timesheets_named(test_db, name) == 0

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
@pytest.mark.parametrize("empty_field, message", [
    ("TimeEnd", "Enter an end time, or clear the end date."),
    ("DateEnd", "Enter an end date, or clear the end time."),
])
def test_timesheet_with_only_an_end_date_or_end_time_shows_an_error(
        user_driver, app_url, seeded_data, test_db, action, empty_field, message):
    path = "/Timesheets/Create" if action == "Create" else f"/Timesheets/Edit/{seeded_data.timesheet_id}"
    name = f"pytest {action} without {empty_field}"
    fields = valid_form_fields(seeded_data, name) | {empty_field: ""}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert urlsplit(result["url"]).path == path, result["url"]
    # The message is next to the empty field. cSpell:ignore valmsg
    assert re.search(rf'data-valmsg-for="{empty_field}"[^>]*>{re.escape(message)}<', result["text"])
    assert count_timesheets_named(test_db, name) == 0

@pytest.mark.requiresDb
def test_timesheet_with_an_unreadable_end_time_shows_one_error(user_driver, app_url, seeded_data, test_db):
    name = "pytest unreadable end time"
    fields = valid_form_fields(seeded_data, name) | {"TimeEnd": "abc"}
    result = post_from_browser(user_driver, app_url, "/Timesheets/Create", fields)

    assert "is not valid for End time" in result["text"]
    assert "Enter an end time" not in result["text"]
    assert count_timesheets_named(test_db, name) == 0

@pytest.mark.requiresDb
def test_timesheet_without_an_end_is_saved_as_open(user_driver, app_url, seeded_data, test_db):
    name = "pytest open timesheet"
    fields = valid_form_fields(seeded_data, name) | {"DateEnd": "", "TimeEnd": ""}
    result = post_from_browser(user_driver, app_url, "/Timesheets/Create", fields)

    assert "Item saved" in result["text"]
    with admin_connect(test_db.name) as conn:
        row = conn.execute("SELECT datetimeend FROM timesheets WHERE name = %s", (name,)).fetchone()
        conn.execute("DELETE FROM timesheets WHERE name = %s", (name,))
    assert row == (None,)

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
def test_timesheet_without_a_project_shows_an_error(user_driver, app_url, seeded_data, test_db, action):
    path = "/Timesheets/Create" if action == "Create" else f"/Timesheets/Edit/{seeded_data.timesheet_id}"
    name = f"pytest {action} without a project"
    fields = valid_form_fields(seeded_data, name) | {"ProjectID": "0"}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert urlsplit(result["url"]).path == path, result["url"]
    assert "A project must be set." in result["text"]
    assert count_timesheets_named(test_db, name) == 0

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
def test_timesheet_with_a_missing_project_is_not_saved(user_driver, app_url, seeded_data, test_db, action):
    path = "/Timesheets/Create" if action == "Create" else f"/Timesheets/Edit/{seeded_data.timesheet_id}"
    name = f"pytest {action} with a missing project"
    fields = valid_form_fields(seeded_data, name) | {"ProjectID": str(MISSING_ID)}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert PROJECT_NOT_FOUND_MESSAGE in result["text"]
    assert count_timesheets_named(test_db, name) == 0


# --- Row level security: a timesheet in another of the user's orgs ---

@pytest.mark.requiresDb
def test_timesheet_list_hides_timesheets_from_other_orgs(user_driver, app_url, rls_timesheets):
    open_list_page(user_driver, app_url)

    assert OTHER_ORG_TIMESHEET_NAME not in list_page_cells(user_driver)
    assert f"/Timesheets/Details/{rls_timesheets.other_org_timesheet_id}" not in user_driver.page_source

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_timesheet_page_for_other_org_shows_not_found(user_driver, app_url, rls_timesheets, action):
    user_driver.get(f"{app_url}/Timesheets/{action}/{rls_timesheets.other_org_timesheet_id}")

    wait_for_message(user_driver, "Not found")

    assert urlsplit(user_driver.current_url).path == "/Timesheets"
    assert OTHER_ORG_TIMESHEET_NAME not in user_driver.page_source

@pytest.mark.requiresDb
def test_edit_post_for_other_org_timesheet_is_rejected(user_driver, app_url, seeded_data, test_db, rls_timesheets):
    timesheet_id = rls_timesheets.other_org_timesheet_id
    fields = valid_form_fields(seeded_data, "pytest hijacked timesheet")
    result = post_from_browser(user_driver, app_url, f"/Timesheets/Edit/{timesheet_id}", fields)

    assert "Not found" in result["text"]
    assert get_timesheet_name(test_db, timesheet_id) == OTHER_ORG_TIMESHEET_NAME

@pytest.mark.requiresDb
def test_delete_post_for_other_org_timesheet_is_rejected(user_driver, app_url, test_db, rls_timesheets):
    timesheet_id = rls_timesheets.other_org_timesheet_id
    result = post_from_browser(user_driver, app_url, f"/Timesheets/Delete/{timesheet_id}", {})

    assert urlsplit(result["url"]).path == "/Timesheets", result["url"]
    assert "Not found" in result["text"]
    assert get_timesheet_name(test_db, timesheet_id) == OTHER_ORG_TIMESHEET_NAME

@pytest.mark.requiresDb
def test_create_post_with_other_org_project_is_rejected(user_driver, app_url, seeded_data, test_db, rls_timesheets):
    name = "pytest timesheet with other org project"
    fields = valid_form_fields(seeded_data, name, project_id=rls_timesheets.other_org_project_id)
    result = post_from_browser(user_driver, app_url, "/Timesheets/Create", fields)

    assert PROJECT_NOT_FOUND_MESSAGE in result["text"]
    assert count_timesheets_named(test_db, name) == 0

@pytest.mark.requiresDb
def test_edit_post_moving_timesheet_to_other_org_project_is_rejected(user_driver, app_url, seeded_data, test_db,
                                                                      rls_timesheets):
    timesheet_id = seeded_data.timesheet_id
    before = get_timesheet(test_db, timesheet_id)
    fields = valid_form_fields(seeded_data, "pytest timesheet moved to other org project",
                               project_id=rls_timesheets.other_org_project_id)
    result = post_from_browser(user_driver, app_url, f"/Timesheets/Edit/{timesheet_id}", fields)

    assert PROJECT_NOT_FOUND_MESSAGE in result["text"]
    assert get_timesheet(test_db, timesheet_id) == before


# --- Creator-only rule: a timesheet in the active org created by someone else ---

@pytest.mark.requiresDb
def test_timesheet_by_another_user_in_active_org_is_not_listed(user_driver, app_url, rls_timesheets):
    open_list_page(user_driver, app_url)

    assert ADMIN_TIMESHEET_NAME not in list_page_cells(user_driver)

@pytest.mark.requiresDb
def test_timesheet_details_by_another_user_in_active_org_can_be_viewed(user_driver, app_url, rls_timesheets):
    url = f"/Timesheets/Details/{rls_timesheets.admin_timesheet_id}"
    user_driver.get(f"{app_url}{url}")

    WebDriverWait(user_driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//*[contains(., \"{ADMIN_TIMESHEET_NAME}\")]"))
    )

    assert urlsplit(user_driver.current_url).path == url

@pytest.mark.requiresDb
def test_edit_post_for_timesheet_by_another_user_is_rejected(user_driver, app_url, seeded_data, test_db,
                                                              rls_timesheets):
    timesheet_id = rls_timesheets.admin_timesheet_id
    fields = valid_form_fields(seeded_data, "pytest not allowed")
    result = post_from_browser(user_driver, app_url, f"/Timesheets/Edit/{timesheet_id}", fields)

    assert "Not found" in result["text"]
    assert get_timesheet_name(test_db, timesheet_id) == ADMIN_TIMESHEET_NAME

@pytest.mark.requiresDb
def test_delete_post_for_timesheet_by_another_user_is_rejected(user_driver, app_url, test_db, rls_timesheets):
    timesheet_id = rls_timesheets.admin_timesheet_id
    result = post_from_browser(user_driver, app_url, f"/Timesheets/Delete/{timesheet_id}", {})

    assert "Not found" in result["text"]
    assert get_timesheet_name(test_db, timesheet_id) == ADMIN_TIMESHEET_NAME


# --- Days in the user's time zone ---

@pytest.fixture
def singapore_timesheet_name(test_db, seeded_data):
    """Puts the user in Singapore (UTC+8), with a timesheet from 04:00 to 05:00 on 11 June 2026 there.

    That is still 10 June in UTC.
    """
    name = "Singapore early timesheet"
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        old_time_zone_id = cursor.execute(
            "SELECT timezoneid FROM aspnetusers WHERE id = %s", (seeded_data.user_id,)).fetchone()[0]
        cursor.execute(
            """UPDATE aspnetusers SET timezoneid = (SELECT id FROM apptimezones WHERE zoneid = 'Asia/Singapore')
               WHERE id = %s""", (seeded_data.user_id,))
        timesheet_id = insert_returning_id(cursor,
            """INSERT INTO timesheets (name, description, datetimestart, datetimeend, appuserid, projectid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (name, "test", datetime(2026, 6, 10, 20), datetime(2026, 6, 10, 21), seeded_data.user_id,
             seeded_data.project_id, seeded_data.org_id))

    yield name

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM timesheets WHERE id = %s", (timesheet_id,))
        cursor.execute("UPDATE aspnetusers SET timezoneid = %s WHERE id = %s", (old_time_zone_id, seeded_data.user_id))

@pytest.mark.requiresDb
def test_timesheet_is_listed_on_the_day_in_the_users_time_zone(user_driver, app_url, singapore_timesheet_name):
    user_driver.get(f"{app_url}/Timesheets?FilterByDate=2026-06-11")
    assert singapore_timesheet_name in list_page_cells(user_driver)

    user_driver.get(f"{app_url}/Timesheets?FilterByDate=2026-06-10")
    assert singapore_timesheet_name not in list_page_cells(user_driver)

@pytest.mark.requiresDb
def test_new_timesheet_starts_on_the_day_being_viewed(user_driver, app_url, singapore_timesheet_name):
    user_driver.get(f"{app_url}/Timesheets/Create?FilterByDate=2026-06-11")

    assert user_driver.find_element(By.NAME, "DateStart").get_attribute("value") == "Thu 11 Jun 2026"


@pytest.mark.requiresDb
def test_delete_timesheet_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Timesheets"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Timesheets/Delete/{seeded_data.timesheet_id}' or starts-with(@href, '/Timesheets/Delete/{seeded_data.timesheet_id}?')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )
    submit_button.click()

    notification_text = 'Item deleted'
    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible
    wait.until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
    )

    assert "/Timesheets" in user_driver.current_url

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse orgid appuserid userorgs clientid startdate enddate datetimestart datetimeend projectid timezoneid apptimezones zoneid urlsplit pytest