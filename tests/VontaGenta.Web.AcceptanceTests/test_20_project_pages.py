"""Projects pages, including row level security and the creator-only rule.

The first tests use the seeded project in the normal user's active org. The
rest use extra records created by the rls_projects fixture for this module:

- a second org the user is a member of but hasn't made active, with its own
  client and project. Projects are scoped to the active org, so the user must
  not see or change this project, even though they belong to its org.
- a project in the user's active org created by the admin. The user can see
  it, but only its creator can edit or delete it.
"""

from dataclasses import dataclass
from datetime import date, timedelta
from urllib.parse import urlsplit

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

OTHER_ORG_PROJECT_NAME = "Other org project"
ADMIN_PROJECT_NAME = "Admin's project"

# Serial IDs start at 1, so no client has this ID
MISSING_CLIENT_ID = 0


@dataclass(frozen=True)
class RlsProjects:
    other_org_project_id: int
    admin_project_id: int


@pytest.fixture(scope="module")
def rls_projects(test_db, seeded_data):
    """Creates the extra orgs and projects for this module, and removes them afterwards."""
    today_date = date.today()
    future_date = today_date + timedelta(days=30)

    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Second test org", is_active=False)
        other_client_id = insert_returning_id(cursor,
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Other org client", "test", seeded_data.user_id, other_org_id))
        other_org_project_id = insert_returning_id(cursor,
            """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (OTHER_ORG_PROJECT_NAME, "test", today_date, future_date, seeded_data.user_id, other_client_id, other_org_id))

        admin_project_id = insert_returning_id(cursor,
            """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (ADMIN_PROJECT_NAME, "test", today_date, future_date, seeded_data.admin_id,
             seeded_data.client_id, seeded_data.org_id))

    yield RlsProjects(other_org_project_id=other_org_project_id, admin_project_id=admin_project_id)

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM projects WHERE id = ANY(%s)", ([other_org_project_id, admin_project_id],))
        cursor.execute("DELETE FROM clients WHERE id = %s", (other_client_id,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


def get_project_name(test_db, project_id):
    """The project's name straight from the database, or None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        row = conn.execute("SELECT name FROM projects WHERE id = %s", (project_id,)).fetchone()
    return row[0] if row else None


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def wait_for_list_row(driver, name):
    """Waits for the projects list to show a row for the named project."""
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//td[contains(., \"{name}\")]"))
    )


def list_page_names(driver):
    """The text of every cell in the projects list."""
    return [cell.text for cell in driver.find_elements(By.XPATH, "//table//td")]


def create_project_through_ui(driver, app_url, name):
    driver.get(f"{app_url}/Projects/Create")
    wait = WebDriverWait(driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    name_input = driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(name)
    submit_button.click()

    wait_for_list_row(driver, name)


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
    driver.get(f"{app_url}/Projects")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    return result


def valid_edit_fields(seeded_data, name):
    """Form fields that pass model validation, so the POST reaches the service."""
    today_date = date.today()
    return {
        "Name": name,
        "Description": "test",
        "StartDate": today_date.isoformat(),
        "EndDate": (today_date + timedelta(days=30)).isoformat(),
        "ClientID": str(seeded_data.client_id),
    }


# --- Pages for the seeded project ---

@pytest.mark.requiresDb
def test_projects_nav_link_for_logged_in_user(user_driver, app_url):
    user_driver.get(app_url)

    wait = WebDriverWait(user_driver, timeout=10)
    nav_link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects')]"))
    )
    nav_link.click()

    assert "/Projects" in user_driver.current_url

@pytest.mark.requiresDb
def test_project_list_page_shows_projects_in_active_org(user_driver, app_url):
    user_driver.get(f"{app_url}/Projects")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects/Create')]")))

    user_driver.find_element(By.XPATH, "//td[contains(., 'Test project')]")

@pytest.mark.requiresDb
def test_project_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    user_driver.get(f"{app_url}/Projects/Create")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    # The client list comes from the active org
    user_driver.find_element(By.XPATH, "//select[@name='ClientID']/option[contains(., 'Test client')]")

@pytest.mark.requiresDb
def test_project_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Projects/Details/{seeded_data.project_id}"
    user_driver.get(url)

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects/Edit')]")))

    assert f"/Projects/Details/{seeded_data.project_id}" in user_driver.current_url
    user_driver.find_element(By.XPATH, "//dd[contains(., 'Test project')]")

@pytest.mark.requiresDb
def test_project_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Projects/Edit/{seeded_data.project_id}"
    user_driver.get(url)

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/Projects/Edit/{seeded_data.project_id}" in user_driver.current_url
    assert user_driver.find_element(By.NAME, "Name").get_attribute("value") == "Test project"

@pytest.mark.requiresDb
def test_project_delete_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Projects/Delete/{seeded_data.project_id}"
    user_driver.get(url)

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/Projects/Delete/{seeded_data.project_id}" in user_driver.current_url


# --- Create, edit and delete through the UI ---

@pytest.mark.requiresDb
def test_create_project_from_list_page_logged_in_user(user_driver, app_url):
    user_driver.get(f"{app_url}/Projects")

    wait = WebDriverWait(user_driver, timeout=10)
    link = wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects/Create')]")))
    link.click()

    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    new_name = 'pytest project'
    name_input = user_driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(new_name)
    submit_button.click()

    wait_for_message(user_driver, "Item saved")
    wait_for_list_row(user_driver, new_name)

    assert "/Projects" in user_driver.current_url

@pytest.mark.requiresDb
def test_edit_project_from_list_page_logged_in_user(user_driver, app_url, seeded_data, test_db):
    user_driver.get(f"{app_url}/Projects")

    wait = WebDriverWait(user_driver, timeout=10)
    link = wait.until(EC.element_to_be_clickable(
        (By.XPATH, f"//a[@href='/Projects/Edit/{seeded_data.project_id}' or starts-with(@href, '/Projects/Edit/{seeded_data.project_id}?')]")
    ))
    link.click()

    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    new_name = 'pytest edited project'
    name_input = user_driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(new_name)
    submit_button.click()

    wait_for_message(user_driver, "Item updated")
    wait_for_list_row(user_driver, new_name)

    assert "/Projects" in user_driver.current_url
    assert get_project_name(test_db, seeded_data.project_id) == new_name

@pytest.mark.requiresDb
def test_delete_project_from_list_page_logged_in_user(user_driver, app_url, test_db):
    # The seeded project has cost entries, revenues and timesheets, which block
    # its deletion, so delete a new one
    name = 'pytest project to delete'
    create_project_through_ui(user_driver, app_url, name)

    wait = WebDriverWait(user_driver, timeout=10)
    link = wait.until(EC.element_to_be_clickable(
        (By.XPATH, f"//tr[td[contains(., '{name}')]]//a[starts-with(@href, '/Projects/Delete/')]")
    ))
    project_id = int(urlsplit(link.get_attribute("href")).path.rsplit("/", 1)[-1])
    link.click()

    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))
    submit_button.click()

    wait_for_message(user_driver, "Item deleted")

    assert urlsplit(user_driver.current_url).path == "/Projects"

    assert name not in list_page_names(user_driver)
    assert get_project_name(test_db, project_id) is None

@pytest.mark.requiresDb
def test_project_with_other_data_is_not_deleted(user_driver, app_url, test_db, seeded_data):
    # The seeded project has a cost entry, a revenue and a timesheet
    name = get_project_name(test_db, seeded_data.project_id)
    user_driver.get(f"{app_url}/Projects/Delete/{seeded_data.project_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))).click()

    wait_for_message(user_driver, "Failed to delete item. There might be existing data")
    assert get_project_name(test_db, seeded_data.project_id) == name

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
def test_project_with_a_missing_client_is_not_saved(user_driver, app_url, test_db, seeded_data, action):
    path = "/Projects/Create" if action == "Create" else f"/Projects/Edit/{seeded_data.project_id}"
    name = "pytest missing client"
    fields = valid_edit_fields(seeded_data, name) | {"ClientID": str(MISSING_CLIENT_ID)}

    result = post_from_browser(user_driver, app_url, path, fields)

    assert "Error: Client not found" in result["text"]
    # The form is shown again with the user's input
    assert urlsplit(result["url"]).path == path, result["url"]
    assert f'value="{name}"' in result["text"]
    with admin_connect(test_db.name) as conn:
        assert conn.execute("SELECT 1 FROM projects WHERE name = %s", (name,)).fetchone() is None


# --- Row level security: a project in another of the user's orgs ---

@pytest.mark.requiresDb
def test_project_list_hides_projects_from_other_orgs(user_driver, app_url, rls_projects):
    user_driver.get(f"{app_url}/Projects")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects/Create')]")))

    names = list_page_names(user_driver)
    assert OTHER_ORG_PROJECT_NAME not in names
    assert f"/Projects/Details/{rls_projects.other_org_project_id}" not in user_driver.page_source

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_project_page_for_other_org_shows_not_found(user_driver, app_url, rls_projects, action):
    user_driver.get(f"{app_url}/Projects/{action}/{rls_projects.other_org_project_id}")

    wait_for_message(user_driver, "Not found")

    assert urlsplit(user_driver.current_url).path == "/Projects"
    assert OTHER_ORG_PROJECT_NAME not in user_driver.page_source

@pytest.mark.requiresDb
def test_edit_post_for_other_org_project_is_rejected(user_driver, app_url, seeded_data, test_db, rls_projects):
    project_id = rls_projects.other_org_project_id
    result = post_from_browser(user_driver, app_url, f"/Projects/Edit/{project_id}",
                               valid_edit_fields(seeded_data, "pytest hijacked project"))

    assert urlsplit(result["url"]).path == f"/Projects/Edit/{project_id}", result["url"]
    assert "Not found" in result["text"]
    assert get_project_name(test_db, project_id) == OTHER_ORG_PROJECT_NAME

@pytest.mark.requiresDb
def test_delete_post_for_other_org_project_is_rejected(user_driver, app_url, test_db, rls_projects):
    project_id = rls_projects.other_org_project_id
    result = post_from_browser(user_driver, app_url, f"/Projects/Delete/{project_id}", {})

    assert urlsplit(result["url"]).path == "/Projects", result["url"]
    assert "Not found" in result["text"]
    assert get_project_name(test_db, project_id) == OTHER_ORG_PROJECT_NAME


# --- Creator-only rule: a project in the active org created by someone else ---

@pytest.mark.requiresDb
def test_project_by_another_user_in_active_org_is_listed(user_driver, app_url, rls_projects):
    user_driver.get(f"{app_url}/Projects")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Projects/Create')]")))

    user_driver.find_element(By.XPATH, f"//td[contains(., \"{ADMIN_PROJECT_NAME}\")]")

@pytest.mark.requiresDb
def test_edit_project_by_another_user_is_not_allowed(user_driver, app_url, test_db, rls_projects):
    project_id = rls_projects.admin_project_id
    user_driver.get(f"{app_url}/Projects/Edit/{project_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    name_input = user_driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys("pytest not allowed")
    submit_button.click()

    wait_for_message(user_driver, "action not allowed")

    assert get_project_name(test_db, project_id) == ADMIN_PROJECT_NAME

@pytest.mark.requiresDb
def test_delete_project_by_another_user_is_not_allowed(user_driver, app_url, test_db, rls_projects):
    project_id = rls_projects.admin_project_id
    user_driver.get(f"{app_url}/Projects/Delete/{project_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))
    submit_button.click()

    wait_for_message(user_driver, "action not allowed")

    assert get_project_name(test_db, project_id) == ADMIN_PROJECT_NAME

# cSpell:ignore orgid appuserid userorgs clientid startdate enddate urlsplit pytest
