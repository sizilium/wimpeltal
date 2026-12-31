"""The two lines of one crash report leave in order (2.3.77, repair R1-Web item 4).

    py -X utf8 report_order.py <url|package folder> [chrome|firefox|webkit ...]

Hosting/README.md promises that the second line (DFCOMS, from 500000) is sent
only after the first one was answered or failed, so the receiver stores the
pair in this order. When the page leaves before that, waiting is impossible:
pagehide sends the second line at once (keepalive). Reports are answered
locally; nothing leaves this machine. Blazor.start is frozen: the reports come
from the diagnostics script, which needs no runtime.
"""
import sys
from playwright.sync_api import sync_playwright
import harness

STUB = "window.Blazor={start:()=>new Promise(()=>{})}"


def open_page(browser, url):
    page = browser.new_page()
    seen = []
    page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(content_type="application/javascript", body=STUB))
    page.route("**/crash-report.php*", lambda r: seen.append((r.request.post_data_json, r)))
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    page.wait_for_function("!!window.wimpeltalDiagnostics")
    return page, seen


def wait_for(page, seen, count, ms=3000):
    for _ in range(ms // 100):
        if len(seen) >= count:
            return
        page.wait_for_timeout(100)


def check(browser, url, name):
    # 1. Normal case: the second line waits for the answer to the first.
    page, seen = open_page(browser, url)
    try:
        page.evaluate("wimpeltalDiagnostics.report(new Error('test fault'), 'engine')")
        wait_for(page, seen, 2, 1500)
        lines = [body["line"] for body, _ in seen]
        assert len(seen) == 1 and lines[0] < 500000, (name, "second line left before the first was answered", lines)
        seen[0][1].fulfill(status=204)
        wait_for(page, seen, 2)
        lines = [body["line"] for body, _ in seen]
        assert len(lines) == 2 and lines[0] < 500000 <= lines[1], (name, lines)
        seen[1][1].fulfill(status=204)
        # A failed first line still lets the second one go.
        page.evaluate("wimpeltalDiagnostics.report(new Error('second fault'), 'engine')")
        wait_for(page, seen, 3)
        seen[2][1].abort("connectionreset")
        wait_for(page, seen, 4)
        assert len(seen) == 4 and seen[3][0]["line"] >= 500000, (name, [b["line"] for b, _ in seen])
        seen[3][1].fulfill(status=204)
        print(name, "pair in order: second line after the answer to the first", flush=True)
    finally:
        page.close()
    # 2. Leaving: no waiting possible, both lines go at once.
    page, seen = open_page(browser, url)
    try:
        page.evaluate("""() => {
            wimpeltalDiagnostics.report(new Error('test fault'), 'engine');
            window.dispatchEvent(new PageTransitionEvent('pagehide', {persisted: false}));
        }""")
        wait_for(page, seen, 2)
        lines = sorted(body["line"] for body, _ in seen)
        assert len(lines) == 2 and lines[0] < 500000 <= lines[1], (name, "leaving page", lines)
        for _, route in seen:
            route.fulfill(status=204)
        print(name, "leaving page: both lines sent at once", flush=True)
    finally:
        page.close()


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("report_order.py <url|package folder> [chrome|firefox|webkit ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                check(browser, url, name)
    print("report order passed", flush=True)
