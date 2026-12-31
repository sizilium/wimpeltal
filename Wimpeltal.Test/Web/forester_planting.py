"""Capture the vertical spade stroke, planting and first strides home.

Generate the .save and its .txt camera position with WIMPELTAL_PLANTING
and ForesterDigsOnceAndSetsTheActualTreeDownAtTheSameSpot.
Arguments: package save output [chrome firefox]
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def capture(browser, url, save, folder, compact):
    folder.mkdir(exist_ok=True, parents=True)
    position = [int(n) for n in save.with_suffix(".txt").read_text().split()]
    page = browser.new_page(viewport={"width": 960, "height": 640}, locale="de-CH",
                            device_scale_factor=2, has_touch=compact,
                            user_agent="Mozilla/5.0 (Linux; Android 8.1; Tablet) Chrome/119" if compact else None)
    guard = harness.Guard(page)
    if compact:
        page.add_init_script("""Object.defineProperty(navigator,'deviceMemory',{value:2});
            Object.defineProperty(navigator,'hardwareConcurrency',{value:2});
            const api=WebGL2RenderingContext.prototype, read=api.getParameter;
            api.getParameter=function(id){return id===this.MAX_TEXTURE_SIZE ? 2048 : read.call(this,id)};""")
    page.route("**/__fixture", lambda route: route.fulfill(body=save.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async quality=>{
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const bytes=new Uint8Array(await(await fetch("__fixture")).arrayBuffer());
        const {withSaves}=await import("./storage.js");
        await withSaves("readwrite",store=>store.put(bytes,"Forester.save"));
    }""", "low" if compact else "high")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").click(timeout=90000)
    q('[data-slot="Forester"]').click(timeout=90000)
    q("#game-hud").wait_for(timeout=60000)
    q("[data-hud=pause]").evaluate("button=>button.click()")
    if not q("[data-hud=map][aria-pressed=true]").count():
        q("[data-hud=map]").click()
    page.wait_for_timeout(200)
    page.evaluate('xy=>DotNet.invokeMethod("Wimpeltal.Web","VisitMapTile",...xy)', position)
    page.mouse.move(480, 320)
    for _ in range(10):
        page.mouse.wheel(0, -300)
        page.wait_for_timeout(75)
    page.mouse.click(154, 340)
    page.mouse.move(120, 250)
    page.wait_for_timeout(300)
    page.screenshot(path=folder / "start.png")
    q("[data-hud=play]").click()
    page.mouse.move(8, 340)
    for i in range(34):
        page.screenshot(clip={"x": 406, "y": 239, "width": 165, "height": 120},
                        path=folder / f"plant{i:02}.png")
        page.wait_for_timeout(60)
    guard.check()
    page.close()


if __name__ == "__main__":
    package, save_path, output, *browsers = sys.argv[1:]
    with harness.package_url(package) as url, sync_playwright() as pw:
        for name in browsers or ["chrome", "firefox"]:
            with harness.browser(pw, name) as browser:
                capture(browser, url, Path(save_path), Path(output) / name, name == "firefox")
