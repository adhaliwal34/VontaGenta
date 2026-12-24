"""The Register page when registration fails.

The forms are posted without an hCaptcha response, so the app rejects them
without contacting hCaptcha, and no user is created.
"""

import re

import pytest

from app_under_test import admin_connect

EMAIL = "pytest-register@example.com"

# Runs in the page. Loads the Register page for its token, then posts the form.
# Loading it with fetch doesn't run the page's hCaptcha script.
REGISTER_SCRIPT = """
const [path, fields, done] = arguments;
(async () => {
    const page = await (await fetch(path, {credentials: 'same-origin'})).text();
    const form = new DOMParser().parseFromString(page, 'text/html').getElementById('registerForm');
    const token = form.querySelector('input[name="__RequestVerificationToken"]').value;
    const response = await fetch(path, {
        method: 'POST',
        credentials: 'same-origin',
        body: new URLSearchParams({...fields, __RequestVerificationToken: token}),
    });
    return {status: response.status, text: await response.text()};
})().then(done, error => done({error: String(error)}));
"""


@pytest.mark.requiresDb
@pytest.mark.parametrize("confirm_password, message", [
    ("Passw0rd!", "Error validating hCaptcha, please try again."),
    ("different", "The password and confirmation password do not match."),
], ids=["failed_hcaptcha", "invalid_form"])
def test_failed_registration_keeps_the_time_zones(user_driver, app_url, test_db, confirm_password, message):
    with admin_connect(test_db.name) as conn:
        time_zones = conn.execute("SELECT id, zoneid FROM apptimezones").fetchall()
    singapore_id = next(id for id, zone in time_zones if zone == "Asia/Singapore")

    user_driver.get(app_url)
    user_driver.set_script_timeout(30)
    result = user_driver.execute_async_script(REGISTER_SCRIPT, "/Identity/Account/Register", {
        "Input.Email": EMAIL,
        "Input.Password": "Passw0rd!",
        "Input.ConfirmPassword": confirm_password,
        "Input.FirstNames": "Test",
        "Input.LastName": "User",
        "Input.TimeZoneId": str(singapore_id),
    })

    assert "error" not in result, result["error"]
    assert message in result["text"]

    # Every time zone is listed, and the user's choice is still selected
    options = re.findall(r"<option[^>]*>", result["text"])
    assert len(options) == len(time_zones)
    assert [o for o in options if "selected" in o] == [f'<option selected="selected" value="{singapore_id}">']

    with admin_connect(test_db.name) as conn:
        assert conn.execute("SELECT 1 FROM aspnetusers WHERE email = %s", (EMAIL,)).fetchone() is None

# cSpell:ignore hcaptcha apptimezones zoneid aspnetusers pytest
