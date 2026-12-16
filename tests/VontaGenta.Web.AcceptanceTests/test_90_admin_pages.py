import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

# Start from home page and click on admin link
@pytest.mark.requiresDb
def test_admin_nav_link_for_admin_user(admin_driver, app_url):
    # Get app url
    admin_driver.get(app_url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(admin_driver, timeout=10)

    # Wait until the element is visible and clickable
    nav_link = wait.until(
        EC.element_to_be_clickable(admin_driver.find_element(By.XPATH, "//a[starts-with(@href, '/Admin')]"))
    )

    nav_link.click()

    assert "/Admin" in admin_driver.current_url

@pytest.mark.requiresDb
def test_admin_dashboard_page_loads_correctly_for_admin_user(admin_driver, app_url):
    url = f"{app_url}/Admin"
    admin_driver.get(url)

    # Define a timeout (e.g., maximum 10 seconds)
    wait = WebDriverWait(admin_driver, timeout=10)

    # Wait until the element is visible
    wait.until(
        EC.visibility_of_element_located((By.XPATH, "//p[contains(., 'Welcome to the admin page...')]"))
    )

    assert "/Admin" in admin_driver.current_url

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse