"""Playing full screen on a touch device: the inn's band, the page scale, the screen.

    py -X utf8 play_comfort.py <url|package folder> <output folder> [chrome]

- The inn plays with the music switched off, at the level of the sound effects,
  and stops on leaving. With the effects off as well it stays silent.
- Two fingers on the interface never scale the page. The world still zooms.
- The screen is kept on during a match and given back in the main menu.
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness

HOOKS = """
window.tracks = []; window.gains = []; window.locks = {asked:0, held:0};
const OwnAudio = window.Audio;
window.Audio = function(...a) { const t = new OwnAudio(...a); tracks.push(t); return t; };
const makeGain = AudioContext.prototype.createGain;
AudioContext.prototype.createGain = function() { const g = makeGain.call(this); gains.push(g); return g; };
Object.defineProperty(navigator, "wakeLock", {value: {request: async () => {
    locks.asked++; locks.held++;
    return {released:false, release() { if (!this.released) { this.released = true; locks.held--; } return Promise.resolve(); }};
}}});
"""
PLAYING = "tracks.filter(t => !t.paused && t.src.includes('wirtshaus')).length"
SCORE = "tracks.filter(t => !t.paused && t.src && !t.src.includes('wirtshaus')).length"
INN = "async on => (await import('./wimpeltal.js')).tavernMusic(on)"


def run(browser, url, name, effects):
    context = browser.new_context(viewport=dict(width=1024, height=768), has_touch=True, is_mobile=True, locale="de-CH")
    context.add_init_script(HOOKS + "try { localStorage.setItem('wimpeltal.music','off');"
                            f"localStorage.setItem('wimpeltal.sound','{effects}'); localStorage.setItem('wimpeltal.productionGuideSeen','1'); }} catch {{}}")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    page.goto(url, wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=missions]").click(timeout=120000)
    page.locator("#touch-start").click()
    page.locator("[data-hud=game]").wait_for(timeout=90000)
    page.wait_for_timeout(800)
    page.touchscreen.tap(300, 690)  # The first touch in the game unlocks the sound.
    page.wait_for_function("gains.length > 2")
    assert not page.evaluate("tracks.some(t => !t.paused)"), "music is off"
    page.evaluate(INN, 1)
    page.wait_for_timeout(1200)
    assert page.evaluate(PLAYING) == (effects == "on"), (effects, page.evaluate("tracks.map(t=>[t.src,t.paused])"))
    if effects == "on":
        loud = page.evaluate("gains[1].gain.value")
        assert loud > .2
        # Towards the edge of the picture the band gets quieter without starting again.
        page.evaluate(INN, .1)
        page.wait_for_timeout(700)
        assert abs(page.evaluate("gains[1].gain.value") - loud * .1) < .01
        assert page.evaluate(PLAYING) == 1
        page.wait_for_function("locks.held === 1", timeout=8000)
        cdp = context.new_cdp_session(page)

        def pinch(x, y):
            for i in range(9):
                d = 30 + i * 18
                points = [dict(x=x - d, y=y, id=1), dict(x=x + d, y=y, id=2)]
                cdp.send("Input.dispatchTouchEvent", dict(type="touchStart" if not i else "touchMove", touchPoints=points))
                page.wait_for_timeout(16)
            cdp.send("Input.dispatchTouchEvent", dict(type="touchEnd", touchPoints=[]))
            page.wait_for_timeout(300)
            return page.evaluate("visualViewport.scale")

        assert pinch(512, 384) == 1
        box = page.locator("#game-hud button:visible").first.bounding_box()
        assert pinch(box["x"] + box["width"] / 2, box["y"] + box["height"] / 2) == 1
        assert page.evaluate("getComputedStyle(document.documentElement).touchAction") == "pan-x pan-y"
        page.evaluate("document.querySelector('#game-hud').dispatchEvent(new WheelEvent('wheel',{ctrlKey:true,bubbles:true,cancelable:true}))")
    page.evaluate(INN, False)
    page.wait_for_timeout(1300)
    assert not page.evaluate("tracks.some(t => !t.paused)"), "the band stops on leaving"
    if effects == "on":
        # With music on, the score steps back a little and plays on beneath the band.
        page.evaluate("async () => (await import('./wimpeltal.js')).musicEnabled(true)")
        page.wait_for_function(SCORE + " === 1")
        page.wait_for_timeout(300)
        alone = page.evaluate("gains[2].gain.value")
        page.evaluate(INN, 1)
        page.wait_for_timeout(2200)
        beneath = page.evaluate("gains[2].gain.value")
        assert page.evaluate(PLAYING) == 1 and page.evaluate(SCORE) == 1
        assert alone * .5 < beneath < alone * .7, (alone, beneath)
        page.evaluate(INN, 0)
        page.wait_for_timeout(2200)
        assert page.evaluate(PLAYING) == 0 and page.evaluate(SCORE) == 1
        assert abs(page.evaluate("gains[2].gain.value") - alone) < .02
    guard.check(name)
    context.close()
    print(name, "effects", effects, "passed", flush=True)


if __name__ == "__main__":
    target, folder = sys.argv[1:3]
    Path(folder).mkdir(parents=True, exist_ok=True)
    with harness.package_url(target) as address, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:], default=("chrome",), supported=("chrome",)):
            with harness.browser(pw, name) as browser:
                for effects in ("on", "off"):
                    run(browser, address, name, effects)
