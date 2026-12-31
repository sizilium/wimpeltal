"""Exercise per-store requests in a real game. Generate the fixture with
WIMPELTAL_SHARE_SAVE in CarriersSplitStockAndRespectChangesAfterReload.
Usage: warehouse_sharing.py <package> <fixture> <output> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness


def check(browser, url, name, save, out):
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__warehouse", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        const {withSaves} = await import("./storage.js");
        const bytes = new Uint8Array(await (await fetch("__warehouse")).arrayBuffer());
        await withSaves("readwrite", store => store.put(bytes,"Stock.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q('[data-hub=load] button[data-slot="Stock"]').tap(timeout=90000)
    q("[data-hud=pause]").tap()
    q("[data-hud=pause][aria-pressed=true]").wait_for()
    panel = q(".stocks:visible")
    coal = panel.locator("[data-good='12']")
    options = panel.locator(".stock-options button")

    def visit(x, title):
        q("[data-hud=map]").tap()
        q("#minimap").wait_for()
        assert page.evaluate("x => DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',x,32)", x)
        page.wait_for_timeout(350)
        q("[data-hud=map]").tap()
        q("#minimap").wait_for(state="hidden")
        page.touchscreen.tap(195, 400)
        panel.wait_for(timeout=5000)
        assert panel.locator("h2").inner_text() == title
        coal.tap()
        assert options.all_text_contents() == ["Aufnehmen", "Sperren", "Gleichmässig verteilen"]

    try:
        visit(37, "Lager")
        assert options.first.get_attribute("aria-pressed") == "true"
        options.last.tap()
        coal.tap()
        assert options.last.get_attribute("aria-pressed") == "true"
        page.screenshot(path=out / f"{name}-warehouse.png")
        panel.locator(".hub-close").tap()
        visit(32, "Hauptburg")
        assert options.last.get_attribute("aria-pressed") == "true"
        options.first.tap()
        panel.locator(".hub-close").tap()
        visit(37, "Lager")
        assert options.last.get_attribute("aria-pressed") == "true"
        options.nth(1).tap()
        coal.tap()
        assert options.nth(1).get_attribute("aria-pressed") == "true"
        guard.check(name)
        print(name, "warehouse and castle requests independent", flush=True)
    except Exception:
        page.screenshot(path=out / f"{name}-failure.png")
        raise
    finally:
        page.close()


if __name__ == "__main__":
    package, fixture, folder = map(Path, sys.argv[1:4])
    folder.mkdir(parents=True, exist_ok=True)
    with harness.package_url(str(package)) as address, sync_playwright() as pw:
        for engine in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, engine) as current:
                check(current, address, engine, fixture, folder)

