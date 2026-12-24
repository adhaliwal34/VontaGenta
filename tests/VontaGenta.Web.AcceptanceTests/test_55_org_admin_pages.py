"""Only an org's admin can edit it, delete it, send invites, make someone else the admin and choose its finance members.

The admin can't leave until they've handed the role over.

The org fixture creates, for each test, an org that the normal user created but
whose admin is the admin user. Both are members. So the normal user is refused,
although they created the org, and the admin user isn't.
"""

import pytest
from selenium.webdriver.common.by import By
from selenium.webdriver.support.ui import Select, WebDriverWait
from selenium.webdriver.support import expected_conditions as EC

from app_under_test import admin_connect
from db_data_management import create_org_membership

ORG_NAME = "Org with another admin"
NOT_ALLOWED_MESSAGE = "Error: Action not allowed"
ADMIN_CANNOT_LEAVE_MESSAGE = "Make another member the admin before you leave."

# Runs in the page. fetch follows the redirect, so the text is the page it ended up on.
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


@pytest.fixture
def org_id(test_db, seeded_data):
    """Creates the org for one test, and removes what's left of it afterwards."""
    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        new_org_id = create_org_membership(cursor, seeded_data.admin_id, ORG_NAME, is_active=False)
        cursor.execute("INSERT INTO userorgs (appuserid, orgid) VALUES (%s, %s)", (seeded_data.user_id, new_org_id))
        cursor.execute("UPDATE orgs SET appuserid = %s WHERE id = %s", (seeded_data.user_id, new_org_id))

    yield new_org_id

    with admin_connect(test_db.name) as conn, conn.transaction(), conn.cursor() as cursor:
        cursor.execute("DELETE FROM orginvites WHERE orgid = %s", (new_org_id,))
        cursor.execute("DELETE FROM userorgs WHERE orgid = %s", (new_org_id,))
        cursor.execute("DELETE FROM orgs WHERE id = %s", (new_org_id,))


def get_org(test_db, org_id):
    """The org's name, and its number of members and invites. None if it doesn't exist."""
    with admin_connect(test_db.name) as conn:
        return conn.execute(
            """SELECT name,
                      (SELECT count(*) FROM userorgs WHERE orgid = orgs.id),
                      (SELECT count(*) FROM orginvites WHERE orgid = orgs.id)
               FROM orgs WHERE id = %s""",
            (org_id,)).fetchone()


def get_admin_id(test_db, org_id):
    with admin_connect(test_db.name) as conn:
        return conn.execute("SELECT adminuserid FROM orgs WHERE id = %s", (org_id,)).fetchone()[0]


def get_finance_user_ids(test_db, org_id):
    with admin_connect(test_db.name) as conn:
        rows = conn.execute("SELECT appuserid FROM userorgroles WHERE orgid = %s AND role = 'finance'", (org_id,)).fetchall()
    return [row[0] for row in rows]


def post_from_browser(driver, app_url, path, fields):
    """POSTs a form to the app from the logged-in browser and returns the page it ended up on."""
    # Any page that renders the layout has a token in its logout form
    driver.get(f"{app_url}/Orgs")
    driver.set_script_timeout(30)
    result = driver.execute_async_script(POST_SCRIPT, path, fields)
    assert "error" not in result, result["error"]
    assert result["status"] == 200, result["url"]
    return result


def wait_for_message(driver, text):
    WebDriverWait(driver, timeout=10).until(
        EC.visibility_of_element_located((By.XPATH, f"//div[contains(., \"{text}\")]"))
    )


def org_links(driver, app_url, org_id):
    """The text of the links to this org on the orgs list."""
    driver.get(f"{app_url}/Orgs")
    WebDriverWait(driver, timeout=10).until(EC.presence_of_element_located((By.XPATH, f"//td[contains(., '{ORG_NAME}')]")))
    return [link.text for link in driver.find_elements(By.XPATH, f"//a[starts-with(@href, '/Orgs/') and contains(@href, '/{org_id}')]")]


