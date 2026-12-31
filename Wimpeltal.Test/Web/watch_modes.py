"""Nothing stays armed on screen once the realm only watches (2.3.77, R1-Web item 10).

    py -X utf8 watch_modes.py <url|package folder> <fixture folder> [chrome|firefox ...]

<fixture folder> holds Fortress.save (a running game with a castle) and
Watch.save (three realms, the human castle is gone), as exported by the C#
tests (see result_flow.py). Core closes road building, the build sites and
order popups of a realm that no longer takes orders; the page must end what it
arms itself. The test arms the geologist target mode (and its hint) in the
fortress game, then the same page switches to the watched game. Afterwards the
mode, its hint and the HUD help are gone, the geologist button is hidden, and
a tap on the map sends no survey order and opens nothing.
"""
import base64
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

COUNT = """(() => {
    window.engineCalls = {};
    addEventListener("wimpeltal-ready", () => {
        const original = DotNet.invokeMethod;
        DotNet.invokeMethod = function (assembly, entry, ...args) {
            engineCalls[entry] = (engineCalls[entry] || 0) + 1;
            return original.call(this, assembly, entry, ...args);
        };
    });
})()"""

SEED = """saves => new Promise((resolve, reject) => {
    const request = indexedDB.open("wimpeltal", 1);
    request.onupgradeneeded = () => request.result.createObjectStore("saves");
    request.onsuccess = () => {
        const tx = request.result.transaction("saves", "readwrite");
        for (const [key, encoded] of saves)
            tx.objectStore("saves").put(Uint8Array.from(atob(encoded), c => c.charCodeAt(0)), key);
        tx.oncomplete = () => { request.result.close(); resolve(); };
        tx.onerror = () => reject(tx.error);
    };
})"""

STATE = """() => ({
    survey: document.querySelector('[data-hud=survey]')?.getAttribute('aria-pressed'),
    surveyHidden: document.querySelector('[data-hud=survey]')?.hidden,
    surveying: document.querySelector('#game').classList.contains('surveying'),
    tracing: !!document.querySelector('.tracing-road'),
    watching: document.querySelector('[data-watching]')?.dataset.watching,
    hints: [...document.querySelectorAll('#game-hud [role=status], #game-hud .hud-help, .survey-hint')]
        .filter(e => !e.hidden && e.textContent.trim()).map(e => e.textContent.trim()),
    menus: !document.querySelector('#game-menus').hidden,
})"""


def check(browser, url, fixtures, name):
    context = browser.new_context(viewport={"width": 1280, "height": 800}, locale="en-GB")
    page = context.new_page()
    page.set_default_timeout(20000)
    page.add_init_script(COUNT)
    guard = harness.Guard(page)
    try:
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        page.locator("#front-menu").wait_for(timeout=120000)
        page.evaluate(SEED, [[k + ".save", base64.b64encode((fixtures / (k + ".save")).read_bytes()).decode()]
                             for k in ("Fortress", "Watch")])
        harness.reload(page)
        page.locator("#front-menu").wait_for(timeout=120000)
        page.locator("#front-menu [data-menu=load]").click()
        page.locator('[data-hub=load] button[data-slot="Fortress"]').click()
        survey = page.locator("[data-hud=survey]")
        survey.wait_for(state="visible", timeout=30000)
        # Paused first (any other HUD button ends the mode), so the engine's
        # next HUD update (the clock) cannot overwrite the state injected below.
        page.locator("[data-hud=pause]").click()
        page.wait_for_timeout(1500)
        survey.click()
        armed = page.evaluate(STATE)
        assert armed["survey"] == "true" and armed["surveying"] and armed["watching"] == "false", armed

        # 1. The realm stops taking orders while the mode is armed. The page
        # cannot make a castle fall, so the HUD gets the same state as from the
        # engine with watching = true (the castle flag left as it was: Core
        # may report watching before or without the castle change).
        # Paused, so the engine's own next HUD update (the clock) does not
        # overwrite the injected state before it is read.
        # The HUD module can only be imported from an unbundled build. A release package serves
        # one bundle, so this part is left out there (the watched game below runs everywhere).
        build = page.request.get(url + "build.json")
        if build.ok and build.json().get("bundledScripts"):
            print(name, "turning watcher: NOT RUN on a bundled package (needs ./hud.js)", flush=True)
            return watched_game(page, guard, name)
        page.evaluate("""async () => {
            const {renderHud} = await import("./hud.js");
            const code = key => document.querySelector(`[data-hud=${key}]`).dataset.actionCode;
            const actions = ["build", "secondary", "map", "stats"].map(code).concat("Sett");
            const bar = document.querySelector('[data-watching]');
            const clock = document.querySelector('#game-hud time')?.dateTime ?? "PT0S";
            renderHud(actions, 0, Number(/[0-9]+/.exec(clock)?.[0] ?? 0), false, bar.dataset.castle === "true", 0, false, true, false, 4, -1, false, true);
        }""")
        page.wait_for_timeout(300)
        after = page.evaluate(STATE)
        assert after["watching"] == "true", after
        assert after["survey"] != "true" and not after["surveying"] and after["surveyHidden"], (name, "geologist mode still armed", after)
        assert not after["tracing"] and after["hints"] == [], (name, "something still armed", after)
        print(name, "turning watcher: geologist mode and its hint end", flush=True)
        watched_game(page, guard, name)
    finally:
        context.close()


def watched_game(page, guard, name):
    # 2. A watched game (Watch.save: the castle is gone): no geologist
    # button, and a tap on the map sends no order and opens nothing.
    # (The injected HUD state is not the engine's: start afresh.)
    harness.reload(page)
    page.locator("#front-menu").wait_for(timeout=120000)
    page.locator("#front-menu [data-menu=load]").click()
    page.locator('[data-hub=load] button[data-slot="Watch"]').click()
    # The result page of the lost realm comes first: keep watching.
    page.locator("#game-menus .game-menu.decision footer button[data-action=CloseBox]").click(timeout=30000)
    page.wait_for_function("document.querySelector('#game-menus').hidden")
    page.wait_for_function("document.querySelector('[data-watching]')?.dataset.watching === 'true'", timeout=30000)
    page.wait_for_timeout(500)
    watched = page.evaluate(STATE)
    assert watched["surveyHidden"] and not watched["surveying"], (name, watched)
    before = page.evaluate("({...engineCalls})")
    box = page.locator("#game").bounding_box()
    page.mouse.click(box["x"] + box["width"] * 0.45, box["y"] + box["height"] * 0.45)
    page.wait_for_timeout(600)
    tapped = page.evaluate(STATE)
    assert page.evaluate("engineCalls.SurveyAt || 0") == before.get("SurveyAt", 0), (name, "a map tap sent a survey order")
    assert not tapped["surveying"] and not tapped["menus"] and not tapped["tracing"], (name, "a map tap armed or opened something", tapped)
    print(name, "watched game: no geologist button, a map tap opens nothing", flush=True)
    guard.check("watch modes")


if __name__ == "__main__":
    if len(sys.argv) < 3:
        harness.fail_usage("watch_modes.py <url|package folder> <fixture folder> [chrome|firefox ...]")
    names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"))
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in names:
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]), name)
    print("watch modes passed", flush=True)
