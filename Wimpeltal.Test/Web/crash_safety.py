"""Safety net, resume slot and normal restart after a failure (2.3.77).

    py -X utf8 crash_safety.py <base url> [chrome|firefox|webkit ...]

Steps 1 and 2 need a build of 2.3.77 after repair R1-Web item 3 (2.3.77a still
treats a first HudAction failure as soft).

Run against a served web build whose index.html carries a real version
(the receiver rejects "dev"). Reports are answered locally, nothing is sent.
Faults are injected in the page: a managed exception or a WebAssembly trap
from DotNet.invokeMethod, a lost WebGL context, a page record as a killed
tab leaves it. Real device crashes cannot be produced here.
"""
import json
import sys
from playwright.sync_api import sync_playwright
import harness

PATCH = """(() => {
    window.engineCalls = {};
    window.throwNext = {};
    const install = () => {
        if (!window.DotNet || DotNet.__patched) return;
        const original = DotNet.invokeMethod;
        DotNet.invokeMethod = function (assembly, entry, ...args) {
            engineCalls[entry] = (engineCalls[entry] || 0) + 1;
            const make = throwNext[entry];
            if (make) { delete throwNext[entry]; throw make(); }
            return original.call(this, assembly, entry, ...args);
        };
        DotNet.__patched = true;
    };
    addEventListener("wimpeltal-ready", install);
})()"""

SAFE_KEYS = "Object.keys(localStorage).filter(k => k.startsWith('wimpeltal.safeStart'))"


def decode(line):
    d, f, c, o, m, s = (int(x) for x in str(line))
    return {"device": d, "flags": f, "cause": c, "origin": o, "memory": m, "seconds": s}


def frames(page, ms=900):
    before = page.evaluate("engineCalls.Frame || 0")
    page.wait_for_timeout(ms)
    return page.evaluate("engineCalls.Frame || 0") - before


def revision(page):
    return page.evaluate("""() => new Promise(resolve => {
        const request = indexedDB.open("wimpeltal-recovery");
        request.onsuccess = () => {
            const db = request.result;
            if (!db.objectStoreNames.contains("game")) { db.close(); return resolve(null); }
            const get = db.transaction("game").objectStore("game").get("revision");
            get.onsuccess = () => { db.close(); resolve(get.result ?? null); };
        };
        request.onerror = () => resolve("error");
    })""")


def boot(page, url, query="?diagnose=1"):
    page.goto(url + query, wait_until="domcontentloaded")
    page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=120000)
    assert page.locator("#front-menu").is_visible(), page.locator("#setup").inner_text()[:300]


def start_game(page):
    page.locator("[data-menu=new]").click()
    page.locator("#touch-start").click()
    guide = page.locator("#production-guide footer > button")
    try:
        guide.wait_for(timeout=4000)
        guide.click()
    except Exception:
        pass
    page.locator("#game-hud:not([hidden])").wait_for()
    page.wait_for_function("(engineCalls.Frame || 0) > 5")