@pytest.mark.requiresDb
class TestMemberWhoIsNotTheAdmin:

    def test_list_only_offers_leaving(self, user_driver, app_url, org_id):
        assert org_links(user_driver, app_url, org_id) == ["Leave"]

    def test_details_shows_the_admin_and_no_edit_link(self, user_driver, app_url, org_id):
        user_driver.get(f"{app_url}/Orgs/Details/{org_id}")

        admin_name = WebDriverWait(user_driver, timeout=10).until(EC.visibility_of_element_located(
            (By.XPATH, "//dt[normalize-space()='Admin']/following-sibling::dd[1]")))
        creator_name = user_driver.find_element(
            By.XPATH, "//dt[normalize-space()='Creator']/following-sibling::dd[1]")
        assert admin_name.text == "Test Admin"
        assert creator_name.text == "Test User"
        assert not user_driver.find_elements(By.XPATH, "//a[starts-with(@href, '/Orgs/Edit')]")

    @pytest.mark.parametrize("action", ["Edit", "Delete", "AddInvites", "ChangeAdmin", "FinanceMembers"])
    def test_admin_pages_are_refused(self, user_driver, app_url, org_id, action):
        user_driver.get(f"{app_url}/Orgs/{action}/{org_id}")

        wait_for_message(user_driver, NOT_ALLOWED_MESSAGE)
        assert f"/Orgs/{action}" not in user_driver.current_url

    @pytest.mark.parametrize("action, fields", [
        ("Edit", {"Name": "Changed", "Description": "changed"}),
        ("Edit", {"Name": ""}),
        ("Delete", {}),
        ("AddInvites", {"emailsToInvite": "someone@vontagenta.test"}),
        ("ChangeAdmin", {"NewAdminUserID": "{user_id}"}),
        ("ChangeAdmin", {}),
        ("AddFinanceMember", {"memberUserId": "{user_id}"}),
    ], ids=["edit", "invalid_edit", "delete", "invite", "change_admin", "invalid_change_admin", "add_finance_member"])
    def test_posts_are_refused(self, user_driver, app_url, test_db, seeded_data, org_id, action, fields):
        fields = {name: value.format(user_id=seeded_data.user_id) for name, value in fields.items()}
        result = post_from_browser(user_driver, app_url, f"/Orgs/{action}/{org_id}", fields)

        assert NOT_ALLOWED_MESSAGE in result["text"]
        assert get_org(test_db, org_id) == (ORG_NAME, 2, 0)
        assert get_admin_id(test_db, org_id) == seeded_data.admin_id
        assert get_finance_user_ids(test_db, org_id) == []

    def test_removing_a_finance_member_is_refused(self, user_driver, app_url, test_db, seeded_data, org_id):
        with admin_connect(test_db.name) as conn:
            conn.execute("INSERT INTO userorgroles (appuserid, orgid, role) VALUES (%s, %s, 'finance')", (seeded_data.user_id, org_id))

        # Having the finance role doesn't let a member change who has it
        result = post_from_browser(
            user_driver, app_url, f"/Orgs/RemoveFinanceMember/{org_id}", {"memberUserId": seeded_data.user_id})

        assert NOT_ALLOWED_MESSAGE in result["text"]
        assert get_finance_user_ids(test_db, org_id) == [seeded_data.user_id]

    def test_member_can_leave(self, user_driver, app_url, test_db, org_id):
        user_driver.get(f"{app_url}/Orgs/Leave/{org_id}")
        WebDriverWait(user_driver, timeout=10).until(
            EC.element_to_be_clickable((By.XPATH, "//input[@type='submit' and @value='Leave']"))).click()

        wait_for_message(user_driver, "Left organisation")
        assert get_org(test_db, org_id) == (ORG_NAME, 1, 0)


@pytest.mark.requiresDb
class TestAdminWhoIsNotTheCreator:

    def test_list_offers_the_admin_actions(self, admin_driver, app_url, org_id):
        assert org_links(admin_driver, app_url, org_id) == ["Edit", "Details", "Delete", "Invite to org", "Change admin", "Finance members"]

    def test_admin_can_edit(self, admin_driver, app_url, test_db, org_id):
        admin_driver.get(f"{app_url}/Orgs/Edit/{org_id}")
        name = WebDriverWait(admin_driver, timeout=10).until(EC.element_to_be_clickable((By.ID, "Name")))
        name.clear()
        name.send_keys("Renamed org")
        name.submit()

        wait_for_message(admin_driver, "Item updated")
        assert get_org(test_db, org_id) == ("Renamed org", 2, 0)

    def test_admin_can_delete(self, admin_driver, app_url, test_db, org_id):
        admin_driver.get(f"{app_url}/Orgs/Delete/{org_id}")
        WebDriverWait(admin_driver, timeout=10).until(
            EC.element_to_be_clickable((By.XPATH, "//input[@type='submit' and @value='Delete']"))).click()

        wait_for_message(admin_driver, "Item deleted")
        assert get_org(test_db, org_id) is None

    def test_admin_cannot_leave(self, admin_driver, app_url, test_db, org_id):
        admin_driver.get(f"{app_url}/Orgs/Leave/{org_id}")
        wait_for_message(admin_driver, ADMIN_CANNOT_LEAVE_MESSAGE)
        assert "/Orgs/Leave" not in admin_driver.current_url

        result = post_from_browser(admin_driver, app_url, f"/Orgs/Leave/{org_id}", {})
        assert ADMIN_CANNOT_LEAVE_MESSAGE in result["text"]
        assert get_org(test_db, org_id) == (ORG_NAME, 2, 0)


