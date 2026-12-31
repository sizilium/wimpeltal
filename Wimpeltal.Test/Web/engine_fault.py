"""A managed exception in an entry that may change the game stops it at once
and keeps the last good checkpoint (2.3.77, repair R1-Web item 3).

    py -X utf8 engine_fault.py <url|package folder> [chrome|firefox|webkit ...]

Before the repair a first managed exception in any input or menu entry was
"recoverable": the game ran on with a possibly half updated state, and the
next checkpoint (every few seconds, on hide and on leave) wrote that state
over the last good one. Now only entries that just read stay recoverable
(READ_ONLY_ENTRIES in wimpeltal.js). For a state-changing entry (here
HudAction, the first press of a HUD button) the test checks: the game stops
with a plain message; no checkpoint is written afterwards, also not on hide
and leave; no safe start next time (a bug, not a crash); after the reload the
main menu offers "Resume game" and resumes the last good checkpoint. A read-
only entry (RivalProfiles) still fails softly once.
The fault is injected into DotNet.invokeMethod; nothing leaves this machine.
"""
import re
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

RECOVERY = """() => new Promise(resolve => {
    const request = indexedDB.open("wimpeltal-recovery");
    request.onsuccess = () => {
        const db = request.result;
        if (!db.objectStoreNames.contains("game")) { db.close(); return resolve(null); }
        const store = db.transaction("game").objectStore("game");
        const rev = store.get("revision"), snap = store.get("snapshot");
        snap.onsuccess = () => { db.close(); resolve([rev.result ?? null, snap.result?.byteLength ?? snap.result?.length ?? null]); };
    };
    request.onerror = () => resolve("error");
})"""


def frames(page, ms=900):
    before = page.evaluate("engineCalls.Frame || 0")
    page.wait_for_timeout(ms)
    return page.evaluate("engineCalls.Frame || 0") - before


def boot(page, url):
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#front-menu:visible, #startup-error:visible").first.wait_for(timeout=150000)
    assert page.locator("#front-menu").is_visible(), page.locator("#setup").inner_text()[:300]


def start_game(page):
    page.locator("[data-menu=new]").click()
    page.locator("#touch-start").click()
    # The guide is shown by the first completed game frame.
    page.locator("#setup[hidden]").wait_for(state="attached", timeout=90000)
    guide = page.locator("#production-guide footer > button")
    try:
        guide.wait_for(timeout=4000)
        guide.click()
    except Exception:
        pass
    page.locator("#game-hud:not([hidden])").wait_for()
    page.wait_for_function("(engineCalls.Frame || 0) > 5")


def check_open_panel(browser, url, name):
    """A panel that refreshes itself from a timer (the knights panel) is open
    when the game stops: the timer must not keep calling the stopped engine
    (each call was an uncaught "Game stopped" page error; R3-Web item 3)."""
    context = browser.new_context(viewport={"width": 1280, "height": 800}, locale="en-GB")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    page = context.new_page()
    page.set_default_timeout(30000)
    page.add_init_script(PATCH)
    guard = harness.Guard(page)
    try:
        guard.expect(r"ChooseGameMenu|state test|An error interrupted")
        boot(page, url)
        start_game(page)
        page.locator("[data-hud=military]").click()
        page.locator(".knights [data-page=troops]").click()
        page.locator("[data-action=SetCombatModeStrong]:visible").wait_for()
        page.wait_for_timeout(1600)  # the panel has refreshed itself
        guard.check("knights panel open")
        page.evaluate("""throwNext.ChooseGameMenu = () => new Error(
            "System.InvalidOperationException: state test")""")
        page.locator("[data-action=SetCombatModeStrong]:visible").click()
        page.locator("#startup-error").wait_for(state="visible", timeout=5000)
        page.wait_for_timeout(200)
        stopped = len(guard.errors)
        page.wait_for_timeout(6000)
        late = guard.errors[stopped:]
        assert not late, (name, len(late), "page errors in the 6 s after the stop", late[:3])
        assert page.locator("#startup-error").is_visible(), "the stop message went away"
        # The injected fault itself, rethrown by the click handler, is the
        # only page error allowed (before the stop message).
        early = [e for e in guard.errors[:stopped] if not e.startswith("System.InvalidOperationException: state test")]
        guard.errors[:] = early
        guard.check("open panel after the stop")
        print(name, "open knights panel: no engine call after the stop", flush=True)
    finally:
        context.close()


