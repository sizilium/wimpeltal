"""Check recruitment with and without a bowyer, then victory mail from format 7.

Usage: py -X utf8 bow_reserve.py <url|package> <output> chrome firefox
"""
import gzip
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def open_military(browser, url, scene):
    p = browser.new_page(viewport=dict(width=1080, height=740), has_touch=True, locale="de-CH")
    guard = harness.Guard(p)
    q = p.locator
    p.add_init_script("localStorage.setItem('wimpeltal.intro','off')")
    p.route("**/__castle", lambda r: r.fulfill(body=scene))
    p.goto(url + "game-config.json")
    p.evaluate("""async () => {
        const {withSaves} = await import('./storage.js');
        const bytes = new Uint8Array(await (await fetch('__castle')).arrayBuffer());
        await withSaves('readwrite', s => s.put(bytes,'Mail.save'));
    }""")
    p.goto(url + '?lang=de', wait_until='domcontentloaded')
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q('[data-hub=load] button[data-slot="Mail"]').tap(timeout=90000)
    q('[data-hud=pause]').tap()
    q('[data-hud=military]').tap()
    panel = q('[data-hub=knights]:visible')
    panel.wait_for()
    return p, guard, panel


def check(browser, url, out):
    out.mkdir(parents=True, exist_ok=True)
    fixtures = Path(__file__).resolve().parents[1] / "Fixtures"
    # ArcheryBowyerSuppliesCastleAcrossSave with WIMPELTAL_BOWYER_SAVE.
    workshop = gzip.decompress((fixtures / "bowyer.save.gz").read_bytes()).replace(
        b"[player 0]", b"[player 0]\n  bow.reserve = 1,0,0", 1)

    # Mission 6 unlocks archery before knight recruitment (mission 11).
    def sixth(scene):
        return scene.replace(b"game_type = 2", b"game_type = 0", 1).replace(
            b"mission_level = 0", b"mission_level = 5", 1)

    p, guard, panel = open_military(browser, url, sixth(workshop))
    assert panel.locator(".knight-recruitment").is_hidden()
    slider = panel.locator('#bow-reserve')
    p.screenshot(path=out / "open.png")
    assert slider.is_visible() and slider.input_value() == '1' and slider.get_attribute('max') == '6', (
        p.evaluate("DotNet.invokeMethod('Wimpeltal.Web','DistributionValues','knights')"), panel.inner_text())
    assert panel.locator('.kit-archer b').inner_text() == '0'
    p.set_viewport_size(dict(width=320, height=568))
    p.wait_for_timeout(300)
    assert slider.evaluate("""e => {
        const r = e.getBoundingClientRect(), sheet = e.closest('[data-sheet]').getBoundingClientRect();
        return r.bottom <= sheet.bottom+1 && r.top >= sheet.top;
    }""")
    bar = slider.bounding_box()
    p.touchscreen.tap(bar["x"] + bar["width"] - 9, bar["y"] + bar["height"] / 2)
    assert panel.locator('.bow-recruitment output').inner_text() == "6 / 6"
    p.screenshot(path=out / 'reserve.png')
    panel.locator('.hub-close').tap()
    p.set_viewport_size(dict(width=1080, height=740))
    p.locator('[data-hud=military]').tap()
    assert slider.input_value() == '6'
    slider.press("Home")
    assert slider.input_value() == '0' and panel.locator('.kit-archer b').inner_text() == '0'
    guard.check("reserve with bowyer")
    p.close()

    # A tower and reserve alone must not expose the controls.
    scene = gzip.decompress((fixtures / "Saves/format-7.save.gz").read_bytes()).replace(
        b"bow.reserve = 1,0,0", b"bow.reserve = 1,1,0", 1)
    p, guard, panel = open_military(browser, url, sixth(scene))
    assert panel.locator("[data-page=recruit]").is_hidden()
    assert panel.locator("[data-page=guard]").get_attribute("aria-pressed") == "true"
    guard.check("empty recruitment")
    p.close()

    p, guard, panel = open_military(browser, url, scene.replace(
        b"[player 0]", b"[player 0]\n  messages = 3,1566,1", 1))
    q = p.locator
    assert panel.locator(".knight-recruitment").is_visible()
    assert panel.locator(".bow-recruitment").is_hidden()
    panel.locator('.hub-close').tap()
    q('[data-hud=messages]').tap()
    q('#letter').wait_for()
    assert 'erobert' in q('#letter').inner_text()
    p.screenshot(path=out / 'victory.png')
    q('#letter button').tap()
    q('[data-hud=build][data-action-code=BuildRoad]').tap(timeout=3500)
    q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for(timeout=3500)
    p.screenshot(path=out / 'road.png')
    guard.check("reserve and captured tower")
    p.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome", "firefox")):
            with harness.browser(pw, name) as browser:
                check(browser, url, Path(sys.argv[2]) / name)
                print(name, "reserve, victory and road passed", flush=True)
