"""Revenue pages, including row level security and the finance rule.

The normal user is the admin of their active org, so they can use all its
revenues. The first tests use the seeded revenue in that org. The later ones use
extra records:

- the rls_revenues fixture creates a second org the user is a member of but
  hasn't made active, with its own client, project and revenue. Revenues are
  scoped to the active org, so the user must not see or change this revenue, and
  can't point one of their own revenues at that org's project.
- the admin_revenue_id fixture creates a revenue in the user's active org that
  the admin user created. The normal user can use it like their own.
- the user_is_not_org_admin fixture makes the admin user the org's admin instead.
  The normal user is then refused, even for a revenue they created, until the
  user_is_finance_member fixture gives them the finance role.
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

OTHER_ORG_REVENUE_DESCRIPTION = "Other org revenue"
ADMIN_REVENUE_DESCRIPTION = "Admin's revenue"
NOT_ALLOWED_MESSAGE = "Error: Action not allowed"
PARENT_NOT_FOUND_MESSAGE = "Error: Project or currency not found"

# Too high for any record in the throwaway database. 0 means no project was chosen.
MISSING_ID = 999999999


@dataclass(frozen=True)
class RlsRevenues:
    other_org_project_id: int
    other_org_revenue_id: int


@pytest.fixture(scope="module")
def rls_revenues(test_db, seeded_data):
    """Creates the extra org and revenues for this module, and removes them afterwards."""
    today_date = date.today()
    future_date = today_date + timedelta(days=30)

    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("SELECT currencyid FROM revenues WHERE id = %s", (seeded_data.revenue_id,))
        currency_id = cursor.fetchone()[0]

        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Second revenue test org", is_active=False)
        other_client_id = insert_returning_id(cursor,
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Other org client", "test", seeded_data.user_id, other_org_id))
        other_org_project_id = insert_returning_id(cursor,
            """INSERT INTO projects (name, description, startdate, enddate, appuserid, clientid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            ("Other org project", "test", today_date, future_date, seeded_data.user_id, other_client_id, other_org_id))
        other_org_revenue_id = insert_returning_id(cursor,
            """INSERT INTO revenues (description, entrydate, amount, appuserid, projectid, currencyid, orgid)
               VALUES (%s, %s, %s, %s, %s, %s, %s)""",
            (OTHER_ORG_REVENUE_DESCRIPTION, today_date, "10.00", seeded_data.user_id, other_org_project_id,
             currency_id, other_org_id))

    yield RlsRevenues(
        other_org_project_id=other_org_project_id,
        other_org_revenue_id=other_org_revenue_id,
    )

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM revenues WHERE id = %s", (other_org_revenue_id,))
        cursor.execute("DELETE FROM projects WHERE id = %s", (other_org_project_id,))
        cursor.execute("DELETE FROM clients WHERE id = %s", (other_client_id,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


@pytest.fixture
def admin_revenue_id(test_db, seeded_data):
    """A revenue the admin user created today in the normal user's active org, for one test."""
    with admin_connect(test_db.name) as conn, conn.cursor() as cursor:
        revenue_id = insert_returning_id(cursor,
            """INSERT INTO revenues (description, entrydate, amount, appuserid, projectid, currencyid, orgid)
               SELECT %s, %s, %s, %s, projectid, currencyid, orgid FROM revenues WHERE id = %s""",
            (ADMIN_REVENUE_DESCRIPTION, date.today(), "10.00", seeded_data.admin_id, seeded_data.revenue_id))

    yield revenue_id

    with admin_connect(test_db.name) as conn:
        conn.execute("DELETE FROM revenues WHERE id = %s", (revenue_id,))


@pytest.fixture
def user_is_finance_member(test_db, seeded_data, user_is_not_org_admin):
    """Gives the normal user, who isn't the admin, the finance role in their active org, for one test."""
    with admin_connect(test_db.name) as conn:
        conn.execute("INSERT INTO userorgroles (appuserid, orgid, role) VALUES (%s, %s, 'finance') ON CONFLICT DO NOTHING",
                     (seeded_data.user_id, seeded_data.org_id))

    yield

    with admin_connect(test_db.name) as conn:
        conn.execute("DELETE FROM userorgroles WHERE appuserid = %s AND orgid = %s", (seeded_data.user_id, seeded_data.org_id))


def get_revenue(test_db, revenue_id):
    """The revenue's (description, projectid) straight from the database, or None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            "SELECT description, projectid FROM revenues WHERE id = %s", (revenue_id,)
        ).fetchone()


def get_revenue_description(test_db, revenue_id):
    row = get_revenue(test_db, revenue_id)
    return row[0] if row else None


def get_creator_id(test_db, revenue_id):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT appuserid FROM revenues WHERE id = %s", (revenue_id,)).fetchone()[0]


def count_revenues_described(test_db, description):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT count(*) FROM revenues WHERE description = %s", (description,)).fetchone()[0]


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def open_list_page(driver, app_url):
    """Today's revenues, which hold every revenue these tests create."""
    driver.get(f"{app_url}/Revenues")
    WebDriverWait(driver, timeout=10).until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Revenues/Create')]"))
    )


def list_page_cells(driver):
    """The text of every cell in the revenues list."""
    return [cell.text for cell in driver.find_elements(By.XPATH, "//table//td")]


def has_revenues_nav_link(driver):
    WebDriverWait(driver, timeout=10).until(EC.presence_of_element_located((By.CSS_SELECTOR, "nav a[href='/Clients']")))
    return bool(driver.find_elements(By.CSS_SELECTOR, "nav a[href='/Revenues']"))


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
    driver.get(f"{app_url}/Revenues")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    return result


def valid_form_fields(test_db, seeded_data, description, project_id=None):
    """Form fields that pass model validation, so the POST reaches the service."""
    with admin_connect(test_db.name) as conn:
        currency_id = conn.execute(
            "SELECT currencyid FROM revenues WHERE id = %s", (seeded_data.revenue_id,)
        ).fetchone()[0]
    return {
        "EntryDate": date.today().isoformat(),
        "Description": description,
        "ProjectID": str(project_id or seeded_data.project_id),
        "CurrencyID": str(currency_id),
        "Amount": "10.00",
    }


# Start from home page and click on revenues link
@pytest.mark.requiresDb
def test_revenues_nav_link_for_logged_in_user(user_driver, app_url):
    # Get app url
    user_driver.get(app_url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    nav_link = wait.until(
        EC.element_to_be_clickable(user_driver.find_element(By.XPATH, "//a[starts-with(@href, '/Revenues')]"))
    )

    nav_link.click()

    assert "/Revenues" in user_driver.current_url

@pytest.mark.requiresDb
def test_revenue_list_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Revenues"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Revenues/Create')]"))
    )

    assert "/Revenues" in user_driver.current_url

