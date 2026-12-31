"""First greeting, excessive spending, distant resources and mine rations."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness
from advisor import prepare, advance, spoke, quit_game, snapshot
from advisor_targets import start


def check(page, url, scenes, out):
    out.mkdir(exist_ok=True, parents=True)
    page.add_init_script("localStorage.removeItem('wimpeltal.jost.welcome')")
    prepare(page, url, scenes, ("Haus", "Holz", "Essen"))
    page.evaluate("localStorage.setItem('wimpeltal.settings.advisor',JSON.stringify({value:true,rev:0,dirty:true}))")
    q = page.locator
    q("[data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Haus"]').tap(timeout=90000)
    q("#game-hud[data-castle=true]").wait_for(timeout=90000)
    advance(page, 35)
    assert q("#advisor").is_hidden()
    advance(page, 9)
    advance(page, 9)
    spoke(page, "welcome")
    portrait = q("[data-advisor=show]")
    assert portrait.is_disabled() and portrait.bounding_box()["width"] > 200
    page.screenshot(path=out / "welcome.png")
    page.touchscreen.tap(70, 118)
    for i, key in enumerate(("welcome", "cancelHouse")):
        spoke(page, key)
        q("[data-hud=military]").tap()
        page.wait_for_function("i => voices[i].ended", arg=i, timeout=15000)
        assert page.evaluate("i => voices[i].elapsed >= voices[i].duration - .15", i)
        q("[data-hub=knights] .hub-close").tap()
    quit_game(page)
    start(page, "Holz", "expandResource")
    q("#advisor-destination.resource canvas").wait_for()
    # The resource can appear before the camera has reached the suggested site.
    q("#advisor-arrow:not(.edge)").wait_for(timeout=4000)
    snapshot(page, out, "resource", 390, 844)
    quit_game(page)
    start(page, "Essen", "feedMine")
    q("[data-hud=stats].jost-target").tap()
    q("[data-action=ShowFoodDistribution].jost-target").tap()
    q("[data-hub=rations] label.jost-target").wait_for()
    assert q(".priority-controls .jost-target input").get_attribute("aria-label") == "Kohlemine"
    snapshot(page, out, "ration", 390, 844)
    assert page.evaluate("voices.filter(v => v.file === 'welcome').length") == 1


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
                guard = harness.Guard(page)
                check(page, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
                guard.check(name)
                print(name, "OK")
