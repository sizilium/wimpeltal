"""The automatic watch of the wagon. Use Ready.save from WIMPELTAL_TRIBOCK_LESSON.
The button, the slider that ends it, and the bar in every size and the longest languages.
"""
import argparse
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

parser = argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("save", type=Path)
parser.add_argument("output", type=Path)
parser.add_argument("--browser", default="chrome")
args = parser.parse_args()
out = args.output
out.mkdir(parents=True, exist_ok=True)
SIZES = [(360, 640), (390, 844), (844, 390), (768, 1024), (1180, 820), (1336, 794), (320, 568), (568, 320)]
NAMES = dict(de="Automatisch bewachen", pl="Automatyczna straż", ar="حراسة تلقائية")

with harness.package_url(args.web) as url, sync_playwright() as pw, harness.browser(pw, args.browser) as browser:
    for lang, name in NAMES.items():
        context = browser.new_context(has_touch=True, viewport={"width": 1336, "height": 794}, locale="de-CH")
        guard = harness.Guard(context)
        page = context.new_page()
        page.route("**/__fixture", lambda route: route.fulfill(body=args.save.read_bytes()))
        page.goto(url + "game-config.json")
        page.evaluate("""async () => {
            localStorage.setItem("wimpeltal.graphics","high");
            localStorage.setItem("wimpeltal.productionGuideSeen","1");
            localStorage.setItem("wimpeltal.advisor","off");
            const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
            const {withSaves} = await import("./storage.js");
            await withSaves("readwrite", store => store.put(save, "Wache.save"));
        }""")
        page.goto(url + "?lang=" + lang, wait_until="domcontentloaded")
        try:
            page.locator("#front-menu [data-menu=load]").click(timeout=60000)
            page.locator('[data-slot="Wache"]').click(timeout=60000)
            page.locator("#game-hud").wait_for(timeout=40000)
            page.locator("[data-hud=pause]").click(timeout=5000)
            page.keyboard.press("Home")
            page.wait_for_timeout(400)
            dock = page.locator(".siege-orders:not(.ship-orders)")
            page.touchscreen.tap(883, 345)
            dock.wait_for(timeout=5000)
            watch = dock.locator("button.watch")
            guards = dock.locator(".siege-crew button:not(.watch)")
            def on(): return watch.get_attribute("aria-pressed") == "true"
            def press(button):
                button.tap(timeout=4000)
                page.wait_for_timeout(350)
            assert watch.get_attribute("data-tip") == name and watch.get_attribute("aria-label") == name
            if lang == "de":
                if not on(): press(watch)
                assert on()
                # An enemy castle stands beyond the river, the wagon has called for six.
                assert dock.locator("strong").inner_text() == "2/6" and guards.last.is_disabled()
                press(guards.first)
                assert not on() and dock.locator("strong").inner_text() == "2/5"
                press(guards.last)
                assert not on() and dock.locator("strong").inner_text() == "2/6"
                page.screenshot(path=out / "Aus.png")
            if not on(): press(watch)
            assert on() and dock.locator("strong").inner_text() == "2/6"
            for width, height in SIZES:
                page.set_viewport_size({"width": width, "height": height})
                page.wait_for_timeout(450)
                page.screenshot(path=out / f"{lang}-{width}x{height}.png")
                faults = dock.evaluate("""dock => {
                    const faults = [], all = [...dock.querySelectorAll("button,strong,.siege-stock")];
                    const boxes = all.map(e => e.getBoundingClientRect());
                    if (dock.scrollWidth > dock.clientWidth + 2) faults.push("bar too wide");
                    boxes.forEach((r, i) => {
                        const b = all[i];
                        if (r.left < 0 || r.top < 0 || r.right > innerWidth || r.bottom > innerHeight) faults.push("outside " + b.className);
                        if (b.tagName === "BUTTON") {
                            if (r.width < 43.9 || r.height < 43.9) faults.push(`small ${b.dataset.tip} ${r.width}x${r.height}`);
                            if (!b.contains(document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2))) faults.push("covered " + b.dataset.tip);
                        }
                        for (let k = 0; k < i; k++) {
                            const o = boxes[k];
                            if (r.left < o.right - .5 && o.left < r.right - .5 && r.top < o.bottom - .5 && o.top < r.bottom - .5)
                                faults.push("overlap " + b.className + " / " + all[k].className);
                        }
                    });
                    return faults;
                }""")
                assert not faults, (lang, width, height, faults)
            print(lang, "passed", flush=True)
            guard.check("Tribock-Wache")
        except Exception:
            page.screenshot(path=out / "Fehler.png")
            print(guard.problems())
            raise
        finally:
            context.close()
