"""Save in a mission, restart the browser game and play the chronicle from 00:00.

    py -E -X utf8 chronicle_save.py <web package> <screenshots> chrome firefox
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness
from chronicle_replay import start


def history(page):
    return page.evaluate("""() => {
        const {from,now,entries}=DotNet.invokeMethod("Wimpeltal.Web","Chronicle");
        const {frames}=DotNet.invokeMethod("Wimpeltal.Web","RealmReplay");
        return {from,now,entries:entries.map(({index,...event})=>event),frames};
    }""")


def check(browser, url, out, name):
    page = browser.new_page(viewport={"width": 960, "height": 640}, has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    start(page, url)
    before = history(page)
    q("[data-hud=game]").tap()
    q("[data-hub=game] [data-action=ShowSave]").tap()
    q("#slot-name").fill("Chronik")
    q("#slot-write").tap()
    q("[data-hub=save]").wait_for(state="hidden")
    guard.check(name)

    harness.reload(page)
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q("[data-hub=load] [data-slot=Chronik]").tap(timeout=90000)
    q("#game-hud[data-castle=true]").wait_for()
    q("[data-hud=fast]").tap()
    page.wait_for_function("t => DotNet.invokeMethod('Wimpeltal.Web','Chronicle').now > t+16", arg=before["now"])
    q("[data-hud=pause]").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()
    after = history(page)
    q("[data-hud=stats]").tap()
    q("[data-endgame=chronicle]").tap()
    panel = q("[data-hub=chronicle]:visible")
    panel.screenshot(path=out / f"{name}-loaded.png")
    times = [frame["seconds"] for frame in after["frames"]]
    assert after["from"] == before["from"] == times[0] == 0, (after["from"], times)
    assert before["entries"] and after["entries"] == before["entries"], after["entries"]
    # The last live picture between samples may be replaced as the game advances.
    recorded = before["frames"][:-1]
    assert len(recorded) >= 3 and after["frames"][:len(recorded)] == recorded, times
    assert times == sorted(set(times)) and times[-1] > before["now"], times

    slider = panel.locator(".realm-replay input")
    clock = panel.locator(".realm-replay output")
    castle = panel.locator(".chronicle [data-kind=castle]")
    assert slider.input_value() == str(len(times) - 1)
    slider.press("Home")
    assert clock.inner_text() == "00:00"
    assert not panel.locator(".chronicle-event[aria-current]").count()
    panel.screenshot(path=out / f"{name}-start.png")
    panel.locator(".realm-replay button").tap()
    page.wait_for_function("""() => {
        const slider=document.querySelector('.chronicle-map input');
        return slider.value===slider.max;
    }""")
    castle.locator(".chronicle-event").tap()
    assert clock.inner_text() == castle.locator("time").inner_text() != "00:00"
    panel.screenshot(path=out / f"{name}-castle.png")
    castle.locator(".chronicle-go").tap()
    q("#game-menus").wait_for(state="hidden")
    guard.check(name)
    page.close()
    print(name, "chronicle saved at", before["now"], "and replayed", times, flush=True)


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, out, name)
