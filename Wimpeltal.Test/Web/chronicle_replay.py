"""Chronicle map, event selection, playback and jump to the live map.

    py -X utf8 chronicle_replay.py <web package> <screenshots> chrome firefox
"""
import sys
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness


def start(page, url):
    q = page.locator
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q("#front-menu [data-menu=missions]").tap(timeout=90000)
    q("#touch-start").tap()
    q("#production-guide footer > button").tap(timeout=90000)
    q("#game-hud").wait_for()
    # Make the start and the foundation distinct points on the timeline.
    page.wait_for_function("() => DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now >= 3")
    x, y = page.evaluate("""() => {
        const key = (x,y) => DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x,y) === 'BuildCastle';
        for (let y=220;y<400;y+=7) for (let x=380;x<580;x+=7)
            if (key(x,y) && key(x-3,y) && key(x+3,y) && key(x,y-3) && key(x,y+3)) return [x,y];
    }""")
    page.touchscreen.tap(x, y)
    q("[data-hud=build][data-action-code=BuildCastle]").tap()
    q("#game-hud[data-castle=true]").wait_for()
    q("[data-hud=fast]").tap()
    page.wait_for_function("""() => {
        const log = DotNet.invokeMethod('Wimpeltal.Web','Chronicle');
        return log.entries.length && log.now > log.entries[0].t + 16;
    }""")
    q("[data-hud=pause]").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()


def check(browser, url, out, name):
    page = browser.new_page(viewport={"width": 960, "height": 640}, has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    start(page, url)
    q = page.locator
    q("[data-hud=stats]").tap()
    q("[data-endgame=chronicle]").tap()
    panel = q("[data-hub=chronicle]:visible")
    slider = panel.locator(".realm-replay input")
    castle = panel.locator(".chronicle [data-kind=castle]")
    slider.wait_for()
    assert int(slider.get_attribute("max")) > 0
    assert slider.input_value() == slider.get_attribute("max")
    foundation = page.evaluate("""() => {
        const {width,height,frames}=DotNet.invokeMethod("Wimpeltal.Web","RealmReplay");
        const {entries}=DotNet.invokeMethod("Wimpeltal.Web","Chronicle");
        const {cell,t}=entries.find(e=>e.kind==="castle");
        const castle=i=>(atob(frames[i].data).charCodeAt(cell)&31)===31;
        // Mission 1 is an island: its map is not centred on the castle, so the castle must be the only one.
        const castles=i=>[...atob(frames[i].data)].filter(c=>(c.charCodeAt(0)&31)===31).length;
        const n=frames.findIndex(f=>f.seconds===t);
        return cell>=0 && cell<width*height && castles(n)===1 && frames[0].seconds===0 && !castle(0) && n>0 && castle(n) ? n : -1;
    }""")
    assert foundation > 0
    castle.locator(".chronicle-event").tap()
    assert slider.input_value() == str(foundation)
    assert panel.locator(".realm-replay output").inner_text() == castle.locator("time").inner_text()
    assert panel.locator(".chronicle-event[aria-current]").count() == 1
    panel.locator(".realm-replay button").tap()
    page.wait_for_function("n => +document.querySelector('.chronicle-map input').value > n", arg=foundation)
    for width, height in ((960, 640), (320, 655), (844, 390)):
        page.set_viewport_size({"width":width, "height":height})
        castle.locator(".chronicle-event").tap()
        assert panel.evaluate("el => el.scrollWidth <= el.clientWidth + 1")
        assert panel.locator(".realm-replay canvas").bounding_box()["width"] >= 100
        panel.screenshot(path=out / f"{name}-chronicle-{width}.png")
    castle.locator(".chronicle-go").tap()
    q("#game-menus").wait_for(state="hidden")
    guard.check(name)
    page.close()
    print(name, "chronicle map, time, play and jump passed", flush=True)


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome","firefox")):
            with harness.browser(pw, name) as browser:
                check(browser, url, out, name)
