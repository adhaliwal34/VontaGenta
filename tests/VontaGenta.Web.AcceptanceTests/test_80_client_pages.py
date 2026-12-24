from dataclasses import dataclass

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

# Start from home page and click on clients link
@pytest.mark.requiresDb
def test_clients_nav_link_for_logged_in_user(user_driver, app_url):
    # Get app url
    user_driver.get(app_url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    nav_link = wait.until(
        EC.element_to_be_clickable(user_driver.find_element(By.XPATH, "//a[starts-with(@href, '/Clients')]"))
    )

    nav_link.click()

    assert "/Clients" in user_driver.current_url

@pytest.mark.requiresDb
def test_client_list_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Clients"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Clients/Create')]"))
    )

    assert "/Clients" in user_driver.current_url

@pytest.mark.requiresDb
def test_client_create_page_loads_correctly_for_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Clients/Create"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert "/Clients/Create" in user_driver.current_url

@pytest.mark.requiresDb
def test_client_edit_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Clients/Edit/{seeded_data.client_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    assert f"/Clients/Edit/{seeded_data.client_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_client_details_page_loads_correctly_for_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Clients/Details/{seeded_data.client_id}"
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Wait until the element is visible and clickable
    wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Clients/Edit')]"))
    )

    assert f"/Clients/Details/{seeded_data.client_id}" in user_driver.current_url

@pytest.mark.requiresDb
def test_create_client_from_list_page_logged_in_user(user_driver, app_url):
    url = f"{app_url}/Clients"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Clients/Create')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest client'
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

    assert "/Clients" in user_driver.current_url

@pytest.mark.requiresDb
def test_edit_client_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
    url = f"{app_url}/Clients"
    # Get url
    user_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(user_driver, timeout=10)

    # Find and click the link
    link = wait.until(
        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Clients/Edit/{seeded_data.client_id}' or starts-with(@href, '/Clients/Edit/{seeded_data.client_id}?')]"))
    )
    link.click()

    # Wait until the element is visible and clickable
    submit_button = wait.until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
    )

    new_name = 'pytest edited client'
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

    assert "/Clients" in user_driver.current_url


@dataclass(frozen=True)
class DeleteClients:
    without_projects_id: int
    other_org_client_id: int


@pytest.fixture(scope="module")
def delete_clients(test_db, seeded_data):
    """Creates a client with no projects, and one in an org the user belongs to but hasn't made active."""
    # The superuser bypasses row level security, so no org context is needed
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        other_org_id = create_org_membership(cursor, seeded_data.user_id, "Other client org", is_active=False)
        client_ids = [
            insert_returning_id(cursor,
                "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
                (name, "test", seeded_data.user_id, org_id))
            for name, org_id in (("Client to delete", seeded_data.org_id), ("Other org client", other_org_id))
        ]

    yield DeleteClients(*client_ids)

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM clients WHERE id = ANY(%s)", (client_ids,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (other_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (other_org_id,))


def client_exists(test_db, client_id):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT 1 FROM clients WHERE id = %s", (client_id,)).fetchone() is not None


def open_delete_page(driver, app_url, client_id):
    """Opens the client's delete page and returns its Delete button."""
    driver.get(f"{app_url}/Clients/Delete/{client_id}")
    return WebDriverWait(driver, timeout=10).until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit' and @value='Delete']"))
    )


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


@pytest.mark.requiresDb
def test_client_with_a_project_is_not_deleted(user_driver, app_url, test_db, seeded_data):
    open_delete_page(user_driver, app_url, seeded_data.client_id).click()

    wait_for_message(user_driver, "Failed to delete item. There might be existing data")
    assert client_exists(test_db, seeded_data.client_id)


@pytest.mark.requiresDb
def test_client_in_another_org_is_not_deleted(user_driver, app_url, test_db, delete_clients):
    # The other client's own delete page doesn't open, so point this one's form at it
    delete_button = open_delete_page(user_driver, app_url, delete_clients.without_projects_id)
    user_driver.execute_script(
        """const [button, id] = arguments;
           button.form.action = '/Clients/Delete/' + id;
           button.form.elements['ID'].value = id;""",
        delete_button, delete_clients.other_org_client_id)
    delete_button.click()

    wait_for_message(user_driver, "Error: Not found")
    assert client_exists(test_db, delete_clients.other_org_client_id)
    assert client_exists(test_db, delete_clients.without_projects_id)


@pytest.mark.requiresDb
def test_client_without_projects_is_deleted(user_driver, app_url, test_db, delete_clients):
    open_delete_page(user_driver, app_url, delete_clients.without_projects_id).click()

    wait_for_message(user_driver, "Item deleted")
    assert not client_exists(test_db, delete_clients.without_projects_id)


# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse appuserid orgid userorgs
