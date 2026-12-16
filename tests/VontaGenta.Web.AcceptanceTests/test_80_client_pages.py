import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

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

# client delete will only work when all child items are deleted
#@pytest.mark.requiresDb
#def test_delete_client_from_list_page_logged_in_user(user_driver, app_url, seeded_data):
#    url = f"{app_url}/Clients"
#    # Get url
#    user_driver.get(url)
#
#    # Define a timeout (e.g., maximum 10 seconds)
#    wait = WebDriverWait(user_driver, timeout=10)
#
#    # Find and click the link
#    link = wait.until(
#        EC.element_to_be_clickable((By.XPATH, f"//a[@href='/Clients/Delete/{seeded_data.client_id}' or starts-with(@href, '/Clients/Delete/{seeded_data.client_id}?')]"))
#    )
#    link.click()
#
#    # Wait until the element is visible and clickable
#    submit_button = wait.until(
#        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit']"))
#    )
#    submit_button.click()
#
#    notification_text = 'Item deleted'
#    # Define a timeout (e.g., maximum 10 seconds)
#    wait = WebDriverWait(user_driver, timeout=10)
#
#    # Wait until the element is visible
#    wait.until(
#        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
#    )
#
#    assert "/Clients" in user_driver.current_url

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse
