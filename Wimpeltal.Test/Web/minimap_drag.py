"""Drag across a construction site and open ground while measuring every frame.

    py -E -X utf8 minimap_drag.py <package> <screenshots> [chrome webkit firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness
from tutorial_jost import target


def check(browser, url, out, name):
    page = browser.new_page(has_touch=True, viewport=dict(width=390, height=844),
                            device_scale_factor=2, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    cdp = page.context.new_cdp_session(page) if name == "chrome" else None
    page.add_init_script("localStorage.setItem('wimpeltal.productionGuideSeen','1')")
    page.goto(url, wait_until="domcontentloaded")
    q("[data-menu=missions]").tap(timeout=90000)
    q("#touch-start").tap(timeout=90000)
    q("#game-hud").wait_for(timeout=90000)
    page.touchscreen.tap(*target(page, ["BuildCastle"]))
    q("[data-hud=build][data-action-code=BuildCastle]").tap()
    q("#game-hud[data-castle=true]").wait_for()
    q("[data-hud=pause]").tap()
    q("[data-hud=map]").tap()
    canvas = q("#minimap canvas").first
    canvas.wait_for()
    # Mission 1, three tiles west of the castle. A site adds Demolish to the bar.
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',29,32)")
    q("[data-hud=build][data-action-code=BuildSmall]").tap()
    q("[data-build=Lumberjack]").tap()
    q("#game-menus").wait_for(state="hidden")
    q("[data-hud=secondary]").wait_for()
    for w, h, inset in ((390, 844, 0), (844, 390, 47), (667, 375, 0), (844, 390, 0)):
        page.set_viewport_size(dict(width=w, height=h))
        page.evaluate("""v => {
            for (const side of ['--left','--right']) document.body.style.setProperty(side, v+'px');
        }""", inset)
        page.wait_for_timeout(350)
        box = canvas.bounding_box()
        canvas.evaluate("""c => {
            const panel = c.parentElement, hud = document.querySelector('#game-hud');
            window.dragFrames = [];
            function record() {
                const map = panel.getBoundingClientRect(), bar = hud.getBoundingClientRect();
                dragFrames.push([map.x, map.y, map.width, map.height, c.width, c.height,
                    map.bottom <= bar.top || map.left >= bar.right]);
                window.dragFrame = requestAnimationFrame(record);
            }
            record();
        }""")
        # WebKit supports touch taps only, so use mouse capture for the drag.
        # Firefox in touch mode emits pointer events only for finger taps.
        label = f"{name}-{w}-{inset}"
        for i, u in enumerate((.8, 29/64, .2, 29/64, .8)):
            x, y = box["x"] + u * box["width"], box["y"] + box["height"] / 2
            if cdp:
                cdp.send("Input.dispatchTouchEvent", dict(type="touchMove" if i else "touchStart",
                                                         touchPoints=[dict(x=x, y=y, id=1)]))
            elif name == "firefox":
                page.touchscreen.tap(x, y)
            else:
                page.mouse.move(x, y)
                if not i:
                    page.mouse.down()
            q("[data-hud=secondary]").wait_for(state="visible" if i % 2 else "hidden", timeout=4000)
            if i < 3:
                page.screenshot(path=out / f"{label}-{i}.png", scale="css")
        if cdp:
            cdp.send("Input.dispatchTouchEvent", dict(type="touchEnd", touchPoints=[]))
        elif name == "webkit":
            page.mouse.up()
        page.wait_for_timeout(150)
        frames = page.evaluate("cancelAnimationFrame(dragFrame); dragFrames")
        assert len(frames) > 4 and frames[0][-1] and all(f == frames[0] for f in frames), (label, set(map(tuple, frames)))
        print(label, len(frames), "frames, stable map", frames[0][:4], flush=True)
    guard.check(name)
    page.close()


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], supported=("chrome", "webkit", "firefox")):
            with harness.browser(pw, name) as browser:
                check(browser, url, out, name)