@pytest.mark.requiresDb
def test_revenue_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Revenues/Create"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert "/Revenues/Create" in user_driver.current_url

@pytest.mark.requiresDb
def test_revenue_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Revenues/Edit/{seeded_data.revenue_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert f"/Revenues/Edit/{seeded_data.revenue_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_revenue_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Revenues/Details/{seeded_data.revenue_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Revenues/Edit')]"))
    )

    assert f"/Revenues/Details/{seeded_data.revenue_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_create_revenue_from_list_page_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Revenues"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Revenues/Create')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest revenue'
    # Locate the input field and type the data
    name_input = user_driver.find_element(By.NAME, "Description")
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

    assert "/Revenues" in user_driver.current_url

@pytest.mark.requiresDb
def test_edit_revenue_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Revenues"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Revenues/Edit/{seeded_data.revenue_id}' or starts-with(@href, '/Revenues/Edit/{seeded_data.revenue_id}?')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest edited revenue'
    # Locate the input field and type the data
    name_input = user_driver.find_element(By.NAME, "Description")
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

    assert "/Revenues" in user_driver.current_url

@pytest.mark.requiresDb
def test_create_revenue_is_saved_in_active_org(user_driver, app_url, seeded_data, test_db):
    with admin_connect(test_db.name) as conn:
        row = conn.execute(
            "SELECT orgid, appuserid FROM revenues WHERE description = %s", ("pytest revenue",)
        ).fetchone()
    assert row == (seeded_data.org_id, seeded_data.user_id)


