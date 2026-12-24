"""POST actions that need an active org must redirect to /Orgs?error=1 when there isn't one.

Logs in as the normal user with no active org and POSTs to each action from
inside the browser, so the login cookie is sent. The request carries only the
antiforgery token. Every guarded action checks the active org before anything
else, so an empty form is enough to reach the check.

SetActiveOrg, Orgs/Create, AcceptInvite and DeleteInvite aren't listed: they
must work without an active org.
"""

from dataclasses import asdict
from urllib.parse import urlsplit

import pytest

# {placeholders} are fields of SeededData
POST_ACTIONS = [
    "/Clients/Create",
    "/Clients/Edit/{client_id}",
    "/Clients/Delete/{client_id}",
    "/CostCategories/Create",
    "/CostCategories/Edit/{cost_category_id}",
    "/CostCategories/Delete/{cost_category_id}",
    "/CostEntries/Create",
    "/CostEntries/Edit/{cost_entry_id}",
    "/CostEntries/Delete/{cost_entry_id}",
    "/Orgs/Edit/{org_id}",
    "/Orgs/Delete/{org_id}",
    "/Orgs/AddInvites/{org_id}",
    "/Orgs/ChangeAdmin/{org_id}",
    "/Orgs/AddFinanceMember/{org_id}",
    "/Orgs/RemoveFinanceMember/{org_id}",
    "/Orgs/Leave/{org_id}",
    "/Projects/Create",
    "/Projects/Edit/{project_id}",
    "/Projects/Delete/{project_id}",
    "/Revenues/Create",
    "/Revenues/Edit/{revenue_id}",
    "/Revenues/Delete/{revenue_id}",
    "/Timesheets/Create",
    "/Timesheets/Edit/{timesheet_id}",
    "/Timesheets/Delete/{timesheet_id}",
]

# Runs in the page. fetch follows the redirect, so the result's url is where it ended up.
POST_SCRIPT = """
const [path, done] = arguments;
const tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
if (!tokenInput) {
    done({error: 'No antiforgery token on ' + location.pathname});
    return;
}
fetch(path, {
    method: 'POST',
    credentials: 'same-origin',
    body: new URLSearchParams({__RequestVerificationToken: tokenInput.value}),
})
    .then(response => done({status: response.status, url: response.url}))
    .catch(error => done({error: String(error)}));
"""


@pytest.mark.requiresDb
@pytest.mark.activeOrgRedirectOnPostTest
@pytest.mark.usefixtures("no_active_orgs")
class TestRedirectsIfNoActiveOrgOnPost:

    @pytest.mark.parametrize("path_template", POST_ACTIONS)
    def test_post_redirects_to_orgs(self, user_driver, app_url, seeded_data, path_template):
        path = path_template.format(**asdict(seeded_data))

        # Any page that renders the layout has a token in its logout form.
        # /Orgs doesn't need an active org itself.
        user_driver.get(f"{app_url}/Orgs")
        user_driver.set_script_timeout(30)
        result = user_driver.execute_async_script(POST_SCRIPT, path)

        assert "error" not in result, result["error"]
        final_url = urlsplit(result["url"])
        assert (final_url.path, final_url.query) == ("/Orgs", "error=1"), (
            f"POST {path} ended at {result['url']} (status {result['status']}), "
            "not /Orgs?error=1"
        )

# cSpell:ignore parametrize usefixtures antiforgery
