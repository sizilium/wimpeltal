"""Play a saved free game without a castle. Demolishing the last tower ends it.

    py -X utf8 custom_victory.py <package> <screenshots> [chrome firefox]
"""
import gzip
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness


def check(browser, url, name, out):
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=True, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    save = Path(__file__).resolve().parents[1] / "Fixtures/Saves/format-10.save.gz"
    page.route("**/__tower", lambda route: route.fulfill(body=gzip.decompress(save.read_bytes())))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        const {withSaves} = await import("./storage.js");
        const bytes = new Uint8Array(await (await fetch("__tower")).arrayBuffer());
        await withSaves("readwrite", store => store.put(bytes,"Tower.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q("#front-menu [data-menu=load]").tap(timeout=90000)
    q('[data-hub=load] button[data-slot="Tower"]').tap(timeout=90000)
    q("[data-hud=map]").tap(timeout=90000)
    q("#minimap").wait_for()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','RivalProfiles').victory") == 1
    # The last post takes the castle's place at the centre of the minimap.
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',32,32)")
    q("[data-hud=map]").tap()
    q("#minimap").wait_for(state="hidden")
    page.screenshot(path=out / f"{name}-tower.png")
    page.touchscreen.tap(195, 400)
    q("[data-action=RequestDemolition]:visible").tap(timeout=5000)
    q("[data-hub=demolish]:visible [data-action=Demolish]").tap()
    result = q(".result-page:visible")
    result.wait_for(timeout=10000)
    assert result.get_attribute("data-result") == "defeat"
    assert result.locator(".result-facts .you small").inner_text() == "Besiegt"
    assert not result.get_by_text("Nochmals").count()
    result.locator(".result-fold summary").last.tap()
    result.locator(".chronicle").wait_for()
    assert "Sie haben alle Militärgebäude verloren." in result.inner_text(), result.inner_text()
    assert "Burg gefallen" not in result.inner_text()
    page.screenshot(path=out / f"{name}-defeat.png")
    guard.check(name)
    print(name, "tower, defeat and chronicle OK", flush=True)


if __name__ == "__main__":
    folder = Path(sys.argv[2])
    folder.mkdir(parents=True, exist_ok=True)
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[3:]):
            with harness.browser(pw, name) as browser:
                check(browser, url, name, folder)
