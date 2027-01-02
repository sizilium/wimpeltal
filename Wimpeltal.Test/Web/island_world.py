"""Choose the island world, start it and try to leave it: the camera, the mini-map
and the sea end at the edge of the map.

    py -X utf8 island_world.py <package> <screenshots> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness

PROFILES = dict(phone=(390, 844, True, "medium"), desktop=(1280, 800, False, "high"), eco=(1000, 695, False, "low"))


def check(browser, url, name, profile, out, world=1):
    width, height, touch, graphics = PROFILES[profile]
    # Playwright's Firefox sends no pointer events for the mouse in a touch context.
    page = browser.new_page(viewport=dict(width=width, height=height), has_touch=touch and name != "firefox", locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    page.add_init_script(f"""for (const [k,v] of [["graphics","{graphics}"],["productionGuideSeen","1"],["jost.welcome","1"]])
        localStorage.setItem("wimpeltal." + k, v)""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q("#front-menu [data-menu=new]").click(timeout=90000)
    worlds = q("#touch-setup .setup-island button")
    worlds.first.wait_for(timeout=90000)
    assert worlds.evaluate_all("b => b.map(x => [x.getAttribute('aria-label'), x.getAttribute('aria-pressed')])") == \
        [["Endloswelt", "true"], ["Inselwelt", "false"], ["Inseln", "false"]]
    worlds.nth(world).click()
    assert worlds.nth(world).get_attribute("aria-pressed") == "true"
    page.wait_for_timeout(300)
    assert q("#touch-setup section").evaluate("s => s.scrollHeight <= s.clientHeight + 1"), "the dialog needs scrolling"
    page.screenshot(path=out / f"{name}-{profile}-{world}-setup.png")
    q("#touch-start").click()
    q("#game-hud").wait_for(timeout=90000)
    q("[data-hud=map]").click()
    q("#minimap").wait_for()

    def view():
        page.wait_for_timeout(250)
        return page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','CameraView')")[0]

    def drag(dx, dy):
        page.mouse.move(width / 2, height / 2)
        page.mouse.down(button="right")
        for i in range(1, 7):
            page.mouse.move(width / 2 + dx * i / 6, height / 2 + dy * i / 6)
            page.wait_for_timeout(20)
        page.mouse.up(button="right")

    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',0,0)")
    corner = view()
    page.wait_for_timeout(800)
    page.screenshot(path=out / f"{name}-{profile}-{world}-corner.png")
    for dx, dy in ((150, 0), (0, 150), (150, 150)):
        drag(dx, dy)
        assert view() == corner, "the camera left the map"
    drag(-150, -150)
    assert view() != corner, "the map does not follow the drag"
    # Dragging in the mini-map beyond each corner stays on the map, too.
    box = q("#minimap canvas").first.bounding_box()
    seen = set()
    for u, v in ((0, 0), (1, 0), (1, 1), (0, 1), (.5, .5)):
        page.mouse.move(box["x"] + (.2 + .6 * u) * box["width"], box["y"] + (.2 + .6 * v) * box["height"])
        page.mouse.down()
        page.mouse.move(box["x"] + (1.02 * u - .01) * box["width"], box["y"] + (1.02 * v - .01) * box["height"], steps=4)
        page.mouse.up()
        seen.add(view())
    assert corner in seen and len(seen) == 5, (corner, seen)
    q("[data-hud=map]").click()
    guard.check(name)
    print(name, profile, "islands" if world == 2 else "island", "setup, corners and mini-map OK", flush=True)
    page.close()


if __name__ == "__main__":
    folder = Path(sys.argv[2])
    folder.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                for profile in PROFILES:
                    for world in (1, 2):
                        check(browser, url, name, profile, folder, world)
