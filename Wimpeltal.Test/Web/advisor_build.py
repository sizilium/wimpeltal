"""Jost's actual build sites, including expansion, alternate names and mines.

Generate fixtures by running the Advisor tests with WIMPELTAL_ADVISOR_BUILD
set to a directory and WIMPELTAL_ADVISOR_EXPAND to Holz.save inside it.

    py -E -X utf8 advisor_build.py <web package> <fixtures> <screenshots> [chrome firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
from advisor import prepare, advance, quit_game, hints
from advisor_targets import start
from touch_gestures import make_swipe
import harness


CASES = {
    "Holz": ("Hut", "Military"),
    "weaponSmith": ("WeaponSmith", "Production"),
    "arena": ("TrainingArena", "Military"),
    "moveFishery": ("Fisher", "Basics"),
    "pigsNeedFarm": ("Farm", "Production"),
    "sawmill": ("Sawmill", "Production"),
    "ironMine": ("IronMine", "Mines"),
    "geologist": (None, "Mines"),
    "lumberjack": ("Lumberjack", "Basics"),
}
PAGES = {"Military": "TrainingArena", "Production": "Sawmill", "Basics": "Lumberjack", "Mines": "IronMine"}


def other_site(page):
    # A different valid site in the same view. A similar set of
    # buildings is no reason to carry over the first site's recommendation.
    q = page.locator
    sites = q("[data-hud=sites]")
    if sites.get_attribute("aria-pressed") != "true":
        sites.tap()
        q("[data-hud=sites][aria-pressed=true]").wait_for()
    point = page.evaluate("""() => {
        const key = (x,y) => DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',480+x,320+y);
        for (let r=40;r<200;r+=8) for (let angle=0;angle<6.28;angle+=.17) {
            const x=Math.round(r*Math.cos(angle)), y=Math.round(r*Math.sin(angle));
            if (Math.abs(x)>122) continue;
            const action=key(x,y);
            if (['BuildLarge','BuildSmall'].includes(action) &&
                [[4,0],[-4,0],[0,4],[0,-4]].every(([dx,dy])=>key(x+dx,y+dy)===action))
                return [innerWidth/2+x*innerHeight/640, innerHeight/2+y*innerHeight/640];
        }
    }""")
    assert point
    page.touchscreen.tap(*point)
    page.wait_for_timeout(450)
    if not q(".construction").is_visible():
        q("[data-hud=build]").tap()
    q(".construction .build-grid").wait_for()
    assert not q(".construction .lesson-target").count()
    assert "advice:" not in page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','ConstructionChoices')")
    q(".construction .hub-close").tap()
    q("#game-menus").wait_for(state="hidden")
    arrow = q("#advisor-arrow:not(.edge)")
    arrow.wait_for()
    x,y = arrow.evaluate("e=>{const b=e.getBoundingClientRect();return [b.x+b.width/2,b.bottom+8]}")
    page.touchscreen.tap(x,y)
    page.wait_for_timeout(450)


def visible_target(button):
    assert button.evaluate("""button => {
        const b = button.getBoundingClientRect(), g = button.parentNode.getBoundingClientRect();
        const arrow = getComputedStyle(button, "::before");
        return b.top>=g.top-1 && b.bottom<=g.bottom+1 && arrow.pointerEvents==="none" &&
            parseFloat(arrow.height)>0 && button.contains(document.elementFromPoint(b.x+b.width/2,b.y+12));
    }"""), button.bounding_box()


def check(page, name, url, saves, out):
    q = page.locator
    prepare(page, url, saves, tuple(CASES))
    page.evaluate("localStorage.setItem('wimpeltal.settings.advisor',JSON.stringify({value:true,rev:0,dirty:true}))")
    build = q("[data-hud=build]")
    grid = q(".construction .build-grid")
    for slot, (key, group) in CASES.items():
        start(page, slot, "expandResource" if slot == "Holz" else slot)
        q("#advisor-arrow").wait_for()
        if slot == "Holz":
            q("[data-advisor=close]").tap()
            advance(page, 4)
            assert q("#advisor-arrow").is_visible()
        if slot == "lumberjack":
            other_site(page)
        if not grid.is_visible():
            build.tap()
        grid.wait_for()
        active = q(".build-tabs [aria-pressed=true]")
        assert PAGES[group] in active.get_attribute("data-choices").split(), (slot, hints(page))
        target = grid.locator(".lesson-target.jost-target")
        if key:
            assert target.count() == 1 and target.get_attribute("data-build") == key, slot
            assert target.get_attribute("data-action") == "Build:" + key
            visible_target(target)
        else:
            assert not grid.locator(".lesson-target").count()
        page.screenshot(path=out / f"{slot}.png")
        if slot == "weaponSmith":
            for w,h in ((568,320), (744,1133), (320,568)):
                page.set_viewport_size(dict(width=w, height=h))
                page.wait_for_timeout(350)
                visible_target(target)
                page.screenshot(path=out / f"smith-{w}.png")
            if name == "chrome":
                before = grid.evaluate("g=>g.scrollTop")
                box = grid.bounding_box()
                swipe = make_swipe(page, page.context.new_cdp_session(page))
                swipe(115, int(box["y"] + 32), 0, 100)
                page.wait_for_timeout(500)
                assert grid.evaluate("g=>g.scrollTop") < before
            q('.build-tabs [data-choices~="Lumberjack"]').tap()
            page.wait_for_timeout(850)
            assert "Lumberjack" in active.get_attribute("data-choices")
            assert not target.count()
            q('.build-tabs [data-choices~="WeaponSmith"]').tap()
            visible_target(target)
        if slot == "Holz":
            # A menu opened during the extra thirteen seconds remains usable.
            advance(page, 12)
            visible_target(target)
        if key:
            target.tap()
            q("#game-menus").wait_for(state="hidden")
            q("#advisor-arrow").wait_for(state="hidden", timeout=2500)
        else:
            q(".construction .hub-close").tap()
        print(name, slot, key, group, flush=True)
        quit_game(page)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            out = Path(sys.argv[3]) / name
            out.mkdir(parents=True, exist_ok=True)
            with harness.browser(pw, name) as browser:
                page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
                page.set_default_timeout(10000)
                guard = harness.Guard(page)
                try:
                    check(page, name, url, Path(sys.argv[2]), out)
                    guard.check(name)
                except Exception:
                    page.screenshot(path=out / "failure.png")
                    print(guard.problems(), flush=True)
                    raise
