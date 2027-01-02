"""Select a ship, leave the automatic voyage and open its loading list: every good has its name.

    py -X utf8 ship_load.py <package> <format-13 save> <screenshots> [chrome firefox]
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness

SHIP, QUAY = 1, 12069  # in format-13.save


def check(browser, url, name, save, out):
    page = browser.new_page(viewport=dict(width=390, height=844), has_touch=name != "firefox", locale="de-CH")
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
    # An automatic voyage has no list. End it and bring the ship back to its quay.
    assert call("SeaAction", 4, SHIP, 0, 0) and call("SeaAction", 9, SHIP, int(call("ShipInfo", SHIP).split(",")[5]), 0)
    page.locator("[data-hud=fast]").first.click()
    for _ in range(200):
        if call("ShipInfo", SHIP).split(",")[1] == "4":
            break
        page.wait_for_timeout(300)
    page.locator("[data-hud=play]").first.click()
    call("ShowCameraView", QUAY, 10, 14)
    page.wait_for_timeout(1200)
    box = page.locator("canvas").first.bounding_box()
    page.mouse.click(box["x"] + box["width"] / 2, box["y"] + box["height"] / 2)
    dock = page.locator(".ship-orders")
    dock.wait_for(timeout=10000)
    load = dock.locator("[data-order=load]")
    load.click(timeout=5000)
    rows = dock.locator(".ship-loading input")
    rows.first.wait_for(timeout=5000)
    labels = rows.evaluate_all("all => all.map(i => i.getAttribute('aria-label'))")
    print(name, labels)
    assert len(labels) > 2 and all(labels) and "Siedler" in " ".join(labels) and not any("undefined" in x for x in labels), labels
    page.screenshot(path=out / f"{name}-loading.png")
    guard.check()
    page.close()


if __name__ == "__main__":
    package, save, out = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    with harness.package_url(package) as url, sync_playwright() as p:
        for name in sys.argv[4:] or ["chrome"]:
            with harness.browser(p, name) as browser:
                check(browser, url, name, save, out)
    print("the loading list opens and names its goods")
