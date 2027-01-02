"""Send a ship off with one tap: no confirmation, the next tap is the next goal, and
swiping or zooming the map is never an order. Once by touch, once with the mouse.

    py -X utf8 ship_move.py <package> <format-13 save> <screenshots> [chrome]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness

SHIP, QUAY = 1, 12069  # in format-13.save


def check(browser, url, name, save, out, touch):
    size = dict(width=390, height=844) if touch else dict(width=1280, height=800)
    page = browser.new_page(viewport=size, has_touch=touch, is_mobile=touch, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__fixture", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        for (const [k,v] of [["graphics","medium"],["productionGuideSeen","1"],["jost.welcome","1"]]) localStorage.setItem("wimpeltal." + k, v);
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save, "Fixture.save"));
    }""")
    page.goto(url + "?lang=de")
    page.locator("#front-menu [data-menu=load]").click(timeout=90000)
    page.locator('[data-slot="Fixture"]').click(timeout=90000)
    page.locator("#game-hud").wait_for(timeout=90000)
    call = lambda what, *args: page.evaluate("([what, args]) => DotNet.invokeMethod('Wimpeltal.Web', what, ...args)", [what, list(args)])
    state = lambda: call("ShipInfo", SHIP).split(";")[0].split(",")
    assert call("SeaAction", 4, SHIP, 0, 0) and call("SeaAction", 9, SHIP, int(state()[5]), 0)
    page.locator("[data-hud=fast]").first.click()
    for _ in range(200):
        if state()[1] == "4":
            break
        page.wait_for_timeout(300)
    page.locator("[data-hud=play]").first.click()
    call("ShowCameraView", QUAY, 14, 18)
    page.wait_for_timeout(1000)
    # Every order of the page, as it is sent.
    page.evaluate("""() => {
        const invoke = DotNet.invokeMethod;
        window.sent = [];
        DotNet.invokeMethod = function(assembly, what, ...args) {
            const result = invoke.call(this, assembly, what, ...args);
            if (what === "SeaAction") sent.push([...args, result]);
            return result;
        };
    }""")
    sent = lambda: page.evaluate("sent.splice(0)")
    box = page.locator("canvas").first.bounding_box()
    middle = box["x"] + box["width"] / 2, box["y"] + box["height"] / 2
    tap = (lambda x, y: page.touchscreen.tap(x, y)) if touch else page.mouse.click
    press = lambda order: dock.locator(f"[data-order={order}]").tap() if touch else dock.locator(f"[data-order={order}]").click()
    dock = page.locator(".ship-orders")
    tap(*middle)
    dock.wait_for(timeout=10000)
    press("move")
    assert dock.locator("[data-order=confirm]").count() == 0 and not sent()
    fingers = page.context.new_cdp_session(page) if touch else None

    def fling(*ways):
        """One way of a finger each: from, to."""
        at = lambda i: [dict(x=a[0] + (b[0] - a[0]) * i / 8, y=a[1] + (b[1] - a[1]) * i / 8, id=n) for n, (a, b) in enumerate(ways)]
        fingers.send("Input.dispatchTouchEvent", dict(type="touchStart", touchPoints=at(0)))
        for i in range(1, 9):
            fingers.send("Input.dispatchTouchEvent", dict(type="touchMove", touchPoints=at(i)))
            page.wait_for_timeout(16)
        fingers.send("Input.dispatchTouchEvent", dict(type="touchEnd", touchPoints=[]))
        page.wait_for_timeout(700)

    x, y = middle
    if touch:
        fling(((x, y), (x - 60, y + 50)))
        fling(((x - 40, y), (x - 90, y - 40)), ((x + 40, y), (x + 90, y + 40)))
        fling(((x - 90, y - 40), (x - 40, y)), ((x + 90, y + 40), (x + 40, y)))
    else:
        page.mouse.move(x, y)
        page.mouse.down(button="right")
        page.mouse.move(x - 60, y + 50, steps=6)
        page.mouse.up(button="right")
        page.mouse.wheel(0, -200)
        page.wait_for_timeout(400)
        page.mouse.wheel(0, 200)
        page.mouse.move(x + 60, y - 60, steps=5)
    assert not sent(), "moving the map has sent the ship off"
    call("ShowCameraView", QUAY, 14, 18)
    page.wait_for_timeout(800)
    # Open water lies up and to the right of this quay.
    goals = []
    for dx, dy in ((70, -90), (110, -140)) if touch else ((160, -150), (330, -200)):
        # A tap decides and leads back to the buttons of the ship.
        if goals:
            press("move")
        tap(x + dx, y + dy)
        page.wait_for_timeout(500)
        orders = sent()
        assert len(orders) == 1 and orders[0][0] == 1 and orders[0][4], orders
        goals.append(orders[0][2])
    assert goals[0] != goals[1], "the second tap is a new goal"
    press("move")
    assert dock.locator("[data-order=back]").count() == 0
    # Far inland no water carries the ship: a word, and the buttons of the ship are back.
    tap(*(x - 150, y + 105) if touch else (x - 420, y))
    dock.locator(".siege-note").wait_for(timeout=3000)
    assert not sent() and dock.locator("[data-order=move]").count() == 1
    page.wait_for_timeout(600)
    assert state()[1] == "3" and dock.is_visible(), state()
    page.screenshot(path=out / f"{name}-{'touch' if touch else 'mouse'}-under-way.png")
    # The button of the harbours goes on from one to the next.
    press("move")
    harbours = []
    for _ in range(2):
        press("nextHarbour")
        page.wait_for_timeout(400)
        orders = sent()
        assert len(orders) == 1 and orders[0][0] == 9 and orders[0][4], orders
        harbours.append(orders[0][2])
    assert len(set(harbours)) == 2, harbours
    dock.locator(".ship-name").click()
    assert dock.locator("[data-order=move]").count() == 1
    # The automatic voyage begins at once, too.
    press("auto")
    page.wait_for_timeout(400)
    if dock.locator("[data-order=nextHarbour]").count():
        press("nextHarbour")
    page.wait_for_timeout(400)
    orders = sent()
    assert orders and all(o[0] == 3 and o[4] for o in orders), orders
    guard.check()
    page.close()


if __name__ == "__main__":
    package, save, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(package) as url, sync_playwright() as p:
        for name in sys.argv[4:] or ["chrome"]:
            with harness.browser(p, name) as browser:
                for touch in (True, False):
                    check(browser, url, name, save, out, touch)
                    print(name, "touch" if touch else "mouse", "ok")
