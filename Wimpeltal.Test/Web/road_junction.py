"""Mission 1. One ordinary click or tap must finish at an existing road.

The castle site and the castle flag are read from the game state (TooltipKey
scan), and every later point is an offset from that flag, so a changed camera
or start position moves the whole scenario with it. The offsets themselves
stay fixed on purpose: they encode the geometry under test (a touch landing
18 map units beyond the east tile edge, a far tap that cancels, a hut whose
road ends on the middle of the first road). Waits are for game state or
rendered frames, not for fixed times, except the short fast-forward that lets
the castle's founding phase finish.

    py -X utf8 road_junction.py <url|package folder> <screenshot folder> <chrome|firefox|webkit>
"""
from pathlib import Path
from io import BytesIO
from PIL import Image, ImageChops
import sys
from playwright.sync_api import sync_playwright
import harness

if len(sys.argv) != 4:
    harness.fail_usage("road_junction.py <url|package folder> <screenshot folder> <chrome|firefox|webkit>")
out = Path(sys.argv[2])
out.mkdir(parents=True, exist_ok=True)
[name] = harness.browsers(sys.argv[3:], supported=("chrome", "firefox", "webkit"))
# Firefox and WebKit run the phone half with touch; Chrome stays on the mouse path.
touch_browser = name != "chrome"

SCAN = """([names, x0, y0, limit]) => {
    for (let r = 0; r <= limit; r += 2)
        for (let a = 0; a < 6.283; a += r ? Math.min(.5, 2 / r) : 7) {
            const x = Math.round(x0 + r * Math.cos(a)), y = Math.round(y0 + r * Math.sin(a));
            const at = (dx, dy) => DotNet.invokeMethod('Wimpeltal.Web', 'TooltipKey', x + dx, y + dy);
            if (names.includes(at(0, 0)) && [at(-2, 0), at(2, 0), at(0, -2), at(0, 2)].every(k => names.includes(k)))
                return [x, y];
        }
    return null;
}"""
FRAMES = "n => new Promise(done => { const step = k => k ? requestAnimationFrame(() => step(k - 1)) : done(); step(n); })"


def run(browser, url):
    page = browser.new_page(viewport={'width': 960, 'height': 760}, has_touch=True)
    watch = harness.Guard(page)
    q = page.locator
    page.set_default_timeout(12000)
    page.goto(harness.diagnose(url))
    q('#front-menu [data-menu=missions]').click(timeout=60000)
    q('#touch-start').click()
    q('#production-guide footer > button').click(timeout=90000)
    q('#game-hud').wait_for(state='visible')
    build = q('[data-hud=build]')

    def action():
        return build.get_attribute('data-action-code')

    def key(x, y):
        return page.evaluate("([x,y])=>DotNet.invokeMethod('Wimpeltal.Web','TooltipKey',x,y)", [x, y])

    def settle(frames=4):
        # Input is handled in the next game frame; wait for frames, not for a fixed time.
        page.evaluate(FRAMES, frames)

    def point(x, y, button='left'):
        box = q('#game').bounding_box()
        fit = max if q('#game').evaluate("c => getComputedStyle(c).objectFit === 'cover'") else min
        scale = fit(box['width'] / 960, box['height'] / 640)
        pos = (box['x'] + box['width'] / 2 + (x - 480) * scale, box['y'] + box['height'] / 2 + (y - 320) * scale)
        if button == 'touch':
            page.touchscreen.tap(*pos)
        else:
            page.mouse.click(*pos, button=button)
        settle()
        print(x, y, key(x, y), action(), flush=True)

    castle = page.evaluate(SCAN, [["BuildCastle"], 480, 290, 120])
    assert castle, "no castle site near the centre of Mission 1"
    point(*castle)
    if q('#game-hud').get_attribute('data-castle') == 'false':
        build.click()
    q('#game-hud[data-castle=true]').wait_for()
    flag = page.evaluate(SCAN, [["Flag"], castle[0] + 34, castle[1] + 18, 40])
    assert flag, "castle flag not found"
    # The scan meets the edge of a flag first. All steps below count from its middle.
    def middle(spot):
        return page.evaluate("""([x, y]) => {
        const hit = (a, b) => DotNet.invokeMethod('Wimpeltal.Web', 'TooltipKey', a, b) === 'Flag';
        let l = x, r = x, t = y, b = y;
        while (hit(l - 1, y)) l--;
        while (hit(r + 1, y)) r++;
        x = Math.round((l + r) / 2);
        while (hit(x, t - 1)) t--;
        while (hit(x, b + 1)) b++;
        return [x, Math.round((t + b) / 2)];
    }""", spot)

    fx, fy = middle(flag)
    print("castle", castle, "flag", flag, flush=True)

    def at(dx, dy):
        return fx + dx, fy + dy

    # Let the founding phase finish so that the flag accepts roads.
    q('[data-hud=fast]').click()
    page.wait_for_timeout(3400)
    q('[data-hud=play]').click()
    point(fx, fy)
    build.click()
    q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for()
    # Land beyond the normal tile boundary, 18 units outside the east check.
    # A successful single step moves the endpoint and does not build a flag.
    point(*at(50, -2), 'touch')
    assert action() == 'BuildRoadStarred'
    point(*at(-144, 127))
    assert action() not in ('BuildRoadStarred', 'BuildRoad')
    assert key(*at(32, 0)) != 'Flag' and q('#game-menus').is_hidden()
    point(fx, fy)
    build.click()
    q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for()
    point(*at(128, 0), 'right')
    point(*at(27, 56))
    if not q('[data-hub=construction]').is_visible():
        build.click()
    q('.build-tabs button').last.click()
    q('[data-build=Hut]').click()
    q('#game-menus').wait_for(state='hidden')
    settle()
    # A new site selects its flag. Check actual pixels after selecting another
    # tile and coming back, not just the command offered by the toolbar.
    q('[data-hud=pause]').click()
    settle()
    assert action() == 'BuildRoad'
    # How far below the castle the flag of the hut lies depends on the slope.
    hut = page.evaluate(SCAN, [["Flag"], fx + 40, fy + 75, 34])
    assert hut, "flag of the hut not found"
    sx, sy = middle(hut)
    assert sy > fy + 30, (sx, sy)
    box = q('#game').bounding_box()
    scale = min(box['width']/960, box['height']/640)
    def flag_clip(x, y):
        return dict(x=box['x']+box['width']/2+(x-480)*scale-26,
                    y=box['y']+box['height']/2+(y-320)*scale-18, width=52, height=36)
    clip = flag_clip(sx, sy)
    def flag_pixels():
        return Image.open(BytesIO(page.screenshot(clip=clip))).convert('RGB')
    def changes(a, b):
        r, g, b = ImageChops.difference(a, b).split()
        return sum(ImageChops.lighter(r, ImageChops.lighter(g, b)).histogram()[41:])
    first = flag_pixels()
    point(fx, fy)
    away = flag_pixels()
    point(sx, sy, 'touch' if touch_browser else 'left')
    assert action() == 'BuildRoad'
    again = flag_pixels()
    assert changes(away, again) > 35 and changes(first, again) < changes(away, again), 'Flag selection ring missing'
    q('[data-hud=play]').click()
    settle()
    page.screenshot(path=out / f'{name}-trunk.png')
    if touch_browser:
        page.set_viewport_size({'width': 390, 'height': 844})
        page.wait_for_function("innerWidth === 390")
        settle()
        # A message with a location in the cropped part must still recenter.
        assert page.evaluate("""async () => {
            const {isMapPointVisible} = await import('./wimpeltal.js');
            return isMapPointVisible(480,320) && !isMapPointVisible(10,320)
                && !isMapPointVisible(480,620);
        }""")
        point(sx, sy, 'touch')
        build.tap()
    else:
        point(sx, sy)
        build.click()
    assert key(*at(62, 2)) != 'Flag'
    q('[data-hud=build][data-action-code=BuildRoadStarred]').wait_for()
    settle()
    point(*at(62, 2), 'touch' if touch_browser else 'left')
    page.screenshot(path=out / f'{name}-junction.png')
    assert key(*at(62, 2)) == 'Flag' and action() == 'BuildRoad'
    if not touch_browser:
        # With site hints enabled the old renderer clipped the selection
        # across the full width of the map, even beside the floating toolbar.
        q('[data-hud=pause]').click()
        point(sx, sy)
        sites = q('[data-hud=sites]')
        if sites.get_attribute('aria-pressed') != 'true':
            sites.click()
        page.mouse.move(380, 310)
        page.mouse.down(button='right')
        # The map follows 1.6 times as fast. This brings the flag of the hut beside the toolbar,
        # on its left: to the right the camera stops at the western sea of the island.
        page.mouse.move(380 + (50 - sx) / 1.604, 310 + (617 - sy) / 1.604, steps=6)
        page.mouse.up(button='right')
        settle()
        assert action() == 'BuildRoad'
        edge = page.evaluate(SCAN, [['Flag'], 50, 617, 19])
        assert edge and edge[1] > 600, 'Flag not beside toolbar'
        clip = flag_clip(*edge)
        selected = flag_pixels()
        page.screenshot(path=out / f'{name}-flag-edge.png')
        point(fx, fy)
        assert changes(selected, flag_pixels()) > 35, 'Selection clipped beside toolbar'
    watch.check(name)
    print(name, "road junction passed", flush=True)


with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
    with harness.browser(pw, name) as browser:
        run(browser, url)
