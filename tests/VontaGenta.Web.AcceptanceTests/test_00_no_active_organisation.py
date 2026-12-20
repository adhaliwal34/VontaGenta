import pytest
import json
from dataclasses import asdict
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC
from pathlib import Path

LINKS_DIR = Path(__file__).resolve().parent

# Uses the two test users created by the seeded_data fixture.
# Each class uses the no_active_orgs fixture, which disables the active orgs of
# both users and restores them when the class finishes.
# Only GET pages are tested here. POST actions are tested in test_70.

class BaseActiveOrg:
    @classmethod
    def pytest_generate_tests(cls, metafunc):
        if "not_required_link" in metafunc.fixturenames:
            metafunc.parametrize("not_required_link", cls().load_active_org_not_required_links())
        if "required_link" in metafunc.fixturenames:
            metafunc.parametrize("required_link", cls().load_active_org_required_links())

    def load_active_org_required_links(self):
        with open(LINKS_DIR / "active_org_required_links.json", "r") as f:
            return json.load(f)

    def load_active_org_not_required_links(self):
        with open(LINKS_DIR / "active_org_not_required_links.json", "r") as f:
            return json.load(f)

    def run_active_org_required_link_test(self, driver, app_url, link, seeded_data):
        # Paths hold placeholders such as {client_id} for the IDs of the test records
        driver.get(app_url + link["path"].format(**asdict(seeded_data)))

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        notification_text = 'An Organisation must be set as active before proceeding'

        # Wait until the element is visible
        wait.until(
            EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
        )

        assert "/Orgs" in driver.current_url

    def run_active_org_not_required_link_test(self, driver, app_url, link):
        # Get url
        driver.get(app_url + link["path"])

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        # Wait until the nav element is clickable
        wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Orgs')]"))
        )

        assert link["path"] in driver.current_url

@pytest.mark.requiresDb
@pytest.mark.activeOrgTest
@pytest.mark.usefixtures("no_active_orgs")
class TestActiveOrgAdmin(BaseActiveOrg):

    @pytest.mark.parametrize("driver_name", ["admin_driver"])
    def test_not_required(self, request, driver_name, not_required_link, app_url):
        driver = request.getfixturevalue(driver_name)
        self.run_active_org_not_required_link_test(driver, app_url, not_required_link)

    @pytest.mark.parametrize("driver_name", ["admin_driver"])
    def test_required(self, request, driver_name, required_link, app_url, seeded_data):
        driver = request.getfixturevalue(driver_name)
        self.run_active_org_required_link_test(driver, app_url, required_link, seeded_data)

    @pytest.mark.parametrize("driver_name", ["admin_driver"])
    def test_orgs_details_page(self, request, driver_name, app_url):
        driver = request.getfixturevalue(driver_name)
        url = f"{app_url}/Orgs"
        # Get url
        driver.get(url)

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        # Find and click the link
        link = wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Orgs/Details')]"))
        )
        link.click()

        # Wait until the element is visible and clickable
        wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Orgs/Edit')]"))
        )

        assert "/Orgs/Details" in driver.current_url

    @pytest.mark.parametrize("driver_name", ["admin_driver"])
    def test_admin_page(self, request, driver_name, app_url):
        driver = request.getfixturevalue(driver_name)
        url = f"{app_url}/Admin"
        # Get url
        driver.get(url)

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        notification_text = 'An Organisation must be set as active before proceeding'

        # Wait until the element is visible
        wait.until(
            EC.visibility_of_element_located((By.XPATH, f"//div[contains(., '{notification_text}')]"))
        )

        assert "/Orgs" in driver.current_url

@pytest.mark.requiresDb
@pytest.mark.activeOrgTest
@pytest.mark.usefixtures("no_active_orgs")
class TestActiveOrgUser(BaseActiveOrg):

    @pytest.mark.parametrize("driver_name", ["user_driver"])
    def test_not_required(self, request, driver_name, not_required_link, app_url):
        driver = request.getfixturevalue(driver_name)
        self.run_active_org_not_required_link_test(driver, app_url, not_required_link)

    @pytest.mark.parametrize("driver_name", ["user_driver"])
    def test_required(self, request, driver_name, required_link, app_url, seeded_data):
        driver = request.getfixturevalue(driver_name)
        self.run_active_org_required_link_test(driver, app_url, required_link, seeded_data)

    @pytest.mark.parametrize("driver_name", ["user_driver"])
    def test_orgs_details_page(self, request, driver_name, app_url):
        driver = request.getfixturevalue(driver_name)
        url = f"{app_url}/Orgs"
        # Get url
        driver.get(url)

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        # Find and click the link
        link = wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Orgs/Details')]"))
        )
        link.click()

        # Wait until the element is visible and clickable
        wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Orgs/Edit')]"))
        )

        assert "/Orgs/Details" in driver.current_url

    @pytest.mark.parametrize("driver_name", ["user_driver"])
    def test_admin_page(self, request, driver_name, app_url):
        driver = request.getfixturevalue(driver_name)
        url = f"{app_url}/Admin"
        # Get url
        driver.get(url)

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)

        wait.until(
            EC.visibility_of_element_located((By.XPATH, "//p[contains(., 'You do not have access to this resource.')]"))
        )

        assert "Identity/Account/AccessDenied" in driver.current_url

# cSpell:ignore parametrize getfixturevalue geckodriver usefixtures autouse metafunc fixturenames