def check(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800})
    harness.use_mill(context)
    page = context.new_page()
    page.set_default_timeout(30000)
    reports, errors = [], []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request.post_data_json), r.fulfill(status=204)))
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.add_init_script(PATCH)
    try:
        # 1. A managed exception in an entry that changes the game (HudAction)
        # is fatal at the first occurrence (2.3.77, R1-Web item 3): one message,
        # no frame loop and no further checkpoint over the last good one. It
        # runs on a fresh page, so no earlier soft failure is in play.
        boot(page, url)
        assert page.evaluate("document.documentElement.dataset.device") == "pc"
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        page.locator("[data-menu=options]").click()
        page.locator("#game-graphics").select_option("high")
        page.keyboard.press("Escape")
        start_game(page)
        page.wait_for_function("""() => new Promise(resolve => {
            const request = indexedDB.open("wimpeltal-recovery");
            request.onsuccess = () => { request.result.close(); resolve(true); };
        })""")
        page.evaluate("""throwNext.HudAction = () => new Error(
            "System.InvalidOperationException: PRIVATE test\\n   at Wimpeltal.UI.Interface.HandleHudAction(String action)")""")
        page.locator("[data-hud=stats]").click()
        page.locator("#startup-error").wait_for(state="visible")
        message = page.locator("#startup-error [role=alert]").inner_text()
        # The browser language decides (de for Chrome on this machine, en elsewhere).
        assert "interrupted the game" in message or "durch einen Fehler unterbrochen" in message, message
        assert frames(page, 600) == 0, "frame loop still running after a fatal failure"
        before = revision(page)
        page.evaluate("""() => {
            Object.defineProperty(document, "hidden", {configurable: true, get: () => true});
            document.dispatchEvent(new Event("visibilitychange"));
            window.dispatchEvent(new Event("pagehide"));
        }""")
        page.wait_for_timeout(500)
        assert revision(page) == before, "a checkpoint was written after the failure"
        engine = [r for r in reports if r["code"] == "engine"]
        assert len(engine) == 2 and engine[0]["phase"] == "game" and engine[0]["line"] < 500000, reports
        assert decode(engine[1]["line"])["cause"] == 5, engine
        assert "PRIVATE" not in json.dumps(reports)
        print(name, "fatal at the first failure of a state-changing entry:", message, flush=True)

        # A managed bug is not a crash: no safe start next time.
        boot(page, url)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        assert page.evaluate(SAFE_KEYS) == []

        # 2. A managed exception in an entry that only reads (RivalProfiles,
        # when opening the realm report) fails softly: a short note,
        # the game runs on, the cause is reported once.
        reports.clear()
        start_game(page)
        page.locator("[data-hud=stats]").click()
        page.evaluate("""throwNext.RivalProfiles = () => new Error(
            "System.InvalidOperationException: PRIVATE soft\\n   at Wimpeltal.Web.BrowserView.RivalProfiles()")""")
        page.locator("[data-hub=statistics] [data-action=ShowPlayerStatistics]").click()
        page.wait_for_function("document.querySelector('#save-status').textContent.length > 0")
        note = page.locator("#save-status").inner_text()
        assert frames(page) > 3, "the game stopped after a failed read"
        assert page.locator("#startup-error").is_hidden()
        page.wait_for_timeout(300)
        engine = [r for r in reports if r["code"] == "engine"]
        assert len(engine) == 2 and engine[0]["phase"] == "game" and engine[0]["line"] < 500000, reports
        assert decode(engine[1]["line"])["cause"] == 5, engine
        assert "PRIVATE" not in json.dumps(reports)
        print(name, "soft failure of a read-only entry:", note, flush=True)
        boot(page, url)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None

        # 3. A WebAssembly trap in the frame loop: fatal, reported with its
        # class. The next start still uses the selected quality.
        reports.clear()
        start_game(page)
        page.evaluate("throwNext.Frame = () => new WebAssembly.RuntimeError('unreachable')")
        page.locator("#startup-error").wait_for(state="visible")
        assert frames(page, 600) == 0
        page.wait_for_timeout(300)
        stop = [r for r in reports if r["line"] >= 500000]
        assert stop and decode(stop[0]["line"])["cause"] == 3, reports
        page.locator("#retry-start").click()
        page.locator("#front-menu").wait_for(state="visible", timeout=120000)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        assert page.evaluate("document.documentElement.dataset.safeReason") is None
        assert page.evaluate(SAFE_KEYS) == []
        assert page.evaluate("localStorage.getItem('wimpeltal.graphics')") == "high"
        page.locator("[data-menu=options]").click()
        assert page.locator("#game-graphics").input_value() == "high"
        assert not page.locator(".safe-start").count()
        print(name, "normal start with high graphics after a trap", flush=True)

        # 4. Graphics lost during a game: write the resume slot at once,
        # say how to continue, and resume after the reload.
        page.keyboard.press("Escape")
        page.locator("#front-menu").wait_for(state="visible")
        start_game(page)
        page.wait_for_timeout(500)
        before = revision(page)
        page.evaluate("document.querySelector('#game').getContext('webgl2').getExtension('WEBGL_lose_context').loseContext()")
        page.locator("#startup-error").wait_for(state="visible")
        page.wait_for_timeout(400)
        after = revision(page)
        lost = page.locator("#startup-error [role=alert]").inner_text()
        assert after and after != before, (before, after)
        page.locator("#retry-start").click()
        page.locator("#front-menu").wait_for(state="visible", timeout=120000)
        assert page.evaluate(SAFE_KEYS) == []
        assert page.evaluate("document.documentElement.dataset.safeReason") is None
        page.locator("[data-menu=resume]").click()
        page.locator("#game-hud:not([hidden])").wait_for()
        assert frames(page) > 3
        print(name, "context loss in game resumed:", lost, flush=True)

        # No recovery control appears in the in-game graphics panel either.
        page.locator("[data-hud=game]").click()
        page.locator("[data-action=ShowOptions]").click()
        assert page.locator("#game-graphics").input_value() == "high"
        assert not page.locator(".safe-start").count()
        assert page.evaluate(SAFE_KEYS) == []
        page.evaluate("window.dispatchEvent(new Event('pagehide'))")
        boot(page, url)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        assert page.evaluate("localStorage.getItem('wimpeltal.graphics')") == "high"
        # Handled failures are rethrown to stop the caller; nothing else may escape.
        expected = ("PRIVATE test", "PRIVATE soft", "unreachable", "Game stopped")
        assert not [e for e in errors if not any(x in e for x in expected)], errors
        print(name, "crash safety passed", flush=True)
    finally:
        context.close()


