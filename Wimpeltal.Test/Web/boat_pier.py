"""Pass the IL package, WIMPELTAL_PIER_SAVE, output directory and browser names."""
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
        await withSaves("readwrite", store => store.put(save,"Pier.save"));
    }""")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=load]").click(timeout=90000)
    page.locator('[data-slot="Pier"]').click(timeout=90000)
    page.locator("#game-hud").wait_for()
    page.locator("[data-hud=pause]").click()
    page.keyboard.press("Home")
    page.wait_for_timeout(700)
    page.screenshot(path=folder / "Spielzoom.png")
    page.mouse.move(735, 405)
    for _ in range(7):
        page.mouse.wheel(0, -110)
        page.wait_for_timeout(160)
    page.mouse.move(840, 390)
    page.mouse.down(button="right")
    page.mouse.move(603, 370, steps=12)
    page.mouse.up(button="right")
    page.wait_for_timeout(350)
    page.screenshot(path=folder / "Steg.png")
    page.locator("[data-hud=play]").click()
    for frame in range(64):
        page.screenshot(path=folder / f"Boot-{frame:02}.png", clip=dict(x=180, y=130, width=1050, height=500))
        page.wait_for_timeout(125)
    guard.check("boat landing")
    context.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name)
                print(name, "boat landing recorded", flush=True)
