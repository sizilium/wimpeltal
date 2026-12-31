"""A second tap on a decision must not undo the first (2.3.77, repair R1-Web item 1).

    py -X utf8 double_choice.py <url|package folder> <fixture folder> [chrome|firefox ...]

The fixture folder is the one of result_flow.py (m5/Victory.save, m5/Defeat.save,
Watch.save). The result page starts the next game synchronously while the dialog
and its buttons are still on screen, so a second tap that the browser queued
behind the first one used to reach the same button: it ended the resume session
the new game had just begun, and that game never wrote a checkpoint.

Cases, each in a fresh context:
- "Next mission" clicked twice in one task (deterministic queued second tap),
- "Again" tapped twice on a phone (two real taps in a row),
- "Next mission" double-clicked with the mouse,
- "Main menu" on a defeat and "Keep watching" twice in one task,
- "Start game" in the new-game setup clicked twice in one task.
After every restart the new game must write its own checkpoint (resume slot)
within 25 s and the engine must have taken the choice exactly once.
"""
import base64
import sys
import time
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

COUNT = """(() => {
    window.engineCalls = {};
    const install = () => {
        if (!window.DotNet || DotNet.__counted) return;
        const original = DotNet.invokeMethod;
        DotNet.invokeMethod = function (assembly, entry, ...args) {
            const key = entry + (typeof args[0] === "string" ? ":" + args[0] : "");
            engineCalls[key] = (engineCalls[key] || 0) + 1;
            return original.call(this, assembly, entry, ...args);
        };
        DotNet.__counted = true;
    };
    addEventListener("wimpeltal-ready", install);
})()"""

SEED = """([encoded]) => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onupgradeneeded = () => request.result.createObjectStore("saves");
    request.onsuccess = () => {
        const tx = request.result.transaction("saves", "readwrite");
        tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), "Arena.save");
        tx.onerror = reject;
        tx.oncomplete = () => { request.result.close(); resolve(); };
    };
})"""

REVISION = """() => new Promise(resolve => {
    const r = indexedDB.open("wimpeltal-recovery", 1);
    r.onupgradeneeded = () => r.result.createObjectStore("game");
    r.onsuccess = () => {
        const tx = r.result.transaction("game", "readonly");
        const g = tx.objectStore("game").get("revision");
        tx.oncomplete = () => { r.result.close(); resolve(g.result ?? null); };
    };
})"""


def open_save(browser, url, save, touch):
    size = (390, 844) if touch else (1280, 800)
    context = browser.new_context(has_touch=touch, viewport={"width": size[0], "height": size[1]},
                                  device_scale_factor=2 if touch else 1, locale="de-CH")
    context.add_init_script(COUNT)
    page = context.new_page()
    page.set_default_timeout(20000)
    guard = harness.Guard(page)
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#front-menu").wait_for(timeout=120000)
    if save:
        page.evaluate(SEED, [base64.b64encode(save.read_bytes()).decode()])
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=120000)
        tap = (lambda el: el.tap()) if touch else (lambda el: el.click())
        tap(page.locator("#front-menu [data-menu=load]"))
        tap(page.locator('[data-hub=load] button[data-slot="Arena"]'))
    return context, page, guard


def result_page(page):
    result = page.locator("[data-hub=result]:visible")
    result.wait_for(timeout=60000)
    page.wait_for_function("document.querySelector('[data-hub=result]').getAttribute('aria-busy') !== 'true'")
    return result


def same_task_twice(page, selector, text=None):
    """Two clicks in one task: the second one is queued behind the first."""
    return page.evaluate("""([selector, text]) => {
        const b = [...document.querySelectorAll(selector)].find(x => !text || x.textContent === text);
        if (!b) return "missing";
        b.click();
        b.click();
        return "clicked";
    }""", [selector, text])


def checkpoint_appears(page, before, label):
    """The new game writes its own resume slot (first checkpoint after 10 s)."""
    deadline = time.time() + 25
    while time.time() < deadline:
        page.wait_for_timeout(1500)
        now = page.evaluate(REVISION)
        if now and now != before:
            return now
    raise AssertionError(f"{label}: no checkpoint of the new game within 25 s (revision {before!r})")


def mission(page):
    return page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')?.mission ?? 0")


