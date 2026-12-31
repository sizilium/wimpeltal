"""Pass the package, WIMPELTAL_MINER_SCENE save, output directory and browser names."""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def run(browser, url, save, folder, quality):
    folder.mkdir(parents=True, exist_ok=True)
    context = browser.new_context(viewport={"width": 1080, "height": 740}, locale="de-CH")
    guard = harness.Guard(context)
    page = context.new_page()
    page.route("**/__fixture", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async quality => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Mine.save"));
    }""", quality)
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    page.locator("#front-menu [data-menu=load]").click(timeout=90000)
    page.locator('[data-slot="Mine"]').click()
    page.locator("#game-hud").wait_for()
    page.keyboard.press("Home")
    page.wait_for_timeout(1700)
    page.screenshot(path=folder / "Spielzoom.png", clip=dict(x=615, y=252, width=324, height=236))
    page.mouse.move(689, 368)
    for _ in range(7):
        page.mouse.wheel(0, -110)
        page.wait_for_timeout(230)
    for i in range(24):
        page.screenshot(path=folder / f"Mine-{i:02}.png", clip=dict(x=810, y=189, width=270, height=326))
        page.wait_for_timeout(235)
    page.locator("[data-hud=pause]").click()
    page.wait_for_timeout(500)
    clock = page.locator("#game-hud time")
    paused = clock.inner_text()
    page.wait_for_timeout(1500)
    assert clock.inner_text() == paused
    guard.check("miner picket")
    context.close()


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]) / name,
                    "low" if name == "firefox" else "high")
                print(name, "miner scene and pause passed", flush=True)
