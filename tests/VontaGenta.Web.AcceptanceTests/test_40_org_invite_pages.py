"""Declining an org invite when the user has no active org.

DeleteInviteConfirmation and DeleteInvite are marked [AllowNoActiveOrg], so a
user who isn't in any org yet can turn down an invite. The no_active_orgs
fixture turns off both test users' active orgs for the class.

The org_invites fixture creates, for this module:

- an org owned by the admin, which the normal user isn't a member of, with an
  invite to the normal user. The test declines this one.
- an org owned by the normal user with an invite to the admin. The normal user
  must not be able to open the decline page for someone else's invite.
"""

from dataclasses import dataclass
from urllib.parse import urlsplit

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership, insert_returning_id

INVITING_ORG_NAME = "Inviting org"
DECLINED_MESSAGE = "Invite ignored. The inviter was not informed."
NO_ACTIVE_ORG_MESSAGE = "An Organisation must be set as active before proceeding"
NOT_FOUND_MESSAGE = "Invite not found"

# Serial IDs start at 1, so no invite has this ID
MISSING_INVITE_ID = 0


@dataclass(frozen=True)
class OrgInvites:
    invite_to_user_id: int
    invite_to_admin_id: int


@pytest.fixture(scope="module")
def org_invites(test_db, seeded_data):
    """Creates the orgs and invites for this module, and removes them afterwards."""
    # The superuser connection doesn't need an org context
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        inviting_org_id = create_org_membership(cursor, seeded_data.admin_id, INVITING_ORG_NAME, is_active=False)
        invite_to_user_id = insert_returning_id(cursor,
            "INSERT INTO orginvites (touserid, orgid) VALUES (%s, %s)",
            (seeded_data.user_id, inviting_org_id))

        user_org_id = create_org_membership(cursor, seeded_data.user_id, "User's inviting org", is_active=False)
        invite_to_admin_id = insert_returning_id(cursor,
            "INSERT INTO orginvites (touserid, orgid) VALUES (%s, %s)",
            (seeded_data.admin_id, user_org_id))

    yield OrgInvites(invite_to_user_id=invite_to_user_id, invite_to_admin_id=invite_to_admin_id)

    org_ids = [inviting_org_id, user_org_id]
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM orginvites WHERE orgid = ANY(%s)", (org_ids,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = ANY(%s)", (org_ids,))
        cursor.execute("DELETE FROM orgs WHERE id = ANY(%s)", (org_ids,))


def invite_exists(test_db, invite_id):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT 1 FROM orginvites WHERE id = %s", (invite_id,)).fetchone() is not None


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def assert_on_orgs_index(driver):
    """The browser is on the orgs list, not the no-active-org redirect."""
    url = urlsplit(driver.current_url)
    assert url.path in ("/Orgs", "/Orgs/Index"), driver.current_url
    assert "error=1" not in url.query, driver.current_url


@pytest.mark.requiresDb
@pytest.mark.activeOrgTest
@pytest.mark.usefixtures("no_active_orgs")
class TestDeclineInviteWithoutActiveOrg:

    def test_user_can_decline_invite(self, user_driver, app_url, test_db, org_invites):
        driver = user_driver
        wait = WebDriverWait(driver, timeout=10)

        driver.get(f"{app_url}/Orgs")
        ignore_button = wait.until(EC.element_to_be_clickable(
            (By.XPATH, f"//tr[td[contains(., \"{INVITING_ORG_NAME}\")]]//button[text()='Ignore']")))
        ignore_button.click()

        delete_button = wait.until(EC.element_to_be_clickable((By.XPATH, "//input[@type='submit' and @value='Delete']")))
        assert "/Orgs/DeleteInviteConfirmation" in driver.current_url
        delete_button.click()

        wait_for_message(driver, DECLINED_MESSAGE)
        assert_on_orgs_index(driver)
        # The result of declining comes first, then the reminder that the orgs page adds
        alerts = driver.find_elements(By.CSS_SELECTOR, ".alert-success")
        assert [alert.text.strip() for alert in alerts] == [DECLINED_MESSAGE, NO_ACTIVE_ORG_MESSAGE]
        assert not invite_exists(test_db, org_invites.invite_to_user_id)

    @pytest.mark.parametrize("invite", ["someone_else", "missing"])
    def test_cannot_open_decline_page_for_other_invites(self, user_driver, app_url, test_db, org_invites, invite):
        driver = user_driver
        invite_id = org_invites.invite_to_admin_id if invite == "someone_else" else MISSING_INVITE_ID

        driver.get(f"{app_url}/Orgs/DeleteInviteConfirmation/{invite_id}")

        wait_for_message(driver, NOT_FOUND_MESSAGE)
        assert_on_orgs_index(driver)
        if invite == "someone_else":
            assert invite_exists(test_db, invite_id)

# cSpell:ignore parametrize usefixtures orginvites touserid userorgs orgid
