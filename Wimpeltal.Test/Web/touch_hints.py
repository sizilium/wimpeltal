"""A6: hints that only appeared on mouse hover are reachable by touch.

- Build menu: a long press on a building shows its description and its cost in
  the menu's info line and does not build; a short tap still builds (the menu
  closes). A real finger trembles: small moves must not take the text away.
- Tablet: every caption fits in both orientations, then hold one's own site.
- Military dialog: a tap on "Gold" shows the gold hint.
- Garrison dialog: a tap on a post count shows the post name and number.
- A mouse PC keeps hover hints and shows no touch notice in the build menu.

    py -X utf8 touch_hints.py <url|package folder> <screenshot folder> [chrome|firefox|webkit]

Chrome sends touch input via CDP. Firefox and WebKit use Playwright taps
and dispatch the finger events for a long press.
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

import harness
from keyboard_viewport import IPHONE
from touch_gestures import make_swipe

if len(sys.argv) < 3:
    harness.fail_usage("touch_hints.py <url|package folder> <screenshot folder> [chrome|firefox|webkit]")
target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox", "webkit"))

COARSE = """{
    const media = matchMedia.bind(window);
    window.matchMedia = query => /\\(pointer:\\s*coarse\\)/.test(query) && !/any-pointer/.test(query)
        ? {matches: true, media: query, onchange: null, addEventListener() {}, removeEventListener() {},
           addListener() {}, removeListener() {}, dispatchEvent() { return false; }} : media(query);
}"""
FIND = """([names, from])=>{
  const box = document.querySelector('#game').getBoundingClientRect();
  const views = [[Math.max(box.width/960,box.height/640), box.left+box.width/2, box.top+box.height/2,
                  Math.max(box.top,0), Math.min(box.bottom,innerHeight)],
                 [Math.max(innerWidth/960,innerHeight/640), innerWidth/2, innerHeight/2, 0, innerHeight]];
  for (const [scale,cx,cy,top,bottom] of views)
    for(let r=from;r<240;r+=8) for(let a=0;a<6.28;a+=.17){
      const x=Math.round(480+r*Math.cos(a)), y=Math.round(320+r*Math.sin(a));
      const px = Math.round(cx+(x-480)*scale), py = Math.round(cy+(y-320)*scale);
      if(px<25||px>innerWidth-25||py<top+85||py>bottom-130)continue;
      const at=(dx,dy)=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x+dx,y+dy);
      const key = at(0,0);
      if(names.includes(key)&&[at(-3,0),at(3,0),at(0,-3),at(0,3)].every(v=>v===key))return [px,py];
    }
}"""
# Firefox: the pointer and click events a finger produces.
FINGER = """([x, y, hold]) => new Promise(resolve => {
    const el = document.elementFromPoint(x, y);
    const init = {bubbles: true, cancelable: true, composed: true, clientX: x, clientY: y, pointerType: 'touch', isPrimary: true, pointerId: 7};
    el.dispatchEvent(new PointerEvent('pointerdown', init));
    let n = 0;
    const tremble = hold < 480 ? 0 : setInterval(() => el.dispatchEvent(new PointerEvent('pointermove',
        {...init, clientX: x + (++n % 3) - 1, clientY: y + n % 2})), 40);
    setTimeout(() => {
        clearInterval(tremble);
        el.dispatchEvent(new PointerEvent('pointerup', init));
        el.dispatchEvent(new MouseEvent('click', {bubbles: true, cancelable: true, clientX: x, clientY: y}));
        resolve();
    }, hold);
})"""


# Chrome swallows small finger moves, Safari on iPhone and iPad reports them.
TREMBLE = """([x, y]) => { for (let n = 0; n < 3; n++) document.elementFromPoint(x, y).dispatchEvent(new PointerEvent('pointermove',
    {bubbles: true, clientX: x + n, clientY: y + 1, pointerType: 'touch', isPrimary: true, pointerId: 7})); }"""


def run(browser, name, url, touch, tablet=False):
    size = (1024,768) if tablet else (390,844) if touch else (1280,800)
    context = browser.new_context(viewport=dict(width=size[0],height=size[1]),
                                  user_agent=IPHONE.replace("iPhone","iPad") if tablet else None,
                                  has_touch=touch, is_mobile=touch and name != "firefox", locale="en-GB")
    if tablet:
        context.add_init_script("Object.defineProperty(navigator,'standalone',{value:true})")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    if touch and name == "firefox":
        context.add_init_script(COARSE)
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator
    cdp = context.new_cdp_session(page) if touch and name == "chrome" else None

    def press(x, y, hold):
        if cdp:
            point = [{"x": x, "y": y, "id": 1}]
            cdp.send("Input.dispatchTouchEvent", {"type": "touchStart", "touchPoints": point})
            page.wait_for_timeout(hold)
            if hold >= 480:
                page.evaluate(TREMBLE, [x, y])
                page.wait_for_timeout(120)
            cdp.send("Input.dispatchTouchEvent", {"type": "touchEnd", "touchPoints": []})
        elif touch and hold < 480:
            page.touchscreen.tap(x, y)
        elif touch:
            page.evaluate(FINGER, [x, y, hold])
        else:
            page.mouse.click(x, y)
        page.wait_for_timeout(150)

    def tap(locator):
        box = locator.bounding_box()
        press(int(box["x"] + box["width"] / 2), int(box["y"] + box["height"] / 2), 60)

    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    tap(q("[data-menu=missions]"))
    tap(q("#touch-start"))
    q("[data-hud=game]").wait_for()
    castle = page.evaluate(FIND, [["BuildCastle"], 0])
    assert castle
    press(*castle, 60)
    page.wait_for_timeout(600)
    if q("#game-hud").get_attribute("data-castle") == "false":
        tap(q("[data-hud=build]"))
    q("#game-hud[data-castle=true]").wait_for()
    if q("[data-hud=sites]").get_attribute("aria-pressed") != "true":
        tap(q("[data-hud=sites]"))
        q("[data-hud=sites][aria-pressed=true]").wait_for()
    page.wait_for_timeout(500)
    panel = q("[data-hub=construction]")
    site = page.evaluate(FIND, [["BuildLarge"] if tablet else ["BuildSmall","BuildLarge"], 16])
    assert site, "no building site"
    press(*site, 60)
    page.wait_for_timeout(600)
    if not panel.is_visible():
        tap(q("[data-hud=build]"))
    panel.wait_for()
    if tablet:
        for width, height in [(1024,768), (820,1180), (1180,820), (1024,768)]:
            page.set_viewport_size(dict(width=width,height=height))
            for index in (0,1,2):
                panel.locator(".build-tabs button").nth(index).tap()
                grid = panel.locator(".build-grid")
                overflow = grid.evaluate("g=>[g.scrollWidth-g.clientWidth,g.scrollHeight-g.clientHeight]")
                if width == 1024 and index == 0:
                    page.screenshot(path=out / f"{name}-tablet-grid.png")
                assert max(overflow) <= 1, (width, height, index, overflow)
                assert grid.locator("button > span").evaluate_all("""labels => labels.every(label => {
                    const card = label.parentElement.getBoundingClientRect(), r = label.getBoundingClientRect();
                    return r.bottom <= card.bottom && r.top >= card.top && label.scrollWidth <= card.width;
                })"""), (width, height, index)
        panel.locator(".build-tabs button").first.tap()
    info = panel.locator(".build-info")
    note = panel.locator(".build-touch-note")
    assert note.count() == (1 if touch else 0)
    if touch:
        assert "Press and hold" in note.inner_text()
    building = panel.locator("[data-build=Lumberjack][data-action]")
    box = building.bounding_box()
    if touch:
        press(int(box["x"] + box["width"] / 2), int(box["y"] + box["height"] / 2), 750)
        assert panel.is_visible(), "a long press must not build"
        assert "Fells nearby trees" in info.inner_text(), info.inner_text()
        assert info.locator(".build-cost").get_attribute("aria-label") == "2 Planks"
        assert info.evaluate("i => i.scrollHeight - i.clientHeight") <= 1, "description or cost is cut off"
        page.screenshot(path=out / f"{name}-{'tablet' if tablet else 'build'}-hold.png")
        # It stays for reading and comparing until the next touch.
        page.wait_for_timeout(4300)
        assert "Fells nearby trees" in info.inner_text()
        if tablet:
            panel.locator(".build-tabs button").nth(1).tap()
            assert "Fells nearby trees" not in info.inner_text()
            stock = panel.locator("[data-build=Stock]").bounding_box()
            press(int(stock["x"] + stock["width"] / 2), int(stock["y"] + stock["height"] / 2), 750)
            assert info.locator(".build-cost").get_attribute("aria-label") == "4 Planks \u00b7 3 Stone"
            page.screenshot(path=out / f"{name}-tablet-stock.png")
            panel.locator(".build-tabs button").first.tap()
        else:
            for width, height in [(844,390), (568,320), (320,568), (390,844)]:
                page.set_viewport_size(dict(width=width,height=height))
                page.wait_for_timeout(300)
                building.scroll_into_view_if_needed()
                box = building.bounding_box()
                press(int(box["x"] + box["width"] / 2), int(box["y"] + box["height"] / 2), 750)
                page.screenshot(path=out / f"{name}-hold-{width}.png")
                assert info.locator(".build-cost").is_visible(), (width, height)
                assert info.evaluate("i => i.scrollHeight - i.clientHeight") <= 1, (width, height)
                assert building.bounding_box() == box, (width, height, "the buildings moved under the finger")
        box = building.bounding_box()
    else:
        page.mouse.move(box["x"] + 10, box["y"] + 10)
        page.wait_for_timeout(700)
        assert "Fells nearby trees" in info.inner_text(), info.inner_text()
        assert info.locator(".build-cost").get_attribute("aria-label") == "2 Planks"
        page.screenshot(path=out / f"{name}-hover.png")
    # A plain tap (or click) still builds and closes the menu.
    press(int(box["x"] + box["width"] / 2), int(box["y"] + box["height"] / 2), 60)
    panel.wait_for(state="hidden")
    if tablet:
        page.wait_for_timeout(500)
        make_swipe(page, cdp)(*site, 0, 0, hold=620)
        q(".workplace:visible").wait_for(timeout=5000)
        page.screenshot(path=out / f"{name}-tablet-site.png")
        guard.check(f"{name} tablet")
        context.close()
        print(name, "tablet plots, descriptions and construction sites passed", flush=True)
        return

    hint = q("#game-hint")
    tap(q("[data-hud=military]"))
    tap(q(".knights:visible [data-page=troops]"))
    gold = q(".knights:visible .army-gold:not(.army-beer)")
    gold.wait_for()
    tap(gold)
    if touch:
        hint.wait_for()
        assert hint.inner_text() == gold.get_attribute("data-tip")
        page.screenshot(path=out / f"{name}-gold-tap.png")
    tap(q(".knights:visible [data-page=guard]"))
    post = q(".post-heading [data-tip]").first
    post.scroll_into_view_if_needed()
    tap(post)
    if touch:
        page.wait_for_function("t => document.querySelector('#game-hint').textContent === t", arg=post.get_attribute("data-tip"))
        page.screenshot(path=out / f"{name}-post-tap.png")
    guard.check(f"{name} {'touch' if touch else 'mouse'}")
    context.close()
    print(name, "touch" if touch else "mouse", "hints passed", flush=True)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            run(browser, name, url, True, tablet=True)
            run(browser, name, url, True)
            run(browser, name, url, False)
