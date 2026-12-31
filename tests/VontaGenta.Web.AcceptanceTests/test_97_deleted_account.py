"""What happens to someone whose account is deleted while they're logged in.

Uses plain HTTP requests, not a browser, because the test needs its own login
and only checks redirects and cookies.
"""

import http.cookiejar
import re
import ssl
import urllib.parse
import urllib.request

import pytest

from app_under_test import admin_connect
from db_data_management import create_user, generate_credentials

LOGIN_PATH = "/Identity/Account/Login"
LOGIN_COOKIE = ".AspNetCore.Identity.Application"


def log_in(app_url, credentials):
    """Logs in and returns the URL opener, which sends the cookies, and its cookie jar."""
    # The app's certificate doesn't match 127.0.0.1, so accept it
    context = ssl.create_default_context()
    context.check_hostname = False
    context.verify_mode = ssl.CERT_NONE

    cookies = http.cookiejar.CookieJar()
    opener = urllib.request.build_opener(
        urllib.request.HTTPSHandler(context=context),
        urllib.request.HTTPCookieProcessor(cookies))

    page = opener.open(app_url + LOGIN_PATH, timeout=30).read().decode()
    token = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', page).group(1)
    form = {
        "Input.Email": credentials.email,
        "Input.Password": credentials.password,
        "__RequestVerificationToken": token,
    }
    opener.open(app_url + LOGIN_PATH, urllib.parse.urlencode(form).encode(), timeout=30)

    assert LOGIN_COOKIE in [c.name for c in cookies], "The login failed"
    return opener, cookies


# /Orgs works without an active org, and /Clients needs one
@pytest.mark.requiresDb
@pytest.mark.parametrize("path", ["/Orgs", "/Clients"])
def test_deleted_user_is_logged_out(app_url, app_dll, test_db, path):
    credentials = generate_credentials(f"deleted-{path.strip('/').lower()}")
    user_id = create_user(test_db, app_dll, credentials, "Deleted", "User")
    opener, cookies = log_in(app_url, credentials)
    assert urllib.parse.urlsplit(opener.open(app_url + "/Orgs", timeout=30).url).path == "/Orgs"

    with admin_connect(test_db.name) as conn:
        conn.execute("DELETE FROM aspnetusers WHERE id = %s", (user_id,))

    response = opener.open(app_url + path, timeout=30)

    assert urllib.parse.urlsplit(response.url).path == LOGIN_PATH
    assert LOGIN_COOKIE not in [c.name for c in cookies]

# cSpell:ignore aspnetusers cookiejar urlencode urlsplit pytest parametrize
