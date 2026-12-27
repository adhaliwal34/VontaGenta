import os
from datetime import datetime

import pytest
from selenium import webdriver
from selenium.webdriver.chrome.service import Service as ChromeService
from webdriver_manager.chrome import ChromeDriverManager
from selenium.webdriver.firefox.service import Service as FirefoxService
from webdriver_manager.firefox import GeckoDriverManager
from selenium.webdriver.edge.service import Service as EdgeService
from webdriver_manager.microsoft import EdgeChromiumDriverManager
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import (TESTS_DIR, ServerUnavailable, admin_connect, build_app, build_migrations, check_server,
                            create_throwaway_database, drop_throwaway_database, running_app)
from db_data_management import (disable_active_orgs, generate_credentials, insert_test_data,
                                restore_active_orgs)

# Headless browsers get a fixed desktop size instead of being maximised. In a
# narrow window the navigation links would be hidden in a menu.
HEADLESS_WIDTH = 1920
HEADLESS_HEIGHT = 1080


def pytest_addoption(parser):
    parser.addoption(
        "--browser",
        action="store",
        default="firefox",
        help="Browser choice: chrome, firefox, or edge"
    )
    parser.addoption(
        "--headed",
        action="store_true",
        help="Show the browser windows. They are hidden by default, so they don't take the focus."
    )

def pytest_html_report_title(report):
    report.title = "Project Management Application Test"

# Only tests that need the app request these fixtures, so a run of just the
# controller source checks doesn't build anything or touch the database.

@pytest.fixture(scope="session")
def app_dll():
    """Builds VontaGenta once per session."""
    return build_app()

@pytest.fixture(scope="session")
def test_db():
    """A database set up with the migrations, dropped when the session ends."""
    # Stop the whole run with one clear message rather than failing every test
    try:
        check_server()
    except ServerUnavailable as error:
        pytest.exit(str(error), returncode=pytest.ExitCode.USAGE_ERROR)

    db = create_throwaway_database(build_migrations())
    try:
        yield db
    finally:
        drop_throwaway_database(db)

# Avoid base_url name because of name clash with pytest built-in
@pytest.fixture(scope="session")
def app_url(test_db, app_dll):
    """Starts the app against test_db and stops it before the database is dropped."""
    log_dir = TESTS_DIR / "reports"
    log_dir.mkdir(exist_ok=True)
    log_path = log_dir / f"app_{datetime.now():%Y%m%d_%H%M%S}.log"

    with running_app(app_dll, test_db, log_path) as url:
        yield url

@pytest.fixture(scope="session")
def user_credentials():
    return generate_credentials("user")

@pytest.fixture(scope="session")
def admin_credentials():
    return generate_credentials("admin")

@pytest.fixture(scope="session")
def seeded_data(app_url, app_dll, test_db, user_credentials, admin_credentials):
    """Creates the test users and records once per session and returns their IDs."""
    print("\nInserting initial data into the DB...")
    return insert_test_data(test_db, app_dll, user_credentials, admin_credentials)


@pytest.fixture(scope="class")
def no_active_orgs(test_db, seeded_data):
    """Deactivates both test users' orgs for a test class, then reactivates them.

    Depends on seeded_data so the data setup, which activates the orgs, has
    already run and can't undo this.
    """
    print("\n[DB SETUP] Disabling active orgs...")
    previously_active = disable_active_orgs(test_db, [seeded_data.user_id, seeded_data.admin_id])

    yield

    # Later tests need the active orgs back
    print("\n[DB TEAR DOWN] Restoring active orgs...")
    restore_active_orgs(test_db, previously_active)

def add_chromium_window_arguments(options, headed):
    if headed:
        options.add_argument("--start-maximized")
    else:
        options.add_argument("--headless=new")
        options.add_argument(f"--window-size={HEADLESS_WIDTH},{HEADLESS_HEIGHT}")


def start_browser(browser_name, headed):
    # The app's certificate doesn't match 127.0.0.1, so accept it
    if browser_name == "chrome":
        options = webdriver.ChromeOptions()
        add_chromium_window_arguments(options, headed)
        options.add_argument("--allow-running-insecure-content")
        # Chrome's sandbox doesn't work as root, for example in a container
        if hasattr(os, "geteuid") and os.geteuid() == 0:
            options.add_argument("--no-sandbox")
        options.accept_insecure_certs = True
        # Selenium's own variable for a driver that's already installed
        driver_path = os.environ.get("SE_CHROMEDRIVER") or ChromeDriverManager().install()
        return webdriver.Chrome(service=ChromeService(driver_path), options=options)

    if browser_name == "firefox":
        options = webdriver.FirefoxOptions()
        if not headed:
            options.add_argument("-headless")
            options.add_argument(f"--width={HEADLESS_WIDTH}")
            options.add_argument(f"--height={HEADLESS_HEIGHT}")
        options.accept_insecure_certs = True
        driver = webdriver.Firefox(service=FirefoxService(GeckoDriverManager().install()), options=options)
        if headed:
            driver.maximize_window()
        return driver

    if browser_name == "edge":
        options = webdriver.EdgeOptions()
        add_chromium_window_arguments(options, headed)
        options.accept_insecure_certs = True
        return webdriver.Edge(service=EdgeService(EdgeChromiumDriverManager().install()), options=options)

    raise pytest.UsageError(f"--browser={browser_name} is not supported. Choose 'chrome', 'firefox', or 'edge'.")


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


def logged_in_driver(request, app_url, credentials):
    """Opens a browser, logs in, yields the driver, then logs out and closes it."""
    driver = start_browser(request.config.getoption("--browser").lower(), request.config.getoption("--headed"))

    try:
        driver.get(f"{app_url}/Identity/Account/Login")

        # Define a timeout (e.g., maximum 10 seconds)
        wait = WebDriverWait(driver, timeout=10)
        logout_button = EC.element_to_be_clickable((By.XPATH, "//button[text()='Logout']"))

        # Wait until the input is visible and clickable
        email_input = wait.until(
            EC.element_to_be_clickable((By.NAME, "Input.Email"))
        )

        email_input.send_keys(credentials.email)
        driver.find_element(By.NAME, "Input.Password").send_keys(credentials.password)
        driver.find_element(By.CSS_SELECTOR, "button[type=submit]").click()

        # Opening another page before the login finishes could cancel it
        wait.until(logout_button, f"The login as {credentials.email} didn't finish")

        yield driver

        # Logout
        wait.until(logout_button).click()

        wait.until(
            EC.element_to_be_clickable((By.XPATH, "//a[starts-with(@href, '/Identity/Account/Login')]"))
        )
    finally:
        driver.quit()


@pytest.fixture(scope="session")
def admin_driver(request, app_url, admin_credentials, seeded_data):
    yield from logged_in_driver(request, app_url, admin_credentials)

@pytest.fixture(scope="session")
def user_driver(request, app_url, user_credentials, seeded_data):
    yield from logged_in_driver(request, app_url, user_credentials)

# cSpell:ignore getfixturevalue geckodriver usefixtures autouse maximize maximized addoption userorgs appuserid orgid adminuserid
