"""A signed-in player sees the multiplayer button with the first menu.

An early tap shows a waiting indicator and opens multiplayer as soon as
world and service are ready. Without a profile, or
with a service that has no multiplayer, no button stays behind.

py -E -X utf8 Wimpeltal.Test/Web/early_multiplayer.py <package> <screenshot folder> chrome webkit
"""
from pathlib import Path
import json
import sys
import tempfile

from playwright.sync_api import expect, sync_playwright

import harness


def run(browser, url, out, name):
    context = browser.new_context(has_touch=True, viewport=dict(width=1024, height=700), locale="de")
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    button, menu = page.locator("#mp-open"), page.locator("#front-menu")
    state = dict(late=True, multiplayer=1)
    held = []

    def art(route):
        # One late sheet keeps the world loading while the menu is already up.
        if state["late"]:
            held.append(route)
        else:
            route.continue_()

    def release_art():
        state["late"] = False
        for route in held:
            route.continue_()
        held.clear()

    def providers(route):
        answer = route.fetch()
        body = answer.json()
        body["multiplayer"] = state["multiplayer"]
        route.fulfill(response=answer, body=json.dumps(body))

    page.route("**/save-sync?providers*", providers)
    page.route("**/workers-directions.webp*", art)

    # No profile: no button, neither early nor late.
    page.goto(url, wait_until="domcontentloaded")
    menu.wait_for(timeout=120000)
    assert page.locator("#stage.preparing-world").count() == 1, "menu did not appear early; test needs a later sheet"
    expect(button).to_be_hidden()
    release_art()
    page.wait_for_function("!document.querySelector('.preparing-world')", timeout=120000)
    page.locator("[data-menu=profile]").tap()
    page.locator("#profile-name").fill("Mira")
    page.locator("[data-sync=create]").tap()
    page.locator(".save-sync code").wait_for()
    page.locator(".game-profile .hub-close").tap()
    expect(button).to_be_visible()

    # Signed in: no spinner until the tap, no second tap needed to open.
    state["late"] = True
    harness.reload(page)
    menu.wait_for(timeout=120000)
    assert page.locator("#stage.preparing-world").count() == 1
    expect(button).to_be_visible(timeout=500)
    expect(button).not_to_have_attribute("aria-busy", "true")
    assert button.inner_text().strip() == "Mehrspieler"
    before = button.bounding_box()
    page.screenshot(path=out / f"{name}-early.png")
    button.tap()
    expect(button).to_have_attribute("aria-busy", "true")
    page.screenshot(path=out / f"{name}-busy.png")
    release_art()
    expect(page.locator("#mp-create")).to_be_visible(timeout=120000)
    page.locator("#mp-close").tap()
    expect(button).not_to_have_attribute("aria-busy", "true")
    after = button.bounding_box()
    assert abs(before["y"] - after["y"]) < 2 and abs(before["height"] - after["height"]) < 2, (before, after)

    # Once ready, even a transient loading indicator would be misleading.
    button.evaluate("""button => {
        window.busyChanges = 0;
        new MutationObserver(() => ++window.busyChanges).observe(button, {attributeFilter:["aria-busy"]});
    }""")
    button.tap()
    expect(page.locator("#mp-create")).to_be_visible()
    assert page.evaluate("window.busyChanges") == 0
    page.locator("#mp-close").tap()

    # Quit from the home screen supersedes a tap during startup. A late
    # response must neither open the lobby nor leave the button busy.
    page.add_init_script("Object.defineProperty(navigator,'standalone',{value:true}); window.close=()=>{}")
    state["late"] = True
    harness.reload(page)
    menu.wait_for(timeout=120000)
    button.tap()
    expect(button).to_have_attribute("aria-busy", "true")
    page.locator("[data-menu=quit]").tap()
    expect(page.locator("#quit-app")).to_be_visible()
    expect(button).not_to_have_attribute("aria-busy", "true")
    release_art()
    page.wait_for_function("!document.querySelector('.preparing-world')", timeout=120000)
    page.locator("#quit-note button").tap()
    expect(page.locator("#mp-create")).to_be_hidden()
    button.tap()
    expect(page.locator("#mp-create")).to_be_visible()
    page.locator("#mp-close").tap()

    # The service turned multiplayer off: the button goes away again.
    state["multiplayer"] = 0
    harness.reload(page)
    menu.wait_for(timeout=120000)
    page.wait_for_function("!document.querySelector('.preparing-world')", timeout=120000)
    expect(button).to_be_hidden(timeout=20000)
    assert not errors, errors
    context.close()
    print(name, "early multiplayer button passed", flush=True)


if __name__ == "__main__":
    package, target = map(Path, sys.argv[1:3])
    target.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as pw:
        for engine in harness.browsers(sys.argv[3:], supported=("chrome", "firefox", "webkit")):
            with tempfile.TemporaryDirectory() as tmp, harness.serve(package, sync_db=Path(tmp) / "db") as address:
                with harness.browser(pw, engine) as instance:
                    run(instance, address, target, engine)
