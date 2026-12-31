"""Tap every available building in the BuildingDialogTour fixture."""
import base64
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def play(browser, name, url, data, out):
    page = browser.new_page(has_touch=True, viewport={"width": 1151, "height": 767}, locale="de-CH")
    guard = harness.Guard(page)
    q = page.locator
    page.goto(url, wait_until="domcontentloaded")
    q("#front-menu").wait_for(timeout=90000)
    page.evaluate("""async encoded => {
        const {withSaves} = await import("./storage.js");
        const bytes = Uint8Array.from(atob(encoded), c => c.charCodeAt(0));
        await withSaves("readwrite", store => store.put(bytes, "Shore.save"));
    }""", base64.b64encode(data).decode())
    harness.reload(page)
    q("#front-menu").wait_for(timeout=90000)
    q("[data-menu=load]").tap()
    q('[data-hub=load] button[data-slot="Shore"]').tap()
    q('[data-hud=pause]').tap()
    print(name, q("#version").text_content(), flush=True)

    for i in range(1,27):
        if i in (3,19):
            continue
        x, y = (32,32) if i == 24 else (36+5*(i%6)-2*(i//6),32+4*(i//6))
        q("[data-hud=map]").tap()
        q("#minimap").wait_for()
        assert page.evaluate("xy=>DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',...xy)",[x,y])
        page.wait_for_timeout(200)
        q("[data-hud=map]").tap()
        page.wait_for_timeout(150)
        page.touchscreen.tap(575,370)
        menu = q(".game-menu:visible")
        menu.first.wait_for(timeout=3000)
        print(name,i,menu.first.inner_text().splitlines()[0], flush=True)
        btn = menu.locator("[data-action=RequestDemolition]")
        if btn.count():
            assert btn.evaluate("""button => {
                const box = button.closest(".game-menu").getBoundingClientRect();
                const r = button.getBoundingClientRect();
                return r.height >= 44 && r.bottom <= box.bottom && box.bottom-r.bottom <= 34 &&
                       r.right <= box.right && box.right-r.right <= 44;
            }"""), (menu.first.bounding_box(),btn.bounding_box())
        menu.locator(".hub-close").first.tap()
    guard.check(name)
if __name__ == "__main__":
    package, fixture, folder = sys.argv[1:4]
    out = Path(folder)
    out.mkdir(parents=True, exist_ok=True)
    data = Path(fixture).read_bytes()
    with harness.package_url(package) as url, sync_playwright() as p:
        for name in sys.argv[4:] or ("chrome","firefox"):
            with harness.browser(p,name) as browser:
                play(browser,name,url,data,out)