def check_network(browser, url, name):
    """A failed download is a network problem, not a crash: no safe start."""
    context = browser.new_context()
    harness.use_mill(context)
    page = context.new_page()
    reports = []
    page.route("**/crash-report.php", lambda r: (reports.append(r.request.post_data_json), r.fulfill(status=204)))
    try:
        page.route("**/_framework/System.Private.CoreLib*.wasm*", lambda route: route.abort("connectionreset"))
        page.goto(url + "?diagnose=1", wait_until="domcontentloaded")
        page.locator("#retry-start").wait_for(state="visible", timeout=90000)
        assert page.locator("#network-help").is_visible()
        page.unroute("**/_framework/System.Private.CoreLib*.wasm*")
        page.locator("#retry-start").click()
        page.locator("#front-menu").wait_for(state="visible", timeout=120000)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None
        assert page.evaluate(SAFE_KEYS) == []
        page.wait_for_timeout(300)
        details = [r for r in reports if r["line"] >= 500000]
        assert details and all(str(r["line"])[2] == "6" for r in details), reports
        print(name, "network failure, normal start afterwards passed", flush=True)
    finally:
        context.close()


DEVICES = [
    ("touch laptop", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36",
     "Win32", 10, {"width": 1366, "height": 768}, "pc"),
    ("Chromebook", "Mozilla/5.0 (X11; CrOS x86_64 14541.0.0) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36",
     "Linux x86_64", 10, {"width": 1366, "height": 768}, "pc"),
    ("Android tablet, desktop mode", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36",
     "Linux aarch64", 5, {"width": 800, "height": 1280}, "android-tablet"),
    ("Android phone", "Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36",
     "Linux armv81", 5, {"width": 412, "height": 915}, "android-phone"),
    ("iPad mini, desktop mode", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15",
     "MacIntel", 5, {"width": 744, "height": 1133}, "ipad"),
    ("iPhone", "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1",
     "iPhone", 5, {"width": 390, "height": 844}, "iphone"),
    ("Mac", "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15",
     "MacIntel", 0, {"width": 1440, "height": 900}, "pc"),
]


def check_devices(browser, url, name):
    for label, ua, platform, touch, size, kind in DEVICES:
        context = browser.new_context(user_agent=ua, has_touch=touch > 0, viewport=size, screen=size)
        harness.use_mill(context)
        page = context.new_page()
        page.route("**/blazor.webassembly.js*", lambda r: r.fulfill(
            content_type="application/javascript", body="window.Blazor={start:()=>new Promise(()=>{})}"))
        page.add_init_script("""(() => {
            const [platform, touch] = SETTINGS;
            Object.defineProperty(navigator, "platform", {value: platform});
            Object.defineProperty(navigator, "maxTouchPoints", {value: touch});
        })()""".replace("SETTINGS", json.dumps([platform, touch])))
        try:
            page.goto(url)
            got = page.evaluate("[document.documentElement.dataset.device, matchMedia('(pointer: coarse)').matches]")
            assert got[0] == kind, (label, got)
            print(name, label, got, flush=True)
        finally:
            context.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as base, sync_playwright() as pw:
        for name in sys.argv[2:] or ["chrome", "firefox"]:
            with harness.browser(pw, name) as browser:
                check_network(browser, base, name)
                if name == "chrome":
                    check_devices(browser, base, name)
                check(browser, base, name)
