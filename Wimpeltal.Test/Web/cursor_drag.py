"""The build cursor can be held and carried to another tile, also behind the castle.

- Finger: a short hold on the cursor picks it up, moving carries it, releasing
  leaves it there. The map stays still. A drag without the hold still pans.
- Mouse: press on the cursor and drag.
- The tile behind the castle, where a tap opens the castle, is reachable.
- The castle is see-through while the cursor is behind it, and solid again afterwards.

    py -X utf8 cursor_drag.py <url|package folder> <screenshot folder> [chrome|firefox|webkit]
"""
import io
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageStat
from playwright.sync_api import sync_playwright

import harness

target, folder = sys.argv[1:3]
out = Path(folder)
out.mkdir(parents=True, exist_ok=True)
names = harness.browsers(sys.argv[3:], supported=("chrome", "firefox", "webkit"))

# Page position -> the game's own coordinates, as point() in wimpeltal.js.
AT = """([x,y]) => { const b=document.querySelector('#game').getBoundingClientRect(), s=Math.max(b.width/960,b.height/640);
    return [Math.round((x-b.left-(b.width-960*s)/2)/s), Math.round((y-b.top-(b.height-640*s)/2)/s)]; }"""
CALL = "([n,...a]) => DotNet.invokeMethod('Wimpeltal.Web',n,...a)"
FINGERS = """([type,points])=>{
    const list=points.map(p=>({clientX:p[0],clientY:p[1],identifier:1}));
    const e=new Event(type,{bubbles:true,cancelable:true});
    Object.assign(e,{touches:type==='touchend'?[]:list,changedTouches:list});
    document.querySelector('#game').dispatchEvent(e);
}"""


