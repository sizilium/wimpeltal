"""Record two passes at the castle gate. Run CastleTandemResumesInTheMiddleOfAPass
with WIMPELTAL_TANDEM set to a save path, then pass the IL package, save,
output directory and browser names to this script.
"""
from pathlib import Path
import sys

from playwright.sync_api import sync_playwright
import harness


def run(browser, url, save, folder):
    folder.mkdir(parents=True, exist_ok=True)
    context = browser.new_context(viewport={"width": 1260, "height": 760}, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.route("**/__fixture", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async () => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics","high");
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Tandem.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=load]").click(timeout=90000)
    page.locator('[data-slot="Tandem"]').click(timeout=90000)
    page.locator("#game-hud").wait_for()
    page.locator("[data-hud=pause]").click()
    page.keyboard.press("Home")
    page.wait_for_timeout(700)
    page.screenshot(path=folder / "Spielzoom.png")
    page.mouse.move(630, 380)
    for _ in range(9):
        page.mouse.wheel(0, -110)
        page.wait_for_timeout(110)
    page.wait_for_timeout(350)
    # Move the building cursor away from the doorway.
    page.mouse.click(860, 525)
    page.wait_for_timeout(300)
    page.screenshot(path=folder / "Start.png")
    page.locator("[data-hud=play]").click()
    for frame in range(25):
        page.screenshot(path=folder / f"Gate-{frame:02}.png", clip=dict(x=445, y=245, width=390, height=320))
        page.wait_for_timeout(14)
    guard.check("Tandem")
    context.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
                print(name, "tandem recorded", flush=True)