@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
def test_revenue_without_a_project_shows_an_error(user_driver, app_url, seeded_data, test_db, action):
    path = "/Revenues/Create" if action == "Create" else f"/Revenues/Edit/{seeded_data.revenue_id}"
    description = f"pytest {action} without a project"
    fields = valid_form_fields(test_db, seeded_data, description) | {"ProjectID": "0"}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert urlsplit(result["url"]).path == path, result["url"]
    assert "A project must be set." in result["text"]
    assert count_revenues_described(test_db, description) == 0

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Create", "Edit"])
@pytest.mark.parametrize("field", ["ProjectID", "CurrencyID"])
def test_revenue_with_a_missing_project_or_currency_is_not_saved(
        user_driver, app_url, seeded_data, test_db, action, field):
    path = "/Revenues/Create" if action == "Create" else f"/Revenues/Edit/{seeded_data.revenue_id}"
    description = f"pytest {action} with missing {field}"
    fields = valid_form_fields(test_db, seeded_data, description) | {field: str(MISSING_ID)}
    result = post_from_browser(user_driver, app_url, path, fields)

    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    assert count_revenues_described(test_db, description) == 0


# --- Row level security: a revenue in another of the user's orgs ---

@pytest.mark.requiresDb
def test_revenue_list_hides_revenues_from_other_orgs(user_driver, app_url, rls_revenues):
    open_list_page(user_driver, app_url)

    assert OTHER_ORG_REVENUE_DESCRIPTION not in list_page_cells(user_driver)
    assert f"/Revenues/Details/{rls_revenues.other_org_revenue_id}" not in user_driver.page_source

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_revenue_page_for_other_org_shows_not_found(user_driver, app_url, rls_revenues, action):
    user_driver.get(f"{app_url}/Revenues/{action}/{rls_revenues.other_org_revenue_id}")

    wait_for_message(user_driver, "Not found")

    assert urlsplit(user_driver.current_url).path == "/Revenues"
    assert OTHER_ORG_REVENUE_DESCRIPTION not in user_driver.page_source

@pytest.mark.requiresDb
def test_edit_post_for_other_org_revenue_is_rejected(user_driver, app_url, seeded_data, test_db, rls_revenues):
    revenue_id = rls_revenues.other_org_revenue_id
    fields = valid_form_fields(test_db, seeded_data, "pytest hijacked revenue")
    result = post_from_browser(user_driver, app_url, f"/Revenues/Edit/{revenue_id}", fields)

    assert "Not found" in result["text"]
    assert get_revenue_description(test_db, revenue_id) == OTHER_ORG_REVENUE_DESCRIPTION

@pytest.mark.requiresDb
def test_delete_post_for_other_org_revenue_is_rejected(user_driver, app_url, test_db, rls_revenues):
    revenue_id = rls_revenues.other_org_revenue_id
    result = post_from_browser(user_driver, app_url, f"/Revenues/Delete/{revenue_id}", {})

    assert urlsplit(result["url"]).path == "/Revenues", result["url"]
    assert "Not found" in result["text"]
    assert get_revenue_description(test_db, revenue_id) == OTHER_ORG_REVENUE_DESCRIPTION

@pytest.mark.requiresDb
def test_create_post_with_other_org_project_is_rejected(user_driver, app_url, seeded_data, test_db, rls_revenues):
    description = "pytest revenue with other org project"
    fields = valid_form_fields(test_db, seeded_data, description, project_id=rls_revenues.other_org_project_id)
    result = post_from_browser(user_driver, app_url, "/Revenues/Create", fields)

    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    assert count_revenues_described(test_db, description) == 0

@pytest.mark.requiresDb
def test_edit_post_moving_revenue_to_other_org_project_is_rejected(user_driver, app_url, seeded_data, test_db,
                                                                    rls_revenues):
    revenue_id = seeded_data.revenue_id
    before = get_revenue(test_db, revenue_id)
    fields = valid_form_fields(test_db, seeded_data, "pytest revenue moved to other org project",
                               project_id=rls_revenues.other_org_project_id)
    result = post_from_browser(user_driver, app_url, f"/Revenues/Edit/{revenue_id}", fields)

    assert PARENT_NOT_FOUND_MESSAGE in result["text"]
    assert get_revenue(test_db, revenue_id) == before


# --- Finance access: a revenue in the active org created by someone else ---

