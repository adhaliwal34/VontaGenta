"""The health pages, which need no login. Azure uses them to check the app."""

import ssl
import urllib.request

import pytest


@pytest.mark.requiresDb
@pytest.mark.parametrize("path", ["/health/live", "/health/ready"])
def test_health_page_is_healthy(app_url, path):
    # The development certificate doesn't match 127.0.0.1
    context = ssl._create_unverified_context()

    with urllib.request.urlopen(app_url + path, timeout=30, context=context) as response:
        assert response.status == 200
        assert response.read().decode() == "Healthy"
