"""Follow Jost's advice by touch. Completed actions must clear the card and arrows.

    py -E -X utf8 advisor_actions.py <web package> <advisor fixtures> <screenshots> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness
from advisor import advance, hints, prepare, quit_game, spoke, wait_for_tip


def action(page, out, slot, key):
    q = page.locator
    q("[data-menu=load]").tap()
    q(f'[data-hub=load] button[data-slot="{slot}"]').tap(timeout=90000)
    q("#game-hud[data-castle=true]").wait_for(timeout=90000)
    if slot == "Weg":
        q("[data-hud=pause]").tap()
        q("[data-hud=pause][aria-pressed=true]").wait_for()
        # A long pause must neither trigger advice nor consume the initial delay.
        advance(page, 120)
        advance(page, 9)
        assert not page.evaluate("voices")
        q("[data-hud=play]").tap()
        q("[data-hud=play][aria-pressed=true]").wait_for()
        advance(page, 9)
    wait_for_tip(page)
    assert q("#advisor").get_attribute("data-key") == key, (slot, hints(page))
    spoke(page, key)
    q("[data-advisor=show]").tap()
    arrow, destination = q("#advisor-arrow"), q("#advisor-destination")
    arrow.wait_for()
    if slot != "Traeger":
        destination.wait_for()
    page.screenshot(path=out / f"{slot}-before.png")
    if slot == "Traeger":
        # On this phone the carrier's body is 34 CSS pixels below the arrow.
        x, y = arrow.evaluate("a=>{const r=a.getBoundingClientRect();return [r.x+r.width/2,r.bottom+34]}")
        page.touchscreen.tap(x, y)
        q("[data-action=PromoteCarrier]:enabled").tap()
        q("#game-menus").wait_for(state="hidden")
    else:
        q('[data-hud=build][data-action-code=BuildRoad]').tap()
        q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for()
        x, y = destination.evaluate("a=>{const r=a.getBoundingClientRect();return [r.x+r.width/2,r.bottom+26]}")
        page.touchscreen.tap(x, y)
        q('[data-hud=build][data-action-code=BuildRoad]').wait_for()
    assert all(row[0] != key for row in hints(page))
    for el in (arrow, destination, q("#advisor")):
        el.wait_for(state="hidden", timeout=2500)
    page.screenshot(path=out / f"{slot}-after.png")
    # Finish the sentence, even if the player acted immediately.
    page.wait_for_function("key=>voices.some(v=>v.file===key && v.ended)", arg=key, timeout=16000)
    assert page.evaluate("key=>voices.some(v=>v.file===key && v.elapsed>=v.duration-.15)", key)
    quit_game(page)


def check(browser, url, saves, out):
    out.mkdir(parents=True, exist_ok=True)
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    try:
        prepare(page, url, saves, ("Weg", "Boot", "Traeger"))
        page.evaluate("localStorage.setItem('wimpeltal.settings.advisor',JSON.stringify({value:true,rev:0,dirty:true}))")
        for slot, key in (("Weg", "shortcut"), ("Boot", "boatShortcut"), ("Traeger", "promote")):
            action(page, out, slot, key)
            guard.check(slot)
        print(out.name, page.evaluate("voices"))
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(guard.problems(), page.evaluate("voices"))
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