@pytest.mark.requiresDb
def test_list_shows_everyones_revenues_and_who_created_them(user_driver, app_url, seeded_data, admin_revenue_id):
    open_list_page(user_driver, app_url)

    for revenue_id, creator in [(seeded_data.revenue_id, "Test User"), (admin_revenue_id, "Test Admin")]:
        row = user_driver.find_element(By.XPATH, f"//tr[.//a[starts-with(@href, '/Revenues/Details/{revenue_id}?')]]")
        assert row.find_elements(By.TAG_NAME, "td")[4].text == creator

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_pages_open_for_a_revenue_by_another_user(user_driver, app_url, admin_revenue_id, action):
    user_driver.get(f"{app_url}/Revenues/{action}/{admin_revenue_id}")

    WebDriverWait(user_driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//h1[normalize-space()='{action}']")))
    assert ADMIN_REVENUE_DESCRIPTION in user_driver.page_source

@pytest.mark.requiresDb
def test_org_admin_can_change_a_revenue_by_another_user(user_driver, app_url, seeded_data, test_db, admin_revenue_id):
    check_edit_and_delete(user_driver, app_url, seeded_data, test_db, admin_revenue_id)

@pytest.mark.requiresDb
@pytest.mark.usefixtures("user_is_finance_member")
def test_finance_member_can_use_revenues(user_driver, app_url, seeded_data, test_db, admin_revenue_id):
    user_driver.get(f"{app_url}/Clients")
    assert has_revenues_nav_link(user_driver)

    open_list_page(user_driver, app_url)
    assert ADMIN_REVENUE_DESCRIPTION in list_page_cells(user_driver)

    description = "pytest finance member revenue"
    result = post_from_browser(user_driver, app_url, "/Revenues/Create", valid_form_fields(test_db, seeded_data, description))
    assert "Item saved" in result["text"]
    assert count_revenues_described(test_db, description) == 1

    check_edit_and_delete(user_driver, app_url, seeded_data, test_db, admin_revenue_id)


def check_edit_and_delete(driver, app_url, seeded_data, test_db, admin_revenue_id):
    """Edits and deletes the admin's revenue as the normal user. Editing keeps the creator."""
    fields = valid_form_fields(test_db, seeded_data, "pytest edited for someone else")
    result = post_from_browser(driver, app_url, f"/Revenues/Edit/{admin_revenue_id}", fields)
    assert "Item updated" in result["text"]
    assert get_revenue_description(test_db, admin_revenue_id) == "pytest edited for someone else"
    assert get_creator_id(test_db, admin_revenue_id) == seeded_data.admin_id

    result = post_from_browser(driver, app_url, f"/Revenues/Delete/{admin_revenue_id}", {})
    assert "Item deleted" in result["text"]
    assert get_revenue(test_db, admin_revenue_id) is None


# --- Finance access: a member without it is refused, even for a revenue they created ---

@pytest.mark.requiresDb
@pytest.mark.usefixtures("user_is_not_org_admin")
class TestMemberWithoutFinanceAccess:

    @pytest.mark.parametrize("path", ["", "/Create", "/Details/{id}", "/Edit/{id}", "/Delete/{id}"])
    def test_pages_are_refused(self, user_driver, app_url, seeded_data, path):
        user_driver.get(f"{app_url}/Revenues{path.format(id=seeded_data.revenue_id)}")

        wait_for_message(user_driver, NOT_ALLOWED_MESSAGE)
        assert urlsplit(user_driver.current_url).path == "/Orgs"

    @pytest.mark.parametrize("path", ["/Create", "/Edit/{id}", "/Delete/{id}"])
    def test_posts_are_refused(self, user_driver, app_url, seeded_data, test_db, path):
        before = get_revenue(test_db, seeded_data.revenue_id)
        description = "pytest without finance access"
        result = post_from_browser(user_driver, app_url, f"/Revenues{path.format(id=seeded_data.revenue_id)}",
                                   valid_form_fields(test_db, seeded_data, description))

        assert urlsplit(result["url"]).path == "/Orgs", result["url"]
        assert NOT_ALLOWED_MESSAGE in result["text"]
        assert get_revenue(test_db, seeded_data.revenue_id) == before
        assert count_revenues_described(test_db, description) == 0

    def test_nav_link_is_hidden_where_the_active_org_is_known(self, user_driver, app_url):
        user_driver.get(f"{app_url}/Clients")
        assert not has_revenues_nav_link(user_driver)

        # The home page doesn't load the active org, so the link stays and leads to the same refusal
        user_driver.get(app_url)
        assert has_revenues_nav_link(user_driver)


@pytest.mark.requiresDb
def test_delete_revenue_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Revenues"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Revenues/Delete/{seeded_data.revenue_id}' or starts-with(@href, '/Revenues/Delete/{seeded_data.revenue_id}?')]"))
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

    assert "/Revenues" in user_driver.current_url

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse orgid appuserid userorgs userorgroles clientid startdate enddate entrydate currencyid projectid urlsplit pytest