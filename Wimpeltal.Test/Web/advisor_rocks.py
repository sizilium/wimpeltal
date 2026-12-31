"""Show the real watch site and outcrop. Build the indicated hut by touch.

    Set WIMPELTAL_ADVISOR_ROCKS to Felsen.save for AdvisorBuildsAWatchOnlyForAMajorityOfClaimableRocks.
    py -E -X utf8 advisor_rocks.py <web folder> <save folder> <screenshots> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness
from advisor import hints, prepare, snapshot, wait_for_tip
from advisor_build import visible_target


def check(browser, url, saves, out):
    out.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=390, height=844), locale="de-CH", has_touch=True)
    page.set_default_timeout(12000)
    guard = harness.Guard(page)
    q = page.locator
    try:
        prepare(page, url, saves, ("Felsen",))
        q("[data-menu=load]").tap()
        q('[data-hub=load] button[data-slot="Felsen"]').tap(timeout=90000)
        q("#game-hud[data-castle=true]").wait_for(timeout=90000)
        wait_for_tip(page)
        card = q("#advisor")
        assert card.get_attribute("data-key") == "expandStone", hints(page)
        assert card.locator("span").inner_text() == "Baue dort eine Wachhütte, um an die Felsen heranzukommen."
        assert not page.evaluate("voices")
        snapshot(page, out, "caption", 390, 844)
        q("[data-advisor=show]").tap()
        q("#advisor-arrow:not(.edge)").wait_for()
        q("#advisor-destination.resource canvas").wait_for()
        assert q("#minimap i.advice").count() == q("#minimap i.destination").count() == 1
        snapshot(page, out, "rocks", 390, 844)
        row = next(h for h in hints(page) if h[0] == "expand" and h[7] == "Stonecutter")
        for marker, pos, name in (("destination", row[6], "stone"), ("arrow", row[1], "hut")):
            q("#advisor-" + marker).tap()
            page.wait_for_function(
                "p => Math.abs(DotNet.invokeMethod('Wimpeltal.Web','CameraView')[0] - p) <= 1", arg=int(pos))
            page.screenshot(path=out / (name + ".png"))
        q("[data-hud=build]").tap()
        target = q('.construction [data-build="Hut"].jost-target')
        target.wait_for()
        visible_target(target)
        assert target.get_attribute("data-action") == "Build:Hut"
        page.screenshot(path=out / "watch.png")
        target.tap()
        for selector in ("#game-menus", "#advisor", "#advisor-arrow", "#advisor-destination"):
            q(selector).wait_for(state="hidden")
        guard.check(out.name)
        print(out.name, "watch and rocks OK")
    except Exception:
        page.screenshot(path=out / "failure.png")
        print(out.name, guard.problems(), flush=True)
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