def check(browser, url, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800}, locale="en-GB")
    page = context.new_page()
    page.set_default_timeout(30000)
    page.add_init_script(PATCH)
    guard = harness.Guard(page)
    try:
        # The injected faults are logged as console errors on purpose.
        guard.expect(r"RivalProfiles|read test|HudAction|state test|An error interrupted")
        boot(page, url)
        start_game(page)
        # Opening the realm report reads RivalProfiles. One failed read is recoverable.
        page.locator("[data-hud=stats]").click()
        report = page.locator("[data-hub=statistics] [data-action=ShowPlayerStatistics]")
        report.wait_for()
        page.evaluate("throwNext.RivalProfiles = () => new Error('System.InvalidOperationException: read test')")
        report.click()
        page.wait_for_function("document.querySelector('#save-status').textContent.length > 0")
        assert frames(page) > 3 and page.locator("#startup-error").is_hidden(), "a read-only entry stopped the game"
        for _ in range(4):
            if page.evaluate("document.querySelector('#game-menus').hidden"):
                break
            # The visible close button of the panel on top (Escape is not
            # delivered to the menus the same way in every browser).
            closer = page.locator("#game-menus .hub-close:visible")
            if closer.count():
                closer.last.click()
            else:
                page.keyboard.press("Escape")
            page.wait_for_timeout(300)
        page.wait_for_function("document.querySelector('#game-menus').hidden")
        print(name, "read-only entry: soft failure, game runs on", flush=True)

        # Wait for a checkpoint of the running game, the last good one.
        page.wait_for_function("""() => new Promise(resolve => {
            const request = indexedDB.open("wimpeltal-recovery");
            request.onsuccess = () => { const db = request.result;
                if (!db.objectStoreNames.contains("game")) { db.close(); return resolve(false); }
                const get = db.transaction("game").objectStore("game").get("revision");
                get.onsuccess = () => { db.close(); resolve(get.result != null); }; };
            request.onerror = () => resolve(false);
        })""", timeout=120000, polling=1000)
        page.wait_for_timeout(61000)  # past the one-minute window of the soft failure
        good = page.evaluate(RECOVERY)

        # A first exception in a state-changing entry: fatal at once.
        page.evaluate("""throwNext.HudAction = () => new Error(
            "System.InvalidOperationException: state test\\n   at Wimpeltal.UI.Interface.HandleHudAction(String action)")""")
        page.locator("[data-hud=stats]").click()
        page.locator("#startup-error").wait_for(state="visible", timeout=5000)
        message = page.locator("#startup-error [role=alert]").inner_text()
        assert "Resume game" in message, message
        assert frames(page, 600) == 0, "frame loop still running"
        page.evaluate("""() => {
            Object.defineProperty(document, "hidden", {configurable: true, get: () => true});
            document.dispatchEvent(new Event("visibilitychange"));
            window.dispatchEvent(new PageTransitionEvent("pagehide", {persisted: false}));
        }""")
        page.wait_for_timeout(800)
        assert page.evaluate(RECOVERY) == good, ("checkpoint changed after the failure", good, page.evaluate(RECOVERY))
        print(name, "state-changing entry: game stopped:", message, flush=True)

        # Reload: no safe start, the last good checkpoint is offered and resumes.
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=150000)
        assert page.evaluate("document.documentElement.dataset.safeBoot") is None, "a bug led to a safe start"
        page.locator("[data-menu=resume]").wait_for(state="visible", timeout=10000)
        page.locator("[data-menu=resume]").click()
        page.locator("#game-hud:not([hidden])").wait_for()
        assert frames(page) > 3
        # The safety net rethrows the injected faults (and refuses calls after
        # the stop): these page errors are expected, any other is not.
        injected = re.compile(r"^(System\.InvalidOperationException: (read|state) test|Game stopped)")
        guard.errors[:] = [e for e in guard.errors if not injected.match(e)]
        guard.check("engine fault")
        print(name, "after reload: normal start, Resume game resumes the last good checkpoint", flush=True)
    finally:
        context.close()


if __name__ == "__main__":
    if len(sys.argv) < 2:
        harness.fail_usage("engine_fault.py <url|package folder> [chrome|firefox|webkit ...]")
    names = harness.browsers(sys.argv[2:], supported=("chrome", "firefox", "webkit"))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                check_open_panel(browser, url, name)
                check(browser, url, name)
    print("engine fault passed", flush=True)
