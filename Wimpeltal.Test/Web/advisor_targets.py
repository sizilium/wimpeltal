"""Exercise both flag pointers and the watch/reserve walkthrough on real saved games."""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness
from advisor import prepare, hints, wait_for_tip, snapshot, quit_game, reachable, spoke


def start(page, slot, key):
    q = page.locator
    page.set_viewport_size(dict(width=390, height=844))
    q("[data-menu=load]").tap()
    q(f'[data-hub=load] button[data-slot="{slot}"]').tap(timeout=90000)
    q("#game-hud[data-castle=true]").wait_for(timeout=90000)
    wait_for_tip(page)
    assert q("#advisor").get_attribute("data-key") == key, (slot, hints(page))
    spoke(page, key)
    q("[data-advisor=show]").tap()


def crossing(page, out, slot, key):
    start(page, slot, key)
    route = next(h for h in hints(page) if h[0] == key)
    endpoints = (int(route[1]), int(route[5]))
    assert min(endpoints) >= 0 and endpoints[0] != endpoints[1], route
    markers = [page.locator("#advisor-" + suffix) for suffix in ("arrow", "destination")]
    for marker in markers:
        marker.wait_for(timeout=4000)
        assert marker.evaluate("m=>getComputedStyle(m).pointerEvents!=='none'")
    for w, h in ((390,844), (568,320), (1280,800)):
        snapshot(page, out, slot, w, h)
        a,b = [marker.bounding_box() for marker in markers]
        for point in (a,b):
            assert 0 < point["x"] < w-point["width"] and 0 <= point["y"] < h, (w,h,a,b)
        assert abs(a["x"] - b["x"]) > 40 and abs(a["y"] - b["y"]) < 40, (w,h,a,b)
    # The overview initially frames both flags. Tapping each arrow must centre
    # its own flag, with one column of tolerance for staggered map rows.
    for marker, position in zip(markers, endpoints):
        marker.tap()
        page.wait_for_function(
            "p => Math.abs(DotNet.invokeMethod('Wimpeltal.Web','CameraView')[0] - p) <= 1",
            arg=position, timeout=4000)
    quit_game(page)
    assert all(m.is_hidden() for m in markers)


def garrison(page, out):
    start(page,"Bewachung","garrison")
    q = page.locator
    q("[data-hud=military].lesson-target").tap()
    q("[data-page=guard].lesson-target").tap()
    for index,key in enumerate(("watch","reserve")):
        page.wait_for_function("key=>voices.some(v=>v.file===key)",arg=key,timeout=24000)
        for w,h in ((390,844),(568,320),(320,568),(1280,800)):
            snapshot(page, out, key, w,h)
            label = q(".post-settings label.jost-target")
            assert label.evaluate("""(row,i)=>{
                const slider=row.querySelector('input'), rect=slider.getBoundingClientRect();
                const style=getComputedStyle(row), box=row.getBoundingClientRect();
                const x=box.left+parseFloat(style.getPropertyValue('--thumb-x'));
                const y=box.top+parseFloat(style.getPropertyValue('--thumb-y'));
                return row.parentNode.querySelectorAll('label')[i]===row &&
                    x>=rect.left && x<=rect.right && y>=rect.top && y<=rect.bottom &&
                    x>0 && x<innerWidth && y>0 && y<innerHeight;
            }""",index), (w,h,key,label.bounding_box())
            reachable(q(".jost-note button"))
    q(".jost-note button").tap()
    assert q(".jost-note").count()==0


def check(browser, url, saves, out):
    out.mkdir(parents=True, exist_ok=True)
    page=browser.new_page(viewport=dict(width=390,height=844),has_touch=True,locale="de-CH")
    errors=[]
    page.on("pageerror", lambda exc: errors.append(str(exc)))
    page.set_default_timeout(12000)
    try:
        prepare(page,url,saves)
        page.evaluate("localStorage.setItem('wimpeltal.settings.advisor',JSON.stringify({value:true,rev:0,dirty:true}))")
        crossing(page,out,"Weg","shortcut")
        crossing(page,out,"Boot","boatShortcut")
        garrison(page,out)
        assert not errors, errors
        print(out.name, "OK")
    except Exception:
        page.screenshot(path=out/"failure.png")
        print(errors, page.evaluate("voices"))
        raise
    finally:
        page.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                check(browser,url,Path(sys.argv[2]),Path(sys.argv[3])/name)
