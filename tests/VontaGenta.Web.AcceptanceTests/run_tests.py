import argparse
import sys
from datetime import datetime
from pathlib import Path

import pytest

TESTS_DIR = Path(__file__).resolve().parent


def main():
    parser = argparse.ArgumentParser(description="Run cross-browser Selenium tests.")

    parser.add_argument(
        "--browser",
        type=lambda s: s.lower(),
        default="firefox",
        choices=["chrome", "firefox", "edge"],
        help="The browser to run tests on: 'chrome', 'firefox' (default), or 'edge'"
    )

    parser.add_argument(
        "--headed",
        action="store_true",
        help="Show the browser windows. They are hidden by default, so they don't take the focus."
    )

    parser.add_argument(
        "-m",
        type=str,
        default="",
        help="Pytest marker expression, e.g. 'not activeOrgTest'. Runs every test if omitted."
    )

    args = parser.parse_args()
    browser = args.browser
    marker_expr = args.m

    timestamp = datetime.now().strftime("%Y%m%d_%H%M%S")
    report_dir = TESTS_DIR / "reports"
    report_dir.mkdir(exist_ok=True)
    report_file = report_dir / f"report_{timestamp}_{browser}.html"

    pytest_args = [
        str(TESTS_DIR),
        "-qq",
        "--disable-warnings",
        "--html", str(report_file),
        "--self-contained-html",
        "--browser", browser,
    ]

    if args.headed:
        pytest_args.append("--headed")

    if marker_expr:
        pytest_args += ["-m", marker_expr]

    return pytest.main(pytest_args)


if __name__ == "__main__":
    sys.exit(main())
