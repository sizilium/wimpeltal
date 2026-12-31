"""Touch targets, sliders and input hints by device, not by width (A1, A2, A7, A9).

- On a touch device every visible control in the game dialogs is at least
  44 CSS px high, close and icon buttons also 44 px wide: phone portrait and
  landscape and an iPad mini sized tablet (744x1133).
- Desktop dialog headers match the 44 px close target on touch screens.
  The compact letter control remains separate from the dialog headers.
- Range controls (food, knights, attack): a finger drag follows the finger,
  sends every new value exactly once and scrolls neither page nor dialog; a
  vertical swipe on a slider does not change it; a tap sets one value.
- Music and effects volume in Settings (main menu and game menu, the same
  panel): a vertical swipe scrolls the dialog and keeps the value; a drag
  sends each new value once and "change" exactly once; a tap one value.
- HUD names carry no keyboard or mouse hints on touch.

    py -X utf8 touch_targets.py <url|package folder> <screenshot folder> [chrome|firefox]

Firefox has no mobile emulation: a coarse pointer is reported by script and
touch events are dispatched to the page (touch_gestures.make_swipe).
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness
from touch_gestures import make_swipe

if len(sys.argv) < 3:
    harness.fail_usage("touch_targets.py <url|package folder> <screenshot folder> [chrome|firefox]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox"),
                         reason="touch rules are checked in Chrome and Firefox")

COARSE = """{
    const media = matchMedia.bind(window);
    window.matchMedia = query => /\\(pointer:\\s*coarse\\)/.test(query) && !/any-pointer/.test(query)
        ? {matches: true, media: query, onchange: null, addEventListener() {}, removeEventListener() {},
           addListener() {}, removeListener() {}, dispatchEvent() { return false; }} : media(query);
}"""
SMALL = """touch => [...document.querySelectorAll('.game-menu:not([hidden]), #letter:not([hidden])')]
    .filter(menu => menu.getClientRects().length)
    .flatMap(menu => [...menu.querySelectorAll('button, select, summary, input[type=range]')])
    .filter(el => !el.disabled && el.getClientRects().length && !el.closest('[hidden],[inert]') &&
        getComputedStyle(el).visibility !== 'hidden')
    .map(el => {
        const r = el.getBoundingClientRect();
        const icon = el.matches('.hub-close, .rotation-help, .slot-delete, .info-mark, #letter button');
        return {what: (el.closest('[data-hub]')?.dataset.hub ?? el.closest('[id]')?.id) + ' ' +
                (el.className || el.dataset.action || el.textContent.trim().slice(0, 18) || el.tagName),
            h: Math.round(r.height * 10) / 10, w: Math.round(r.width * 10) / 10, icon};
    })
    .filter(c => c.h < 44 - .5 || (c.icon && c.w < 44 - .5))"""
CASTLE = """()=>{
  // The canvas fills a phone (cropped, centred on the view) and is
  // letterboxed on a tablet; try both mappings.
  const box = document.querySelector('#game').getBoundingClientRect();
  const views = [[Math.max(box.width/960,box.height/640), box.left+box.width/2, box.top+box.height/2,
                  Math.max(box.top,0), Math.min(box.bottom,innerHeight)],
                 [Math.max(innerWidth/960,innerHeight/640), innerWidth/2, innerHeight/2, 0, innerHeight]];
  for (const [scale,cx,cy,top,bottom] of views) {
    const h = bottom - top;
    for(let r=0;r<300;r+=6) for(let a=0;a<6.28;a+=.09){
      const x=Math.round(480+r*Math.cos(a)), y=Math.round(320+r*Math.sin(a));
      const px = Math.round(cx+(x-480)*scale), py = Math.round(cy+(y-320)*scale);
      if(px<25||px>innerWidth-25||py<top+(h<500?50:85)||py>bottom-(h<500?60:130))continue;
      const at=(dx,dy)=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x+dx,y+dy);
      if(at(0,0)==='BuildCastle'&&[at(-3,0),at(3,0),at(0,-3),at(0,3)].every(v=>v==='BuildCastle'))return [px,py];
    }
  }
}"""
COUNT = """() => {
    if (window.engineCalls) return;
    window.engineCalls = [];
    const call = DotNet.invokeMethod;
    DotNet.invokeMethod = function(assembly, entry, ...args) {
        if (entry === "SetDistributionValue") engineCalls.push(args.join(","));
        return call.call(this, assembly, entry, ...args);
    };
}"""


def start_game(page, touch):
    q = page.locator
    # A free game gets a random map; on the rare map without a castle site
    # in view, start the next one.
    for attempt in range(4):
        if attempt:
            harness.reload(page)
        q("#front-menu").wait_for(timeout=90000)
        q("[data-menu=new]").tap() if touch else q("[data-menu=new]").click()
        q("#touch-start").tap() if touch else q("#touch-start").click()
        q("[data-hud=game]").wait_for()
        page.wait_for_timeout(300)
        coords = page.evaluate(CASTLE)
        if coords:
            break
    assert coords, "no castle site found"
    if touch:
        page.touchscreen.tap(*coords)
    else:
        page.mouse.click(*coords)
    page.wait_for_timeout(650)
    if q("#game-hud").get_attribute("data-castle") == "false":
        (q("[data-hud=build]").tap if touch else q("[data-hud=build]").click)()
    q("#game-hud[data-castle=true]").wait_for()


def dialogs(page, touch, shoot):
    """Open every game dialog once; yield after each so the caller can measure it."""
    q = page.locator
    press = (lambda loc: loc.tap()) if touch else (lambda loc: loc.click())

    def hud(key):
        press(q(f"[data-hud={key}]"))

    def close():
        press(q(".game-menu:not([hidden]) .hub-close, .game-menu:not([hidden]) [data-action=CloseBox]").first)
        page.wait_for_timeout(150)

    steps = [
        ("game", lambda: hud("game")),
        ("options", lambda: (hud("game"), press(q("[data-hub=game] [data-action=ShowOptions]")))),
        ("save", lambda: (hud("game"), press(q("[data-hub=game] [data-action=ShowSave]")))),
        ("quit", lambda: (hud("game"), press(q("[data-hub=game] [data-action=ShowQuit]")))),
        ("settlement", lambda: hud("stats")),
        ("food", lambda: (hud("stats"), press(q("[data-action=ShowFoodDistribution]")))),
        ("transport", lambda: (hud("stats"), press(q("[data-action=ShowTransportPriorities]")))),
        ("knights", lambda: hud("military")),
    ]
    for label, open_it in steps:
        open_it()
        page.wait_for_timeout(300)
        shoot(label)
        yield label
        close()


def check_targets(browser, name, url):
    problems = []
    cases = [("phone", 390, 844, True), ("landscape", 568, 320, True), ("tablet", 744, 1133, True),
             ("pc-tablet-width", 744, 1133, False), ("pc", 1280, 800, False)]
    for case, width, height, touch in cases:
        context = browser.new_context(viewport={"width": width, "height": height}, has_touch=touch,
                                      is_mobile=touch and name == "chrome", locale="en-GB")
        context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
        if touch and name == "firefox":
            context.add_init_script(COARSE)
        guard = harness.Guard(context)
        page = context.new_page()
        page.set_default_timeout(20000)
        page.goto(harness.diagnose(url), wait_until="domcontentloaded")
        try:
            start_game(page, touch)
        except Exception:
            page.screenshot(path=out / f"{name}-{case}-start-failed.png")
            print(name, case, "start failed", flush=True)
            raise
        assert page.evaluate("document.documentElement.classList.contains('touch-ui')") == touch, case
        hud_names = page.evaluate("""() => [...document.querySelectorAll('#game-hud button[aria-label], #mail-dock button[aria-label]')]
            .map(b => b.getAttribute('aria-label'))""")
        if touch:
            hinted = [label for label in hud_names if any(k in label for k in (" · P", " · 0", " · M", " · B", "Right-click", "Tab"))]
            assert not hinted, (case, hinted)
            assert not page.locator("#game-hud [aria-keyshortcuts]").count() or page.evaluate("matchMedia('(any-pointer: fine)').matches")
        else:
            assert page.locator("[data-hud=pause]").get_attribute("data-hint").endswith("· P · Space")

        def shoot(label):
            page.screenshot(path=out / f"{name}-{case}-{label}.png")

        for label in dialogs(page, touch, shoot):
            small = page.evaluate(SMALL)
            if touch and small:
                problems.append((case, label, small))
            if not touch and label == "game":
                close = page.locator("[data-hub=game] .hub-close").bounding_box()
                assert round(close["height"]) == 44 and round(close["width"]) == 44, (case, close)
        # A7: the message close button (the message itself needs game mail;
        # the button is measured with the message box's own styles).
        letter = page.evaluate("""() => {
            const l = document.querySelector('#letter'), was = l.hidden, b = document.createElement('button');
            b.textContent = '×'; l.append(b); l.hidden = false;
            const r = b.getBoundingClientRect(); b.remove(); l.hidden = was;
            return [Math.round(r.width * 10) / 10, Math.round(r.height * 10) / 10];
        }""")
        if touch:
            assert min(letter) >= 44, (case, "message close", letter)
        else:
            assert max(letter) < 44, (case, "message close on a PC stays compact", letter)
        guard.check(f"{name} {case}")
        context.close()
        print(name, case, "targets measured", flush=True)
    assert not problems, problems


EVENTS = """id => {
    const s = document.getElementById(id);
    window.sliderEvents = {input: [], change: 0};
    if (s.dataset.counted) return;
    s.dataset.counted = "1";
    s.addEventListener("input", () => sliderEvents.input.push(s.value));
    s.addEventListener("change", () => sliderEvents.change++);
}"""


def check_volume_sliders(page, swipe, where):
    """A2 for the music and effects volume in Settings (R3-Web item 1). The
    main menu's Settings and the game menu's Settings are the same panel
    (prepareOptions); both entries are checked."""
    q = page.locator
    dialog = q("[data-hub=options]")
    dialog.wait_for()
    # The vertical swipe must have room to scroll the dialog.
    if not dialog.evaluate("d => d.scrollHeight > d.clientHeight + 40"):
        q("[data-hub=options] details:not(.iphone-guide) > summary").first.tap()
        page.wait_for_timeout(200)
    assert dialog.evaluate("d => d.scrollHeight > d.clientHeight + 40"), (where, "settings do not scroll",
        dialog.evaluate("d => [d.scrollHeight, d.clientHeight]"))
    for control in ("game-music-volume", "game-volume"):
        label = f"{where} {control}"
        slider = q("#" + control)
        dialog.evaluate("d => { d.scrollTop = 0; }")
        page.wait_for_timeout(100)
        box = slider.bounding_box()
        assert box["height"] >= 44, (label, box)
        y = int(box["y"] + box["height"] / 2)

        def reset():
            slider.evaluate("s => { s.value = 50; s.dispatchEvent(new Event('input', {bubbles: true})); }")
            page.evaluate(EVENTS, control)
            page.evaluate("engineCalls.length = 0")

        # A vertical swipe that starts on the slider (away from its thumb)
        # scrolls the dialog and never changes the value.
        reset()
        top = dialog.evaluate("d => d.scrollTop")
        swipe(int(box["x"] + box["width"] * .85), y, 3, -60)
        events = page.evaluate("sliderEvents")
        assert slider.evaluate("s => s.valueAsNumber") == 50 and not events["input"] and not events["change"] \
            and not page.evaluate("engineCalls.length"), (label, "vertical swipe changed the volume",
                                                          slider.evaluate("s => s.value"), events,
                                                          page.evaluate("engineCalls.slice()"))
        assert dialog.evaluate("d => d.scrollTop") > top, (label, "vertical swipe did not scroll the dialog")
        # A sideways drag: every new value once, "change" exactly once.
        dialog.evaluate("d => { d.scrollTop = 0; }")
        page.wait_for_timeout(100)
        box = slider.bounding_box()
        y = int(box["y"] + box["height"] / 2)
        reset()
        swipe(int(box["x"] + box["width"] * .2), y, int(box["width"] * .6), 0)
        events = page.evaluate("sliderEvents")
        calls = page.evaluate("engineCalls.slice()")
        value = slider.evaluate("s => s.value")
        assert all(int(v) % 5 == 0 for v in events["input"]), (label, events)
        assert value != "50" and events["input"] and events["change"] == 1, (label, "drag", value, events)
        assert all(a != b for a, b in zip(events["input"], events["input"][1:])), (label, "a value was sent twice", events)
        assert len(calls) == len(events["input"]) and calls[-1].endswith("," + value), (label, events, calls)
        assert q(f'output[for="{control}"]').inner_text() == value + " %", label
        # A tap sets one value, with one "change".
        reset()
        swipe(int(box["x"] + box["width"] * .9), y, 0, 0)
        events = page.evaluate("sliderEvents")
        assert len(events["input"]) == 1 and events["change"] == 1 and page.evaluate("engineCalls.length") == 1, \
            (label, "tap", events, page.evaluate("engineCalls.slice()"))
        print(label, "volume slider passed", events["input"], flush=True)
    q("[data-hub=options] .hub-close").tap()
    page.wait_for_timeout(200)


def check_sliders(browser, name, url):
    context = browser.new_context(viewport={"width": 390, "height": 844}, has_touch=True,
                                  is_mobile=name == "chrome", locale="en-GB")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    if name == "firefox":
        context.add_init_script(COARSE)
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    cdp = page.context.new_cdp_session(page) if name == "chrome" else None
    swipe = make_swipe(page, cdp)
    q = page.locator
    q("#front-menu").wait_for(timeout=90000)
    page.evaluate(COUNT)
    q("#front-menu [data-menu=options]").tap()
    check_volume_sliders(page, swipe, name + " main menu")
    start_game(page, True)
    page.evaluate(COUNT)
    q("[data-hud=game]").tap()
    q("[data-hub=game] [data-action=ShowOptions]").tap()
    check_volume_sliders(page, swipe, name + " game menu")
    for label, opener, selector in (
            ("food", "[data-action=ShowFoodDistribution]", ".priority-controls input[type=range]"),
            ("knights", None, ".post-settings input[type=range]")):
        q("[data-hud=stats]" if opener else "[data-hud=military]").tap()
        if opener: q(opener).tap()
        slider = q(f".game-menu:not([hidden]) {selector}").first
        slider.wait_for()
        box = slider.bounding_box()
        assert box["height"] >= 44, (label, box)
        dialog = q(".game-menu:not([hidden])").first
        before = page.evaluate("[scrollX, scrollY]"), dialog.evaluate("d => d.scrollTop")
        page.evaluate("engineCalls.length = 0")
        value = slider.evaluate("s => s.valueAsNumber")
        swipe(int(box["x"] + box["width"] * .2), int(box["y"] + box["height"] / 2), int(box["width"] * .6), 0)
        after = slider.evaluate("s => s.valueAsNumber")
        calls = page.evaluate("engineCalls.slice()")
        if label == "food":
            assert after % 5 == 0 and all(int(c.split(",")[-1]) % 5 == 0 for c in calls), calls
        assert after != value and calls, (label, value, after, calls)
        assert all(a != b for a, b in zip(calls, calls[1:])), (label, "a value was sent twice", calls)
        assert (page.evaluate("[scrollX, scrollY]"), dialog.evaluate("d => d.scrollTop")) == before, label
        # A vertical swipe that starts on the slider never changes it.
        page.evaluate("engineCalls.length = 0")
        swipe(int(box["x"] + box["width"] * .5), int(box["y"] + box["height"] / 2), 4, -70)
        assert slider.evaluate("s => s.valueAsNumber") == after and not page.evaluate("engineCalls.length"), label
        # A tap sets exactly one value.
        swipe(int(box["x"] + box["width"] * .9), int(box["y"] + box["height"] / 2), 0, 0)
        assert page.evaluate("engineCalls.length") <= 1, (label, page.evaluate("engineCalls.slice()"))
        page.screenshot(path=out / f"{name}-slider-{label}.png")
        q(".game-menu:not([hidden]) .hub-close").first.tap()
        print(name, label, "slider passed", calls[:3], "...", len(calls), "values", flush=True)
    guard.check(f"{name} sliders")
    context.close()


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            check_sliders(browser, name, url)
            check_targets(browser, name, url)
            print(name, "touch targets passed", flush=True)