def run(browser, name, url, touch):
    size = (390, 844) if touch else (1280, 800)
    context = browser.new_context(viewport=dict(width=size[0], height=size[1]), has_touch=touch,
                                  is_mobile=touch and name != "firefox", locale="en-GB")
    context.add_init_script("try { localStorage.setItem('wimpeltal.productionGuideSeen','1'); } catch {}")
    guard = harness.Guard(context)
    page = context.new_page()
    page.set_default_timeout(20000)
    q = page.locator

    def at(x, y):
        return page.evaluate(AT, [x, y])

    def key(x, y):
        return page.evaluate(CALL, ["TooltipKey", *at(x, y)])

    def cursor(x, y):
        """Tile of the cursor if it is shown at this place, else -1."""
        return page.evaluate(CALL, ["CursorDrag", *at(x, y), True])

    def middle(x, y):
        """Middle of the cursor shown near this place. Held there, it lands exactly under the finger."""
        held = [(x + dx, y + dy) for dy in range(-40, 41, 5) for dx in range(-40, 41, 5) if cursor(x + dx, y + dy) >= 0]
        assert held, "no cursor here"
        return tuple((min(p[i] for p in held) + max(p[i] for p in held)) / 2 for i in (0, 1))

    def drag(a, b, hold, before_lift=0):
        if not touch:
            page.mouse.move(*a)
            page.mouse.down()
            page.mouse.move(*b, steps=8)
            page.mouse.up()
        else:
            if hold:
                page.evaluate(FINGERS, ["touchstart", [a]])
                page.wait_for_timeout(hold)
            else:
                # In one task: on a busy machine the way back here alone can last as long as a hold.
                page.evaluate("([a, b]) => { const f = " + FINGERS + "; f(['touchstart', [a]]); f(['touchmove', [b]]); }",
                              [a, (a[0] + (b[0] - a[0]) / 4, a[1] + (b[1] - a[1]) / 4)])
            for i in range(1 if hold else 3, 9):
                page.evaluate(FINGERS, ["touchmove", [[a[0] + (b[0] - a[0]) * i / 8, a[1] + (b[1] - a[1]) * i / 8]]])
                page.wait_for_timeout(16)
            if before_lift:
                page.wait_for_timeout(before_lift)
            page.evaluate(FINGERS, ["touchend", [b]])
        page.wait_for_timeout(500)

    def tap(x, y):
        (page.touchscreen.tap if touch else page.mouse.click)(x, y)
        page.wait_for_timeout(600)

    page.goto(harness.diagnose(url), wait_until="domcontentloaded")
    q("[data-menu=missions]").click(timeout=90000)
    q("#touch-start").click()
    q("[data-hud=game]").wait_for(timeout=90000)
    page.wait_for_timeout(800)
    w, h = size
    spots = [(x, y) for y in range(140, h - 190, 12) for x in range(30, w - 30, 12)]
    spots.sort(key=lambda p: abs(p[0] - w / 2) + abs(p[1] - h / 2))
    # The founding menu may start with the site markers off.
    if q("#game-hud").get_attribute("data-castle") == "false":
        spot = next(p for p in spots if key(*p) == "BuildCastle")
        tap(*spot)
        if q("#game-hud").get_attribute("data-castle") == "false":
            q("[data-hud=build]").click()
    q("#game-hud[data-castle=true]").wait_for()
    if q("[data-hud=sites]").get_attribute("aria-pressed") != "true":
        q("[data-hud=sites]").click()
    page.wait_for_timeout(7000)  # The castle rises to its full height first.

    castle = [p for p in spots if key(*p) == "Castle"]
    assert len(castle) > 3, "castle not found"
    site = next(p for p in spots if key(*p) in ("BuildSmall", "BuildLarge") and min(abs(p[0]-c[0]) + abs(p[1]-c[1]) for c in castle) > 40)
    tap(*site)
    if q("[data-hub=construction]").is_visible():
        q("[data-hub=construction] .hub-close").click()
    start = cursor(*site)
    assert start >= 0, "the cursor is not at the tapped site"

    origin = middle(*site)

    # Carry it to the upper part of the castle picture: ground behind the castle.
    top = min(p[1] for p in castle)
    assert max(p[1] for p in castle) - top > 60, "the castle is not finished"
    behind = sorted((p for p in castle if p[1] == top + 24), key=lambda p: p[0])
    behind = behind[len(behind) // 2]
    drag(site, behind, 320)
    assert not q("#game-menus .game-menu:not([hidden])").count(), "dragging opened a menu"
    page.screenshot(path=out / f"{name}-{'touch' if touch else 'mouse'}-behind.png")
    moved = cursor(*behind)
    assert moved >= 0 and moved != start, (start, moved)
    # The map did not move: the castle is where it was, and the old spot is free.
    assert key(*castle[0]) == "Castle" and cursor(*site) == -1

    # Straight back again, to the same tile. The cursor keeps its distance to the
    # finger, so both ends are its middle: no luck with the place of the first tap.
    drag(middle(*behind), origin, 320)
    assert cursor(*site) == start

    if touch:
        # Move immediately so the cursor cannot be picked up. Rest the
        # finger at the destination past glide()'s 80 ms cutoff: otherwise
        # the map keeps coasting beyond the exact 90 px being checked.
        drag(site, (site[0], site[1] + 90), 0, before_lift=120)
        assert cursor(site[0], site[1] + 90) == start, "a quick swipe must pan, not carry the cursor"
    else:
        # A press beside the cursor carries nothing.
        away = next(p for p in spots if abs(p[0] - site[0]) + abs(p[1] - site[1]) > 150)
        drag(away, (away[0] + 40, away[1] + 40), 0)
        assert cursor(*site) == start

    # Behind the middle of the castle. Look at the front wall below the cursor.
    page.evaluate(CALL, ["HudAction", "home"])
    page.wait_for_timeout(600)
    castle = [p for p in spots if key(*p) == "Castle"]
    top, low = min(p[1] for p in castle), max(p[1] for p in castle)
    middle = sorted(p[0] for p in castle)[len(castle) // 2]
    wall = dict(x=middle - 14, y=top + (low - top) * .68, width=28, height=(low - top) * .2)
    held = sorted((p for p in spots if cursor(*p) >= 0), key=lambda p: p[0])
    assert held, "the cursor is out of the picture"
    held = held[len(held) // 2]

    def front():
        return Image.open(io.BytesIO(page.screenshot(clip=wall))).convert("RGB")

    def change(a, b):
        return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3

    # A castle just built shines golden for some seconds. Wait until that is over.
    solid = front()
    for _ in range(20):
        page.wait_for_timeout(1000)
        before, solid = solid, front()
        if change(before, solid) < .4:
            break
    hidden = (middle, top + (low - top) // 2)
    drag(held, hidden, 320)
    page.wait_for_timeout(400)
    faded = change(solid, front())
    page.screenshot(path=out / f"{name}-{'touch' if touch else 'mouse'}-veil.png")
    assert faded > 15, f"the castle still hides the cursor ({faded:.1f})"
    # Well in front of the castle: the cursor and its dots must not cover the wall.
    drag(hidden, (middle, low + 120), 320)
    # People pass in front of the wall: look a few times.
    for _ in range(8):
        page.wait_for_timeout(400)
        back = change(solid, front())
        print(f"  {back:.1f}", end="")
        if back < faded / 6:
            break
    page.screenshot(path=out / f"{name}-{'touch' if touch else 'mouse'}-solid.png")
    assert back < faded / 6, f"the castle stays see-through ({back:.1f} of {faded:.1f})"
    print(f"  front wall changed by {faded:.1f}, afterwards {back:.1f}")
    guard.check(f"{name} {'touch' if touch else 'mouse'}")
    context.close()
    print(name, "touch" if touch else "mouse", "cursor drag passed", flush=True)


with harness.package_url(target) as url, sync_playwright() as pw:
    for name in names:
        with harness.browser(pw, name) as browser:
            run(browser, name, url, True)
            run(browser, name, url, False)
