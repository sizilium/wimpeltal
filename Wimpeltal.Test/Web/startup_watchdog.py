"""A slow download is not a stalled start (2.3.77, repair R1-Web item 2c).

    py -X utf8 startup_watchdog.py <url|package folder> [chrome|firefox|webkit ...]

The startup watchdog ends a start that made no progress for 90 s and counts it
like a crash (safe start next time). A download checked with SRI (fetch with
integrity) reports nothing until its last byte, so on a slow line the big
runtime file looked like a dead start. Now the watchdog waits while a download
is still running. Here the watchdog runs at 3 s instead of 90 s and the
runtime library (System.Private.CoreLib*.wasm) arrives after 12 s: the start
must reach the main menu without "Startup stalled", without a crash report and
without a safe start. The stalled start without any download (startup_smoke.py
check_stalled_boot) still fails as before.
"""
import sys
import time
from playwright.sync_api import sync_playwright
import harness

DELAY = 12.0

HOOK = """(() => {
    const schedule = window.setTimeout;
    window.setTimeout = (fn, delay, ...args) => schedule(fn, delay === 90000 ? 3000 : delay, ...args);
    window.watchdogLog = [];
    addEventListener('wimpeltal-boot-error', () => watchdogLog.push('boot-error'));
})()"""


def check(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800})
    page = context.new_page()
    guard = harness.Guard(page)
    page.add_init_script(HOOK)
    slowed = []

    def slow(route):
        response = route.fetch()
        body = response.body()
        slowed.append(route.request.url.rsplit("/", 1)[-1])
        time.sleep(DELAY)  # the whole body arrives late, like a slow line
        route.fulfill(response=response, body=body)

    try:
        page.route("**/System.Private.CoreLib*.wasm*", slow)
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=120000)
        assert slowed, "the runtime library was not requested (file name changed?)"
        error = page.locator("#startup-error").is_visible()
        assert not error, (name, "slow download ended the start", page.locator("#setup").inner_text()[:300])
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        assert page.evaluate("watchdogLog") == [], page.evaluate("watchdogLog")
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=120000)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None, "safe start after a slow download"
        guard.check("slow download")
        print(name, f"slow download ({DELAY:.0f} s, watchdog 3 s): main menu, no safe start", flush=True)
    finally:
        context.close()


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("startup_watchdog.py <url|package folder> [chrome|firefox|webkit ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                check(browser, url, name)
    print("startup watchdog passed", flush=True)
