import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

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

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse