"""Cost entry pages, including row level security and the creator-only rule.

The first tests use the seeded cost entry in the normal user's active org. The
rest use extra records created by the rls_cost_entries fixture for this module:

- a second org the user is a member of but hasn't made active, with its own
  client, project, cost category and cost entry. Cost entries are scoped to the
  active org, so the user must not see or change this cost entry, and can't
  point one of their own cost entries at that org's project or category.
- a cost entry in the user's active org created by the admin. The user can see
  it, but only its creator can edit or delete it.
"""

from dataclasses import dataclass
from datetime import date, timedelta
from urllib.parse import urlsplit

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import Select, WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

OTHER_ORG_COST_ENTRY_NAME = "Other org cost entry"
ADMIN_COST_ENTRY_NAME = "Admin's cost entry"
PARENT_NOT_FOUND_MESSAGE = "Error: Project, category or currency not found"

# Serial IDs start at 1, so no record has this ID
MISSING_ID = 0


@dataclass(frozen=True)
class RlsCostEntries:
    other_org_project_id: int
    other_org_category_id: int
    other_org_cost_entry_id: int
    admin_cost_entry_id: int


@pytest.fixture(scope="module")
def rls_cost_entries(test_db, seeded_data):
    """Creates the extra org and cost entries for this module, and removes them afterwards."""
    today_date = date.today()
    future_date = today_date + timedelta(days=30)

    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("SELECT currencyid FROM costentries WHERE id = %s", (seeded_data.cost_entry_id,))
        currency_id = cursor.fetchone()[0]

        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Second test org", is_active=False)
        other_client_id = insert_returning_id(cursor,
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Other org client", "test", seeded_data.user_id, other_org_id))
        other_org_project_id = insert_returning_id(cursor,
            """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            ("Other org project", "test", today_date, future_date, seeded_data.user_id, other_client_id, other_org_id))
        other_org_category_id = insert_returning_id(cursor,
            "INSERT INTO costcategories (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Other org category", "test", seeded_data.user_id, other_org_id))
        other_org_cost_entry_id = insert_returning_id(cursor,
            """INSERT INTO costentries (entrydate, name, description, categoryid, amount, appuserid, projectid, currencyid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s)""",
            (today_date, OTHER_ORG_COST_ENTRY_NAME, "test", other_org_category_id, "10.00", seeded_data.user_id,
             other_org_project_id, currency_id, other_org_id))

        admin_cost_entry_id = insert_returning_id(cursor,
            """INSERT INTO costentries (entrydate, name, description, categoryid, amount, appuserid, projectid, currencyid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s)""",
            (today_date, ADMIN_COST_ENTRY_NAME, "test", seeded_data.cost_category_id, "10.00", seeded_data.admin_id,
             seeded_data.project_id, currency_id, seeded_data.org_id))

    yield RlsCostEntries(
        other_org_project_id=other_org_project_id,
        other_org_category_id=other_org_category_id,
        other_org_cost_entry_id=other_org_cost_entry_id,
        admin_cost_entry_id=admin_cost_entry_id,
    )

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM costentries WHERE id = ANY(%s)", ([other_org_cost_entry_id, admin_cost_entry_id],))
        cursor.execute("DELETE FROM costcategories WHERE id = %s", (other_org_category_id,))
        cursor.execute("DELETE FROM projects WHERE id = %s", (other_org_project_id,))
        cursor.execute("DELETE FROM clients WHERE id = %s", (other_client_id,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


def get_cost_entry(test_db, cost_entry_id):
    """The cost entry's (name, projectid, categoryid) straight from the database, or None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            "SELECT name, projectid, categoryid FROM costentries WHERE id = %s", (cost_entry_id,)
        ).fetchone()


def get_cost_entry_name(test_db, cost_entry_id):
    row = get_cost_entry(test_db, cost_entry_id)
    return row[0] if row else None


def count_cost_entries_named(test_db, name):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT count(*) FROM costentries WHERE name = %s", (name,)).fetchone()[0]


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def wait_for_list_page(driver):
    wait = WebDriverWait(driver, timeout=10)
    wait.until(lambda d: urlsplit(d.current_url).path == "/CostEntries/List")
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostEntries/Create')]")))


def wait_for_list_row(driver, name):
    """Waits for the cost entries list to show a row for the named cost entry."""
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//td[contains(., \"{name}\")]"))
    )


def list_page_names(driver):
    """The text of every cell in the cost entries list."""
    return [cell.text for cell in driver.find_elements(By.XPATH, "//table//td")]


def open_list_page(driver, app_url):
    """The list for the current month, which holds every cost entry these tests create."""
    today_date = date.today()
    driver.get(f"{app_url}/CostEntries/List?year={today_date.year}&month={today_date.month}")
    wait_for_list_page(driver)


def submit_form(driver, url, name, seeded_data):
    """Opens a create or edit form, fills it in with the seeded project and category, and submits it."""
    driver.get(url)
    wait = WebDriverWait(driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    name_input = driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(name)

    amount_input = driver.find_element(By.NAME, "Amount")
    amount_input.clear()
    amount_input.send_keys("12.50")

    Select(driver.find_element(By.NAME, "ProjectID")).select_by_value(str(seeded_data.project_id))
    Select(driver.find_element(By.NAME, "CategoryID")).select_by_value(str(seeded_data.cost_category_id))
    submit_button.click()


def click_submit(driver, url):
    driver.get(url)
    wait = WebDriverWait(driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))
    submit_button.click()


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
    driver.get(f"{app_url}/CostEntries")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    return result


def valid_form_fields(seeded_data, name, project_id=None, category_id=None, currency_id=None):
    """Form fields that pass model validation, so the POST reaches the service."""
    return {
        "EntryDate": date.today().isoformat(),
        "Name": name,
        "Description": "test",
        "CategoryID": str(category_id or seeded_data.cost_category_id),
        "ProjectID": str(project_id or seeded_data.project_id),
        "CurrencyID": str(currency_id),
        "Amount": "10.00",
    }


def seeded_currency_id(test_db, seeded_data):
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            "SELECT currencyid FROM costentries WHERE id = %s", (seeded_data.cost_entry_id,)
        ).fetchone()[0]


# --- Pages for the seeded cost entry ---

@pytest.mark.requiresDb
def test_cost_entries_nav_link_for_logged_in_user(user_driver, app_url):
    user_driver.get(app_url)

    wait = WebDriverWait(user_driver, timeout=10)
    nav_link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostEntries')]"))
    )
    nav_link.click()

    assert "/CostEntries" in user_driver.current_url

@pytest.mark.requiresDb
def test_cost_entry_list_page_shows_cost_entries_in_active_org(user_driver, app_url):
    open_list_page(user_driver, app_url)

    user_driver.find_element(By.XPATH, "//td[contains(., 'Test cost entry')]")

@pytest.mark.requiresDb
def test_cost_entry_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    user_driver.get(f"{app_url}/CostEntries/Create")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert "/CostEntries/Create" in user_driver.current_url

