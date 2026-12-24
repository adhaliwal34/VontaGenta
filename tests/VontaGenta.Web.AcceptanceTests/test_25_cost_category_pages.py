"""Cost category pages, including row level security and the admin-only rule.

The first tests use the seeded cost category in the normal user's active org.
The rest use extra records created by the rls_categories fixture for this module:

- a second org the user is a member of but hasn't made active, with its own
  cost category. Cost categories are scoped to the active org, so the user must
  not see or change this category, even though they belong to its org.
- a cost category in the user's active org created by the admin user. The normal
  user is that org's admin, so they can change it although they didn't create it.

Only an org's admin can create, edit and delete its cost categories. For the
last tests, the user_is_not_org_admin fixture makes the admin user the admin of
the normal user's active org, so the normal user can only view them.
"""

from dataclasses import dataclass
from urllib.parse import urlsplit

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

OTHER_ORG_CATEGORY_NAME = "Other org category"
ADMIN_CATEGORY_NAME = "Admin's category"


@dataclass(frozen=True)
class RlsCategories:
    other_org_category_id: int
    admin_category_id: int


@pytest.fixture(scope="module")
def rls_categories(test_db, seeded_data):
    """Creates the extra org and cost categories for this module, and removes them afterwards."""
    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Second test org", is_active=False)
        other_org_category_id = insert_returning_id(cursor,
            "INSERT INTO costcategories (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            (OTHER_ORG_CATEGORY_NAME, "test", seeded_data.user_id, other_org_id))

        admin_category_id = insert_returning_id(cursor,
            "INSERT INTO costcategories (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            (ADMIN_CATEGORY_NAME, "test", seeded_data.admin_id, seeded_data.org_id))

    yield RlsCategories(other_org_category_id=other_org_category_id, admin_category_id=admin_category_id)

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM costcategories WHERE id = ANY(%s)", ([other_org_category_id, admin_category_id],))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


@pytest.fixture
def user_is_not_org_admin(test_db, seeded_data):
    """Makes the admin user a member and the admin of the normal user's active org, for one test."""
    with admin_connect(test_db.name) as conn, conn.transaction():
        # The membership is still there if the clean-up after an earlier test failed
        conn.execute("INSERT INTO userorgs (appuserid, orgid) VALUES (%s, %s) ON CONFLICT DO NOTHING",
                     (seeded_data.admin_id, seeded_data.org_id))
        conn.execute("UPDATE orgs SET adminuserid = %s WHERE id = %s", (seeded_data.admin_id, seeded_data.org_id))

    yield

    with admin_connect(test_db.name) as conn, conn.transaction():
        conn.execute("UPDATE orgs SET adminuserid = %s WHERE id = %s", (seeded_data.user_id, seeded_data.org_id))
        conn.execute("DELETE FROM userorgs WHERE appuserid = %s AND orgid = %s", (seeded_data.admin_id, seeded_data.org_id))


def get_category_name(test_db, category_id):
    """The cost category's name straight from the database, or None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        row = conn.execute("SELECT name FROM costcategories WHERE id = %s", (category_id,)).fetchone()
    return row[0] if row else None


def get_all_categories(test_db):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT id, name FROM costcategories ORDER BY id").fetchall()


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def wait_for_list_row(driver, name):
    """Waits for the cost categories list to show a row for the named category."""
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//td[contains(., \"{name}\")]"))
    )


def wait_for_list_page(driver):
    wait = WebDriverWait(driver, timeout=10)
    wait.until(lambda d: urlsplit(d.current_url).path == "/CostCategories")
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostCategories/Create')]")))


def list_page_names(driver):
    """The text of every cell in the cost categories list."""
    return [cell.text for cell in driver.find_elements(By.XPATH, "//table//td")]


def submit_name_on_form(driver, url, name):
    """Opens a create or edit form, sets the name and submits it."""
    driver.get(url)
    wait = WebDriverWait(driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    name_input = driver.find_element(By.NAME, "Name")
    name_input.clear()
    name_input.send_keys(name)
    submit_button.click()


def delete_through_ui(driver, url):
    driver.get(url)
    wait = WebDriverWait(driver, timeout=10)
    submit_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))
    submit_button.click()
    wait_for_message(driver, "Item deleted")
    wait_for_list_page(driver)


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
    driver.get(f"{app_url}/CostCategories")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    return result


# --- Pages for the seeded cost category ---

@pytest.mark.requiresDb
def test_cost_categories_nav_link_for_logged_in_user(user_driver, app_url):
    user_driver.get(app_url)

    wait = WebDriverWait(user_driver, timeout=10)
    nav_link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostCategories')]"))
    )
    nav_link.click()

    assert "/CostCategories" in user_driver.current_url

@pytest.mark.requiresDb
def test_cost_category_list_page_shows_categories_in_active_org(user_driver, app_url):
    user_driver.get(f"{app_url}/CostCategories")
    wait_for_list_page(user_driver)

    user_driver.find_element(By.XPATH, "//td[contains(., 'Test cost category')]")

@pytest.mark.requiresDb
def test_cost_category_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    user_driver.get(f"{app_url}/CostCategories/Create")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert "/CostCategories/Create" in user_driver.current_url

@pytest.mark.requiresDb
def test_cost_category_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostCategories/Details/{seeded_data.cost_category_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/CostCategories/Edit')]")))

    assert f"/CostCategories/Details/{seeded_data.cost_category_id}" in user_driver.current_url
    user_driver.find_element(By.XPATH, "//dd[contains(., 'Test cost category')]")

@pytest.mark.requiresDb
def test_cost_category_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostCategories/Edit/{seeded_data.cost_category_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/CostCategories/Edit/{seeded_data.cost_category_id}" in user_driver.current_url
    assert user_driver.find_element(By.NAME, "Name").get_attribute("value") == "Test cost category"

@pytest.mark.requiresDb
def test_cost_category_delete_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    user_driver.get(f"{app_url}/CostCategories/Delete/{seeded_data.cost_category_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']")))

    assert f"/CostCategories/Delete/{seeded_data.cost_category_id}" in user_driver.current_url


# --- Create, edit and delete through the UI ---

@pytest.mark.requiresDb
def test_create_cost_category_logged_in_user(user_driver, app_url, seeded_data, test_db):
    new_name = 'pytest cost category'
    submit_name_on_form(user_driver, f"{app_url}/CostCategories/Create", new_name)

    wait_for_message(user_driver, "Item saved")
    wait_for_list_row(user_driver, new_name)

    with admin_connect(test_db.name) as conn:
        row = conn.execute("SELECT orgid, appuserid FROM costcategories WHERE name = %s", (new_name,)).fetchone()
    assert row == (seeded_data.org_id, seeded_data.user_id)

@pytest.mark.requiresDb
def test_edit_cost_category_logged_in_user(user_driver, app_url, seeded_data, test_db):
    new_name = 'pytest edited cost category'
    submit_name_on_form(user_driver, f"{app_url}/CostCategories/Edit/{seeded_data.cost_category_id}", new_name)

    wait_for_message(user_driver, "Item updated")
    wait_for_list_row(user_driver, new_name)

    assert get_category_name(test_db, seeded_data.cost_category_id) == new_name

@pytest.mark.requiresDb
def test_delete_cost_category_logged_in_user(user_driver, app_url, test_db):
    # The seeded category has a cost entry, which blocks its deletion, so delete a new one
    name = 'pytest cost category to delete'
    submit_name_on_form(user_driver, f"{app_url}/CostCategories/Create", name)

    wait = WebDriverWait(user_driver, timeout=10)
    link = wait.until(EC.element_to_be_clickable(
        (By.XPATH, f"//tr[td[contains(., '{name}')]]//a[starts-with(@href, '/CostCategories/Delete/')]")
    ))
    category_id = int(urlsplit(link.get_attribute("href")).path.rsplit("/", 1)[-1])

    delete_through_ui(user_driver, f"{app_url}/CostCategories/Delete/{category_id}")

    assert name not in list_page_names(user_driver)
    assert get_category_name(test_db, category_id) is None

@pytest.mark.requiresDb
def test_cost_category_with_a_cost_entry_is_not_deleted(user_driver, app_url, test_db, seeded_data):
    category_id = seeded_data.cost_category_id
    name = get_category_name(test_db, category_id)
    user_driver.get(f"{app_url}/CostCategories/Delete/{category_id}")

    wait = WebDriverWait(user_driver, timeout=10)
    wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))).click()

    wait_for_message(user_driver, "Failed to delete item. There might be existing data")
    assert get_category_name(test_db, category_id) == name


# --- Row level security: a cost category in another of the user's orgs ---

@pytest.mark.requiresDb
def test_cost_category_list_hides_categories_from_other_orgs(user_driver, app_url, rls_categories):
    user_driver.get(f"{app_url}/CostCategories")
    wait_for_list_page(user_driver)

    assert OTHER_ORG_CATEGORY_NAME not in list_page_names(user_driver)
    assert f"/CostCategories/Details/{rls_categories.other_org_category_id}" not in user_driver.page_source

@pytest.mark.requiresDb
@pytest.mark.parametrize("action", ["Details", "Edit", "Delete"])
def test_cost_category_page_for_other_org_shows_not_found(user_driver, app_url, rls_categories, action):
    user_driver.get(f"{app_url}/CostCategories/{action}/{rls_categories.other_org_category_id}")

    wait_for_message(user_driver, "Not found")

    assert urlsplit(user_driver.current_url).path == "/CostCategories"
    assert OTHER_ORG_CATEGORY_NAME not in user_driver.page_source

@pytest.mark.requiresDb
def test_edit_post_for_other_org_cost_category_is_rejected(user_driver, app_url, test_db, rls_categories):
    category_id = rls_categories.other_org_category_id
    result = post_from_browser(user_driver, app_url, f"/CostCategories/Edit/{category_id}",
                               {"Name": "pytest hijacked category", "Description": "test"})

    # The form is shown again with the user's input
    assert urlsplit(result["url"]).path == f"/CostCategories/Edit/{category_id}", result["url"]
    assert 'value="pytest hijacked category"' in result["text"]
    assert "Not found" in result["text"]
    assert get_category_name(test_db, category_id) == OTHER_ORG_CATEGORY_NAME

@pytest.mark.requiresDb
def test_delete_post_for_other_org_cost_category_is_rejected(user_driver, app_url, test_db, rls_categories):
    category_id = rls_categories.other_org_category_id
    result = post_from_browser(user_driver, app_url, f"/CostCategories/Delete/{category_id}", {})

    assert urlsplit(result["url"]).path == "/CostCategories", result["url"]
    assert "Not found" in result["text"]
    assert get_category_name(test_db, category_id) == OTHER_ORG_CATEGORY_NAME


# --- The org's admin can change a cost category, whoever created it ---

@pytest.mark.requiresDb
def test_cost_category_by_another_user_in_active_org_is_listed(user_driver, app_url, rls_categories):
    user_driver.get(f"{app_url}/CostCategories")
    wait_for_list_page(user_driver)

    user_driver.find_element(By.XPATH, f"//td[contains(., \"{ADMIN_CATEGORY_NAME}\")]")

@pytest.mark.requiresDb
def test_edit_cost_category_by_another_user_is_allowed(user_driver, app_url, test_db, rls_categories):
    category_id = rls_categories.admin_category_id
    new_name = 'pytest edited admin category'
    submit_name_on_form(user_driver, f"{app_url}/CostCategories/Edit/{category_id}", new_name)

    wait_for_message(user_driver, "Item updated")
    wait_for_list_row(user_driver, new_name)

    assert get_category_name(test_db, category_id) == new_name

@pytest.mark.requiresDb
def test_delete_cost_category_by_another_user_is_allowed(user_driver, app_url, test_db, rls_categories):
    category_id = rls_categories.admin_category_id
    delete_through_ui(user_driver, f"{app_url}/CostCategories/Delete/{category_id}")

    assert get_category_name(test_db, category_id) is None


# --- A member who isn't the org's admin can only view cost categories ---

@pytest.mark.requiresDb
@pytest.mark.usefixtures("user_is_not_org_admin")
class TestMemberWhoIsNotTheAdmin:

    def test_list_only_offers_details(self, user_driver, app_url, seeded_data):
        user_driver.get(f"{app_url}/CostCategories")
        link = WebDriverWait(user_driver, timeout=10).until(EC.element_to_be_clickable(
            (By.XPATH, f"//a[@href='/CostCategories/Details/{seeded_data.cost_category_id}']")))

        assert link.find_element(By.XPATH, "..").text == "Details"
        for action in ("Create", "Edit", "Delete"):
            assert not user_driver.find_elements(By.XPATH, f"//a[starts-with(@href, '/CostCategories/{action}')]")

    def test_details_has_no_edit_link(self, user_driver, app_url, test_db, seeded_data):
        name = get_category_name(test_db, seeded_data.cost_category_id)
        user_driver.get(f"{app_url}/CostCategories/Details/{seeded_data.cost_category_id}")

        WebDriverWait(user_driver, timeout=10).until(
            EC.visibility_of_element_located((By.XPATH, f"//dd[contains(., '{name}')]")))
        assert not user_driver.find_elements(By.XPATH, "//a[starts-with(@href, '/CostCategories/Edit')]")

    @pytest.mark.parametrize("path", ["Create", "Edit/{id}", "Delete/{id}"])
    def test_change_pages_are_refused(self, user_driver, app_url, seeded_data, path):
        user_driver.get(f"{app_url}/CostCategories/{path.format(id=seeded_data.cost_category_id)}")

        wait_for_message(user_driver, "Action not allowed")
        assert urlsplit(user_driver.current_url).path == "/CostCategories"

    @pytest.mark.parametrize("path", ["Create", "Edit/{id}", "Delete/{id}"])
    def test_posts_are_refused(self, user_driver, app_url, test_db, seeded_data, path):
        before = get_all_categories(test_db)

        result = post_from_browser(
            user_driver, app_url, f"/CostCategories/{path.format(id=seeded_data.cost_category_id)}",
            {"Name": "pytest refused category", "Description": "test"})

        assert "Action not allowed" in result["text"]
        assert get_all_categories(test_db) == before

# cSpell:ignore parametrize usefixtures adminuserid orgid appuserid userorgs costcategories urlsplit pytest
