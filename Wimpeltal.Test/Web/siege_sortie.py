"""Use the save from TribockSortieKeepsExplicitEscortAcrossSave (WIMPELTAL_TRIBOCK_SORTIE)."""
import argparse
from pathlib import Path
from playwright.sync_api import sync_playwright
import harness

parser = argparse.ArgumentParser()
parser.add_argument("web")
parser.add_argument("save", type=Path)
parser.add_argument("out", type=Path)
parser.add_argument("--browser", default="chrome")
args = parser.parse_args()
args.out.mkdir(parents=True, exist_ok=True)

with harness.package_url(args.web) as url, sync_playwright() as pw, harness.browser(pw, args.browser) as browser:
    desktop = {"width": 1336, "height": 794}
    context = browser.new_context(has_touch=True, viewport=desktop, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.route("**/__sortie", lambda route: route.fulfill(body=args.save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.graphics","high");
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.advisor","off");
        const save = new Uint8Array(await (await fetch("__sortie")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite",store=>store.put(save,"Sortie.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    dock = page.locator('[data-hub="attack"]')
    bows = dock.locator(".attack-support button")
    slider = dock.locator("#attack-count")
    def change(delta):
        slider.press("ArrowRight" if delta > 0 else "ArrowLeft")

    def select_wagon():
        page.touchscreen.tap(1050, 422)
        dock.wait_for(timeout=5000)

    def selected():
        return bows.evaluate_all("bs=>bs.map(b=>b.getAttribute('aria-pressed')==='true')")

    try:
        page.locator("#front-menu [data-menu=load]").tap(timeout=48000)
        page.locator('[data-slot="Sortie"]').tap(timeout=60000)
        page.locator("#game-hud").wait_for(timeout=25000)
        page.locator("[data-hud=pause]").tap(timeout=5000)
        page.keyboard.press("Home")
        page.wait_for_timeout(400)
        page.set_default_timeout(4500)
        select_wagon()
        assert selected() == [True]
        change(1)
        change(1)
        assert selected() == [True, False, False]
        for width, height in [(1336, 794), (768, 1024), (568, 320), (320, 568)]:
            page.set_viewport_size({"width": width, "height": height})
            page.wait_for_timeout(320)
            page.screenshot(path=args.out / f"Ausfall-{width}.png")
            assert dock.evaluate("e=>e.scrollWidth<=e.clientWidth+2")
            assert dock.locator("button:visible").evaluate_all("""bs=>bs.every(b=>{
                const r=b.getBoundingClientRect();
                return r.left>=0 && r.top>=0 && r.right<=innerWidth && r.bottom<=innerHeight &&
                    b.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2))
            })"""), width
        bows.first.tap()
        bows.last.tap()
        assert selected() == [False, False, True]
        change(1)
        assert selected() == [False, False, True], selected()
        change(-1)
        page.wait_for_timeout(1300)
        assert selected() == [False, False, True]
        page.screenshot(path=args.out / "Manuell.png")
        dock.locator('[data-action="StartAttack"]').tap()
        dock.wait_for(state="hidden")
        page.set_viewport_size(desktop)
        page.wait_for_timeout(380)
        select_wagon()
        page.screenshot(path=args.out / "Verstaerkung.png")
        assert not dock.get_by_role("button", name="Zurückrufen").count()
        assert slider.input_value() == "1" and int(slider.get_attribute("max")) >= 1
        remaining = int(slider.get_attribute("max"))
        assert selected() == [True]
        bows.first.tap()
        assert selected() == [False]
        dock.locator('[data-action="StartAttack"]').tap()
        dock.wait_for(state="hidden")
        select_wagon()
        assert int(slider.get_attribute("max")) == remaining - 1
        dock.get_by_role("button", name="Abbrechen").tap()
        dock.wait_for(state="hidden")
        guard.check("Tribock-Ausfall")
    except Exception:
        page.screenshot(path=args.out / "Fehler.png")
        print(guard.problems())
        raise
    finally:
        context.close()
