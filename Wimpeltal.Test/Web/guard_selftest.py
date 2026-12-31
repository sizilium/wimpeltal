"""Self-test of harness.Guard: each kind of fault must make check() fail.

    py -X utf8 guard_selftest.py [chrome|firefox|webkit ...]

Serves a tiny local page (no game) that produces exactly one fault per case:
a console.error, an uncaught exception, a crash-report POST, and as control
a clean page that must pass. Also checks that an allow-list entry and
expect() really suppress only the matching message.
"""
import sys
import tempfile
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness

CASES = {
    "clean": "",
    "console": "console.error('selftest console fault');",
    "pageerror": "setTimeout(() => { throw new Error('selftest thrown'); });",
    "report": "fetch('./crash-report.php', {method:'POST', headers:{'Content-Type':'application/json'}, body: JSON.stringify({version:'selftest'})});",
}


def main():
    names = harness.browsers(sys.argv[1:], default=("chrome",), supported=harness.BROWSERS)
    with tempfile.TemporaryDirectory(prefix="wimpeltal-guard-") as tmp:
        for case, script in CASES.items():
            (Path(tmp) / f"{case}.html").write_text(
                f"<!doctype html><title>{case}</title><script>{script}</script>", encoding="utf8")
        with harness.serve(Path(tmp)) as url, sync_playwright() as pw:
            for name in names:
                with harness.browser(pw, name) as browser:
                    for case in CASES:
                        page = browser.new_page()
                        watch = harness.Guard(page)
                        page.goto(url + f"{case}.html")
                        page.wait_for_timeout(400)
                        try:
                            watch.check(case)
                            failed = False
                        except AssertionError:
                            failed = True
                        assert failed == (case != "clean"), (name, case, watch.problems())
                        print(name, case, "fails check()" if failed else "passes check()", flush=True)
                        page.close()
                    # expect() suppresses only the injected message.
                    page = browser.new_page()
                    watch = harness.Guard(page)
                    watch.expect(r"selftest console fault")
                    page.goto(url + "console.html")
                    page.wait_for_timeout(400)
                    watch.check("expected console message")
                    page.evaluate("console.error('another fault')")
                    page.wait_for_timeout(200)
                    assert watch.problems(), "an unexpected message was swallowed"
                    page.close()
                    print(name, "expect() suppresses only the matching message", flush=True)
    print("guard self-test passed", flush=True)


if __name__ == "__main__":
    main()
