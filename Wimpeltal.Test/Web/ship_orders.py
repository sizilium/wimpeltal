"""The dock of a ship from the quay to the new coast: the buttons keep their places, a long
press names them, letters have a text and give the dock back, founding, landing with one tap,
a taken quay, a voyage that waits, and a ship sunk by a Tribock.

    py -X utf8 ship_orders.py <package> <folder with the scenes of SeaScenes.cs> <screenshots> [chrome] [scene ...]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness

FIXED = ["move", "load", "auto"]
DOCKED, SINKING = "4", "6"


class Scene:
    def __init__(self, browser, url, folder, name, at, out):
        self.name, self.out = name, out
        self.page = page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, is_mobile=True, locale="de-CH")
        self.guard = harness.Guard(page)
        page.route("**/__fixture", lambda route: route.fulfill(body=(folder / f"{name}.save").read_bytes()))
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
        self.dock = page.locator(".ship-orders")
        self.at = at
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

    def call(self, what, *args):
        return self.page.evaluate("([what, args]) => DotNet.invokeMethod('Wimpeltal.Web', what, ...args)", [what, list(args)])

    def wait(self, ms=500): self.page.wait_for_timeout(ms)
    def sent(self): return self.page.evaluate("sent.splice(0)")
    def phase(self, ship): return self.call("ShipInfo", ship).split(";")[0].split(",")[1]
    def speed(self, which): self.page.locator(f"[data-hud={which}]").first.tap()
    def button(self, order): return self.dock.locator(f"[data-order={order}]")
    def shot(self, what): self.page.screenshot(path=self.out / f"{self.name}-{what}.png")

    def press(self, order):
        self.button(order).tap()
        self.wait()

    def select(self):
        self.call("ShowCameraView", self.at, 9, 9)
        self.wait(1000)
        for dy in (-20, -45, 0, 20, -70):
            self.page.touchscreen.tap(195, 422 + dy)
            self.wait(400)
            if self.dock.is_visible(): return
        raise AssertionError(f"{self.name}: no dock after tapping the ship")

    def places(self):
        return [round(self.button(o).bounding_box()["x"]) for o in FIXED]

    def status(self): return self.dock.locator(".ship-hurt").inner_text()

    def until(self, done, what, seconds=90):
        for _ in range(seconds * 2):
            if done(): return
            self.wait()
        self.shot("failed")
        raise AssertionError(f"{self.name}: {what} did not happen")

    def letters(self):
        """Read the whole post: no letter is empty, and the dock is back after each."""
        texts = []
        post = self.page.locator("[data-hud=messages]")
        while post.is_visible() and len(texts) < 9:
            post.tap()
            self.wait(700)
            letter = self.page.locator("#letter")
            assert letter.is_visible(), f"{self.name}: the post opens no letter"
            texts.append(letter.inner_text().replace("×", "").strip())
            letter.locator("button").last.tap()
            self.wait()
        assert all(texts), f"{self.name}: an empty letter: {texts}"
        return texts

    def close(self):
        self.guard.check()
        self.page.close()


def equip_and_found(scene):
    scene.select()
    before = scene.places()
    # A long press names the button and orders nothing.
    fingers = scene.page.context.new_cdp_session(scene.page)
    scene.press("load")
    box = scene.button("equip").bounding_box()
    at = [dict(x=box["x"] + box["width"] / 2, y=box["y"] + box["height"] / 2)]
    fingers.send("Input.dispatchTouchEvent", dict(type="touchStart", touchPoints=at))
    scene.wait(900)
    scene.shot("long-press")
    fingers.send("Input.dispatchTouchEvent", dict(type="touchEnd", touchPoints=[]))
    scene.wait()
    assert not scene.sent(), "a long press has sent an order"
    scene.press("equip")
    assert [o[0] for o in scene.sent()] == [11]
    # Back at the hold, where the missing goods stand.
    assert "Es fehlt noch" in scene.status(), scene.status()
    # Settlers get berths beside the hold, so only the crane may make room for them.
    assert scene.places()[::2] == before[::2], (before, scene.places())
    scene.speed("fast")
    scene.until(lambda: scene.button("found").count(), "the ship was not equipped")
    scene.wait(1500)
    scene.speed("play")
    before = scene.places()
    texts = scene.letters()
    assert any("Alles an Bord" in t for t in texts), texts
    assert scene.dock.is_visible() and scene.places() == before, "the dock is not back after the post"
    scene.press("found")
    assert scene.button("confirm").is_disabled()
    places = [round(scene.button(o).bounding_box()["x"]) for o in ("next", "confirm")]
    for _ in range(2):
        scene.press("next")
        assert [round(scene.button(o).bounding_box()["x"]) for o in ("next", "confirm")] == places, "the buttons moved"
    assert not scene.sent() and scene.button("confirm").is_enabled()
    scene.shot("found")
    scene.press("confirm")
    orders = scene.sent()
    assert len(orders) == 1 and orders[0][0] == 10 and orders[0][4], orders


def taken(scene):
    scene.select()
    assert "Kai besetzt" in scene.status(), scene.status()
    scene.shot("taken")


def waits(scene):
    scene.select()
    assert "Wartet auf" in scene.status(), scene.status()
    assert scene.button("auto").get_attribute("aria-pressed") == "true"
    scene.shot("waits")


def land(scene):
    scene.select()
    scene.press("land")
    assert scene.button("confirm").count() == 0
    scene.press("nextRaid")
    orders = scene.sent()
    assert len(orders) == 1 and orders[0][0] == 13 and orders[0][4], orders
    ship = orders[0][1]
    # The landing party is ashore, and in the end nobody is left behind.
    info = lambda: scene.call("ShipInfo", ship)
    scene.speed("fast")
    scene.until(lambda: scene.button("recall").count(), "nobody went ashore")
    scene.shot("ashore")
    # Where the order to attack was, a ring tells how far the attack is.
    assert scene.button("land").get_attribute("data-stage") in ("2", "3"), scene.status()
    assert scene.dock.locator(".raid-ring .now").count() == 1
    # On the way back the ring shows its last arc, then it goes.
    scene.until(lambda: not scene.button("recall").count() and not scene.dock.locator(".raid-ring").count(), "the party did not come back", 150)
    scene.speed("play")
    assert info(), "the ship is gone"
    assert scene.dock.locator(".raid-ring").count() == 0, "the ring stays after the attack"
    scene.shot("back")


def sunk(scene):
    scene.call("ShowCameraView", scene.at, 9, 9)
    scene.wait(1000)
    scene.shot("before")
    texts = []
    while not any("Schiff" in t for t in texts) and len(texts) < 9:
        scene.speed("fast")
        scene.until(lambda: scene.page.locator("[data-hud=messages]").is_visible(), f"no letter about the ship after {texts}", 120)
        scene.speed("play")
        texts += scene.letters()
    assert any("Schiff" in t for t in texts), texts
    scene.shot("sunk")


if __name__ == "__main__":
    package, folder, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    spots = dict(line.split(":") for line in (folder / "scenes.txt").read_text().split())
    with harness.package_url(package) as url, sync_playwright() as p:
        scenes = dict(P1equip=equip_and_found, P2taken=taken, P3waits=waits, S0harbour=land, S5hurt=sunk)
        only = [s for s in sys.argv[4:] if s in scenes]
        for name in [n for n in sys.argv[4:] if n not in scenes] or ["chrome"]:
            with harness.browser(p, name) as browser:
                for save, check in scenes.items():
                    if only and save not in only: continue
                    scene = Scene(browser, url, folder, save, int(spots[save]), out)
                    check(scene)
                    scene.close()
                    print(name, save, "ok", flush=True)