@pytest.mark.requiresDb
class TestChangeAdmin:

    def test_handing_over_moves_the_rights(self, user_driver, admin_driver, app_url, test_db, seeded_data, user_credentials, org_id):
        admin_driver.get(f"{app_url}/Orgs/ChangeAdmin/{org_id}")
        select = Select(WebDriverWait(admin_driver, timeout=10).until(
            EC.element_to_be_clickable((By.ID, "NewAdminUserID"))))
        member = f"Test User ({user_credentials.email})"
        # The current admin isn't offered
        assert [option.text for option in select.options] == ["Choose a member", member]
        select.select_by_visible_text(member)
        admin_driver.find_element(By.XPATH, "//input[@type='submit' and @value='Change admin']").click()

        wait_for_message(admin_driver, "Admin changed")
        assert get_admin_id(test_db, org_id) == seeded_data.user_id
        assert org_links(admin_driver, app_url, org_id) == ["Leave"]
        assert "Change admin" in org_links(user_driver, app_url, org_id)

        # The old admin has lost the rights, but can now leave
        result = post_from_browser(admin_driver, app_url, f"/Orgs/Edit/{org_id}", {"Name": "Changed"})
        assert NOT_ALLOWED_MESSAGE in result["text"]
        result = post_from_browser(admin_driver, app_url, f"/Orgs/Leave/{org_id}", {})
        assert "Left organisation" in result["text"]
        assert get_org(test_db, org_id) == (ORG_NAME, 1, 0)

    def test_a_member_must_be_chosen(self, admin_driver, app_url, test_db, seeded_data, org_id):
        # Posted directly, because the browser's validation stops the form being sent
        result = post_from_browser(admin_driver, app_url, f"/Orgs/ChangeAdmin/{org_id}", {})

        assert "Choose the new admin." in result["text"]
        assert "Choose a member" in result["text"]
        assert get_admin_id(test_db, org_id) == seeded_data.admin_id

    def test_someone_outside_the_org_is_refused(self, admin_driver, app_url, test_db, seeded_data, org_id):
        with admin_connect(test_db.name) as conn:
            conn.execute("DELETE FROM userorgs WHERE orgid = %s AND appuserid = %s", (org_id, seeded_data.user_id))

        result = post_from_browser(
            admin_driver, app_url, f"/Orgs/ChangeAdmin/{org_id}", {"NewAdminUserID": seeded_data.user_id})

        assert "The new admin must be a member of the org." in result["text"]
        assert get_admin_id(test_db, org_id) == seeded_data.admin_id

        # With nobody to hand over to, the page says so
        admin_driver.get(f"{app_url}/Orgs/ChangeAdmin/{org_id}")
        WebDriverWait(admin_driver, timeout=10).until(
            EC.visibility_of_element_located((By.XPATH, "//p[contains(., 'This org has no other members.')]")))
        assert not admin_driver.find_elements(By.ID, "NewAdminUserID")


@pytest.mark.requiresDb
class TestFinanceMembers:

    @staticmethod
    def rows(driver):
        """The name, email, access and button text of each member on the page."""
        WebDriverWait(driver, timeout=10).until(
            EC.visibility_of_element_located((By.XPATH, "//h1[normalize-space()='Finance members']")))
        return [tuple(cell.text for cell in row.find_elements(By.TAG_NAME, "td"))
                for row in driver.find_elements(By.CSS_SELECTOR, "table tbody tr")]

    def test_admin_can_add_and_remove_a_member(
            self, admin_driver, app_url, test_db, seeded_data, user_credentials, admin_credentials, org_id):
        admin_row = ("Test Admin", admin_credentials.email, "Always (admin)", "")
        admin_driver.get(f"{app_url}/Orgs")
        WebDriverWait(admin_driver, timeout=10).until(
            EC.element_to_be_clickable((By.CSS_SELECTOR, f"a[href='/Orgs/FinanceMembers/{org_id}']"))).click()
        assert self.rows(admin_driver) == [admin_row, ("Test User", user_credentials.email, "No", "Add")]

        admin_driver.find_element(By.XPATH, "//button[normalize-space()='Add']").click()
        wait_for_message(admin_driver, "Finance member added")
        assert self.rows(admin_driver) == [admin_row, ("Test User", user_credentials.email, "Yes", "Remove")]
        assert get_finance_user_ids(test_db, org_id) == [seeded_data.user_id]

        admin_driver.find_element(By.XPATH, "//button[normalize-space()='Remove']").click()
        wait_for_message(admin_driver, "Finance member removed")
        assert self.rows(admin_driver) == [admin_row, ("Test User", user_credentials.email, "No", "Add")]
        assert get_finance_user_ids(test_db, org_id) == []

    def test_someone_outside_the_org_is_refused(self, admin_driver, app_url, test_db, seeded_data, org_id):
        with admin_connect(test_db.name) as conn:
            conn.execute("DELETE FROM userorgs WHERE orgid = %s AND appuserid = %s", (org_id, seeded_data.user_id))

        result = post_from_browser(
            admin_driver, app_url, f"/Orgs/AddFinanceMember/{org_id}", {"memberUserId": seeded_data.user_id})

        assert "Only members of the org can have the finance role." in result["text"]
        assert get_finance_user_ids(test_db, org_id) == []

# cSpell:ignore parametrize antiforgery orginvites userorgs userorgroles orgid appuserid adminuserid
