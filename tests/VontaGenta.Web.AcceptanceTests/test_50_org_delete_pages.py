"""Deleting an org that has an unanswered invite.

The invite is deleted with the org. If other data, such as a client, blocks the
delete, the org keeps its invite and its members.

The orgs fixture creates, for this module, two orgs owned by the normal user,
each with an invite to the admin. One of them also has a client.
"""

from dataclasses import dataclass

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership

DELETED_MESSAGE = "Item deleted"
BLOCKED_MESSAGE = "Failed to delete the org. Existing data might be blocking the deletion."


@dataclass(frozen=True)
class Orgs:
    with_invite_id: int
    with_invite_and_client_id: int


@pytest.fixture(scope="module")
def orgs(test_db, seeded_data):
    """Creates the orgs for this module, and removes what's left of them afterwards."""
    # The superuser connection doesn't need an org context
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        with_invite_id = create_org_membership(cursor, seeded_data.user_id, "Org with invite", is_active=False)
        with_invite_and_client_id = create_org_membership(
            cursor, seeded_data.user_id, "Org with invite and client", is_active=False)

        org_ids = [with_invite_id, with_invite_and_client_id]
        for org_id in org_ids:
            cursor.execute("INSERT INTO orginvites (touserid, orgid) VALUES (%s, %s)", (seeded_data.admin_id, org_id))

        cursor.execute(
            "INSERT INTO clients (name, description, appuserid, orgid) VALUES (%s, %s, %s, %s)",
            ("Blocking client", "test", seeded_data.user_id, with_invite_and_client_id))

    yield Orgs(with_invite_id=with_invite_id, with_invite_and_client_id=with_invite_and_client_id)

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM clients WHERE orgid = ANY(%s)", (org_ids,))
        cursor.execute("DELETE FROM orginvites WHERE orgid = ANY(%s)", (org_ids,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = ANY(%s)", (org_ids,))
        cursor.execute("DELETE FROM orgs WHERE id = ANY(%s)", (org_ids,))


def count_org_rows(test_db, org_id):
    """The number of org, membership and invite rows the org has."""
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            """SELECT (SELECT count(*) FROM orgs WHERE id = %(id)s),
                      (SELECT count(*) FROM userorgs WHERE orgid = %(id)s),
                      (SELECT count(*) FROM orginvites WHERE orgid = %(id)s)""",
            {"id": org_id}).fetchone()


def delete_org(driver, app_url, org_id):
    driver.get(f"{app_url}/Orgs/Delete/{org_id}")
    WebDriverWait(driver, timeout=10).until(
        EC.element_to_be_clickable((By.XPATH, "//input[@type='submit' and @value='Delete']"))
    ).click()


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


@pytest.mark.requiresDb
class TestDeleteOrgWithInvite:

    def test_invite_is_deleted_with_the_org(self, user_driver, app_url, test_db, orgs):
        assert count_org_rows(test_db, orgs.with_invite_id) == (1, 1, 1)

        delete_org(user_driver, app_url, orgs.with_invite_id)

        wait_for_message(user_driver, DELETED_MESSAGE)
        assert count_org_rows(test_db, orgs.with_invite_id) == (0, 0, 0)

    def test_blocked_delete_keeps_the_invite_and_membership(self, user_driver, app_url, test_db, orgs):
        delete_org(user_driver, app_url, orgs.with_invite_and_client_id)

        wait_for_message(user_driver, BLOCKED_MESSAGE)
        assert count_org_rows(test_db, orgs.with_invite_and_client_id) == (1, 1, 1)

# cSpell:ignore orginvites touserid userorgs orgid appuserid