def restart_case(browser, url, fixtures, name, how):
    touch = how == "tap"
    context, page, guard = open_save(browser, url, fixtures / "m5" / "Victory.save", touch)
    try:
        result = result_page(page)
        caption = "Nochmals" if how == "tap" else "Nächste Mission"
        button = result.locator("footer button", has_text=caption)
        assert button.is_visible(), (how, caption)
        before = page.evaluate(REVISION)
        if how == "task":
            assert same_task_twice(page, "[data-hub=result] footer button", caption) == "clicked"
        elif how == "tap":
            box = button.bounding_box()
            x, y = box["x"] + box["width"] / 2, box["y"] + box["height"] / 2
            page.touchscreen.tap(x, y)
            page.touchscreen.tap(x, y)
        else:
            button.dblclick()
        page.wait_for_function("document.querySelector('[data-hub=result]')?.hidden !== false", timeout=30000)
        calls = page.evaluate("engineCalls")
        key = "ResultChoice:" + ("again" if how == "tap" else "next")
        assert calls.get(key) == 1, (how, calls)
        expected = 5 if how == "tap" else 6
        page.wait_for_function(f"DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles')?.mission === {expected}", timeout=60000)
        now = checkpoint_appears(page, before, how)
        assert page.locator("#startup-error").is_hidden()
        guard.check(how)
        print(name, "double", how, "on", caption, "-> one restart, mission", mission(page), "checkpoint", now[:12], flush=True)
    finally:
        context.close()


def decision_case(browser, url, fixtures, name, save, caption, action):
    context, page, guard = open_save(browser, url, save, False)
    try:
        result_page(page)
        assert same_task_twice(page, "[data-hub=result] footer button", caption) == "clicked", caption
        page.wait_for_timeout(1500)
        calls = page.evaluate("engineCalls")
        assert calls.get("ChooseGameMenu:" + action) == 1, (caption, calls)
        if action == "QuitConfirm":
            page.locator("#front-menu").wait_for(state="visible")
            # The main menu still works: start a new game from it.
            page.locator("#front-menu [data-menu=new]").click()
            page.locator("#touch-start").wait_for(state="visible")
        else:
            page.locator("#game-hud:not([hidden])").wait_for()
            assert page.locator("[data-hub=result]:visible").count() == 0
        guard.check(caption)
        print(name, "double", caption, "-> taken once", flush=True)
    finally:
        context.close()


def start_case(browser, url, name):
    context, page, guard = open_save(browser, url, None, False)
    try:
        page.evaluate("localStorage.setItem('wimpeltal.guideSeen', '1')")
        page.locator("#front-menu [data-menu=new]").click()
        page.locator("#touch-start").wait_for(state="visible")
        before = page.evaluate(REVISION)
        calls_before = page.evaluate("engineCalls['ChooseMenu:start'] || 0")
        # The first game of a fresh profile shows the production guide first.
        page.evaluate("""() => { const b = document.querySelector('#touch-start'); b.click(); b.click(); }""")
        guide = page.locator("#production-guide footer > button")
        try:
            guide.wait_for(timeout=4000)
            page.evaluate("""() => { const b = document.querySelector('#production-guide footer > button'); b.click(); b.click(); }""")
        except Exception:
            pass
        page.locator("#game-hud:not([hidden])").wait_for(timeout=30000)
        started = page.evaluate("engineCalls['ChooseMenu:start'] || 0") - calls_before
        assert started == 1, ("start taken", started)
        checkpoint_appears(page, before, "start")
        guard.check("start")
        print(name, "double Start game -> one start, checkpoint written", flush=True)
    finally:
        context.close()


if __name__ == "__main__":
    if len(sys.argv) < 3:
        harness.fail_usage("double_choice.py <url|package folder> <fixture folder> [chrome|firefox ...]")
    fixtures = Path(sys.argv[2])
    names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"))
    only = set(filter(None, __import__("os").environ.get("WIMPELTAL_DOUBLE_ONLY", "").split(",")))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                for how in ("task", "tap", "dblclick"):
                    if not only or how in only:
                        restart_case(browser, url, fixtures, name, how)
                if not only or "defeat" in only:
                    decision_case(browser, url, fixtures, name, fixtures / "m5" / "Defeat.save", "Hauptmenü", "QuitConfirm")
                if not only or "watch" in only:
                    decision_case(browser, url, fixtures, name, fixtures / "Watch.save", "Weiter zusehen", "CloseBox")
                if not only or "start" in only:
                    start_case(browser, url, name)
    print("double choice passed", flush=True)