@pytest.mark.requiresDb
def test_cost_entry_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostEntries/Details/{seeded_data.cost_entry_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostEntries/Edit')]")))

    assert f"/CostEntries/Details/{seeded_data.cost_entry_id}" in user_driver.current_url
    user_driver.find_element(By.XPATH, "//dd[contains(., 'Test cost entry')]")

@pytest.mark.requiresDb
def test_cost_entry_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostEntries/Edit/{seeded_data.cost_entry_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/CostEntries/Edit/{seeded_data.cost_entry_id}" in user_driver.current_url
    assert user_driver.find_element(By.NAME, "Name").get_attribute("value") == "Test cost entry"

@pytest.mark.requiresDb
def test_cost_entry_delete_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostEntries/Delete/{seeded_data.cost_entry_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/CostEntries/Delete/{seeded_data.cost_entry_id}" in user_driver.current_url


# --- Create, edit and delete through the UI ---

@pytest.mark.requiresDb
def test_create_cost_entry_logged_in_user(user_driver, app_url, seeded_data, test_db):
    new_name = 'pytest cost entry'
    submit_form(user_driver, f"{app_url}/CostEntries/Create", new_name, seeded_data)

    wait_for_message(user_driver, "Item saved")
    assert urlsplit(user_driver.current_url).path.startswith("/CostEntries/Details/")

    with admin_connect(test_db.name) as conn:
        row = conn.execute("SELECT orgid, appuserid FROM costentries WHERE name = %s", (new_name,)).fetchone()
    assert row == (seeded_data.org_id, seeded_data.user_id)

@pytest.mark.requiresDb
def test_edit_cost_entry_logged_in_user(user_driver, app_url, seeded_data, test_db):
    new_name = 'pytest edited cost entry'
    submit_form(user_driver, f"{app_url}/CostEntries/Edit/{seeded_data.cost_entry_id}", new_name, seeded_data)

    wait_for_message(user_driver, "Item updated")
    wait_for_list_row(user_driver, new_name)

    assert get_cost_entry_name(test_db, seeded_data.cost_entry_id) == new_name

@pytest.mark.requiresDb
def test_delete_cost_entry_logged_in_user(user_driver, app_url, seeded_data, test_db):
    name = 'pytest cost entry to delete'
    submit_form(user_driver, f"{app_url}/CostEntries/Create", name, seeded_data)
    wait_for_message(user_driver, "Item saved")
    cost_entry_id = int(urlsplit(user_driver.current_url).path.rsplit("/", 1)[-1])

    click_submit(user_driver, f"{app_url}/CostEntries/Delete/{cost_entry_id}")

    wait_for_message(user_driver, "Item deleted")
    assert name not in list_page_names(user_driver)
    assert get_cost_entry_name(test_db, cost_entry_id) is None

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
@pytest.mark.parametrize("field", ["ProjectID", "CategoryID", "CurrencyID"])
def test_cost_entry_with_a_missing_project_category_or_currency_is_not_saved(
        user_driver, app_url, seeded_data, test_db, action, field):
    path = "/CostEntries/Create" if action == "Create" else f"/CostEntries/Edit/{seeded_data.cost_entry_id}"
    name = f"pytest {action} with missing {field}"
    fields = valid_form_fields(seeded_data, name, currency_id=seeded_currency_id(test_db, seeded_data))
    fields[field] = str(MISSING_ID)

    result = post_from_browser(user_driver, app_url, path, fields)

    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    # The form is shown again with the user's input
    assert urlsplit(result["url"]).path == path, result["url"]
    assert f'value="{name}"' in result["text"]
    assert count_cost_entries_named(test_db, name) == 0


# --- Row level security: a cost entry in another of the user's orgs ---

@pytest.mark.requiresDb
def test_cost_entry_list_hides_cost_entries_from_other_orgs(user_driver, app_url, rls_cost_entries):
    open_list_page(user_driver, app_url)

    assert OTHER_ORG_COST_ENTRY_NAME not in list_page_names(user_driver)
    assert f"/CostEntries/Details/{rls_cost_entries.other_org_cost_entry_id}" not in user_driver.page_source

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_cost_entry_page_for_other_org_shows_not_found(user_driver, app_url, rls_cost_entries, action):
    user_driver.get(f"{app_url}/CostEntries/{action}/{rls_cost_entries.other_org_cost_entry_id}")

    wait_for_message(user_driver, "Not found")

    assert urlsplit(user_driver.current_url).path == "/CostEntries/List"
    assert OTHER_ORG_COST_ENTRY_NAME not in user_driver.page_source

@pytest.mark.requiresDb
def test_edit_post_for_other_org_cost_entry_is_rejected(user_driver, app_url, seeded_data, test_db, rls_cost_entries):
    cost_entry_id = rls_cost_entries.other_org_cost_entry_id
    fields = valid_form_fields(seeded_data, "pytest hijacked cost entry",
                               currency_id=seeded_currency_id(test_db, seeded_data))
    result = post_from_browser(user_driver, app_url, f"/CostEntries/Edit/{cost_entry_id}", fields)

    assert urlsplit(result["url"]).path == f"/CostEntries/Edit/{cost_entry_id}", result["url"]
    assert "Not found" in result["text"]
    assert get_cost_entry_name(test_db, cost_entry_id) == OTHER_ORG_COST_ENTRY_NAME

@pytest.mark.requiresDb
def test_delete_post_for_other_org_cost_entry_is_rejected(user_driver, app_url, test_db, rls_cost_entries):
    cost_entry_id = rls_cost_entries.other_org_cost_entry_id
    result = post_from_browser(user_driver, app_url, f"/CostEntries/Delete/{cost_entry_id}", {})

    assert urlsplit(result["url"]).path == "/CostEntries/List", result["url"]
    assert "Not found" in result["text"]
    assert get_cost_entry_name(test_db, cost_entry_id) == OTHER_ORG_COST_ENTRY_NAME

@pytest.mark.requiresDb
@pytest.mark.parametrize("other_org_field", ["project", "category"])
def test_create_post_with_other_org_project_or_category_is_rejected(user_driver, app_url, seeded_data, test_db,
                                                                    rls_cost_entries, other_org_field):
    name = f"pytest cost entry with other org {other_org_field}"
    fields = valid_form_fields(
        seeded_data, name,
        project_id=rls_cost_entries.other_org_project_id if other_org_field == "project" else None,
        category_id=rls_cost_entries.other_org_category_id if other_org_field == "category" else None,
        currency_id=seeded_currency_id(test_db, seeded_data))
    result = post_from_browser(user_driver, app_url, "/CostEntries/Create", fields)

    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    assert count_cost_entries_named(test_db, name) == 0

@pytest.mark.requiresDb
@pytest.mark.parametrize("other_org_field", ["project", "category"])
def test_edit_post_moving_cost_entry_to_other_org_project_or_category_is_rejected(
        user_driver, app_url, seeded_data, test_db, rls_cost_entries, other_org_field):
    cost_entry_id = seeded_data.cost_entry_id
    before = get_cost_entry(test_db, cost_entry_id)
    fields = valid_form_fields(
        seeded_data, f"pytest cost entry moved to other org {other_org_field}",
        project_id=rls_cost_entries.other_org_project_id if other_org_field == "project" else None,
        category_id=rls_cost_entries.other_org_category_id if other_org_field == "category" else None,
        currency_id=seeded_currency_id(test_db, seeded_data))
    result = post_from_browser(user_driver, app_url, f"/CostEntries/Edit/{cost_entry_id}", fields)

    assert urlsplit(result["url"]).path == f"/CostEntries/Edit/{cost_entry_id}", result["url"]
    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    assert get_cost_entry(test_db, cost_entry_id) == before


# --- Creator-only rule: a cost entry in the active org created by someone else ---

@pytest.mark.requiresDb
def test_cost_entry_by_another_user_in_active_org_is_listed(user_driver, app_url, rls_cost_entries):
    open_list_page(user_driver, app_url)

    user_driver.find_element(By.XPATH, f"//td[contains(., \"{ADMIN_COST_ENTRY_NAME}\")]")

@pytest.mark.requiresDb
def test_edit_cost_entry_by_another_user_is_not_allowed(user_driver, app_url, seeded_data, test_db, rls_cost_entries):
    cost_entry_id = rls_cost_entries.admin_cost_entry_id
    submit_form(user_driver, f"{app_url}/CostEntries/Edit/{cost_entry_id}", "pytest not allowed", seeded_data)

    wait_for_message(user_driver, "Action not allowed")

    assert get_cost_entry_name(test_db, cost_entry_id) == ADMIN_COST_ENTRY_NAME

@pytest.mark.requiresDb
def test_delete_cost_entry_by_another_user_is_not_allowed(user_driver, app_url, test_db, rls_cost_entries):
    cost_entry_id = rls_cost_entries.admin_cost_entry_id
    click_submit(user_driver, f"{app_url}/CostEntries/Delete/{cost_entry_id}")

    wait_for_message(user_driver, "Action not allowed")

    assert get_cost_entry_name(test_db, cost_entry_id) == ADMIN_COST_ENTRY_NAME

# cSpell:ignore orgid appuserid userorgs clientid startdate enddate costcategories costentries entrydate categoryid currencyid projectid urlsplit pytest
