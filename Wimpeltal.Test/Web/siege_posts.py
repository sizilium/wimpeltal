"""Film the escorts of a trebuchet in the running game.

The saves come from TribockEscortsWalkEveryStepToAndFromTheirPosts
(WIMPELTAL_ESCORT_SAVES): Join, Drive, Raise, Sortie and Leave.
"""
import argparse
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

parser = argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("saves", type=Path)
parser.add_argument("out", type=Path)
parser.add_argument("--only", nargs="*", default=["Join", "Drive", "Raise", "Sortie", "Leave"])
parser.add_argument("--quality", default="high")
parser.add_argument("--pictures", type=int, default=48)
parser.add_argument("--every", type=int, default=500, help="milliseconds")
parser.add_argument("--start", type=int, default=0, help="milliseconds")
parser.add_argument("--browser", default="chrome")
args = parser.parse_args()
args.out.mkdir(parents=True, exist_ok=True)

with harness.package_url(args.web) as url, sync_playwright() as pw, harness.browser(pw, args.browser) as browser:
    for name in args.only:
        context = browser.new_context(viewport={"width": 1336, "height": 794}, locale="de-CH")
        guard = harness.Guard(context)
        page = context.new_page()
        page.route("**/__posts", lambda route: route.fulfill(body=(args.saves / f"{name}.save").read_bytes()))
        page.goto(url + "game-config.json")
        page.evaluate("""async quality => {
            localStorage.setItem("wimpeltal.graphics",quality);
            localStorage.setItem("wimpeltal.productionGuideSeen","1");
            localStorage.setItem("wimpeltal.advisor","off");
            const save = new Uint8Array(await (await fetch("__posts")).arrayBuffer());
            const {withSaves} = await import("./storage.js");
            await withSaves("readwrite",store=>store.put(save,"Posts.save"));
        }""", args.quality)
        page.goto(url + "?lang=de", wait_until="domcontentloaded")
        try:
            page.locator("#front-menu [data-menu=load]").click(timeout=48000)
            page.locator('[data-slot="Posts"]').click(timeout=60000)
            page.locator("#game-hud").wait_for(timeout=25000)
            page.keyboard.press("Home")
            page.wait_for_timeout(360)
            page.screenshot(path=args.out / f"{name}-Karte.png")
            page.mouse.move(810, 400)
            for _ in range(7):
                page.mouse.wheel(0, -110)
                page.wait_for_timeout(130)
            page.mouse.move(1070, 420)
            page.mouse.down(button="right")
            # The drive takes the wagon three tiles down the map.
            page.mouse.move(630, 400, steps=12) if name in ("Join", "Drive") else page.mouse.move(500, 230, steps=12)
            page.mouse.up(button="right")
            page.wait_for_timeout(300)
            page.wait_for_timeout(args.start)
            begin = page.evaluate("performance.now()")
            for i in range(args.pictures):
                page.screenshot(path=args.out / f"{name}-{i:03}.png", clip={"x": 125, "y": 65, "width": 1080, "height": 640})
                wait = begin + (i + 1) * args.every - page.evaluate("performance.now()")
                if wait > 0:
                    page.wait_for_timeout(wait)
            guard.check(name)
        except Exception:
            page.screenshot(path=args.out / "Fehler.png")
            print(guard.problems())
            raise
        finally:
            context.close()
print("OK", args.out)
