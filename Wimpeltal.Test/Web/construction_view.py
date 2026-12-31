"""Pass web package, WIMPELTAL_CONSTRUCTION_VIEW save from ConstructionViewTests,
output directory and browser names. Columns show the last build step at or below
15, 36, 52, 59, 64, 70, 78, 86, 94 and 100 percent, from left to right.
"""
from pathlib import Path
import sys
from PIL import Image
from playwright.sync_api import sync_playwright
import harness


def run(browser, url, scene, folder, name):
    folder.mkdir(parents=True, exist_ok=True)
    page = browser.new_page(viewport={"width": 960, "height": 640}, locale="de-CH")
    guard = harness.Guard(page)
    # Inspect the actual WebGL instance uploads. A fallback to the old
    # horizontal mask leaves an ordinary sprite in this pass.
    page.add_init_script("""{
        const api=WebGL2RenderingContext.prototype, upload=api.bufferData;
        const plans=window.buildingPlans=new Map();
        api.bufferData=function(target, data, usage, offset, length) {
            if(target===this.ARRAY_BUFFER && data instanceof Uint8Array && length%64===0) {
                const words=new Float32Array(data.buffer,data.byteOffset+(offset||0),length/4);
                for(let i=0;i<words.length;i+=16) {
                    const style=words[i+11];
                    if(style>18 && style<20)
                        plans.set(words[i+6]+','+words[i+7], words[i+8]+'x'+words[i+9]);
                }
            }
            return upload.apply(this,arguments);
        };
    }""")
    page.route("**/__fixture", lambda route: route.fulfill(body=scene.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async quality => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Construction.save"));
    }""", "low" if name == "firefox" else "high")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").click(timeout=90000)
    q('[data-slot="Construction"]').click(timeout=90000)
    q("[data-hud=pause]").click()
    if q('[data-hud=sites][aria-pressed=true]').count():
        q("[data-hud=sites]").click()
    page.mouse.move(1, 1)

    def show(x, y, width, height):
        assert page.evaluate("""args => DotNet.invokeMethod('Wimpeltal.Web', 'ShowCameraView', ...args)""",
                             [x % 128 + 128 * y, width, height])
        page.wait_for_timeout(240)

    # The arena floor must remain solid under the growing front rail.
    show(23, 36, 9, 10)
    page.mouse.click(40, 505)
    page.wait_for_timeout(120)
    page.screenshot(path=folder / f"{name}-arena-floor.png",
                    clip=dict(x=48, y=65, width=864, height=315))

    # Sample the sand and timber inside the oval, clear of the flag.
    # A missing floor exposes a stripe of green ground behind the rail.
    with Image.open(folder / f"{name}-arena-floor.png") as shot:
        for cx in (180, 468):
            grass = 0
            for dx in range(-72, 73):
                for dy in range(1, 31):
                    if (dx/85)**2 + (dy/43)**2 > 1:
                        continue
                    r, g, b = shot.getpixel((cx + dx, 243 + dy))[:3]
                    grass += g > r and g > b
            assert grass < 12, (name, cx, grass)

    for group in range(4):
        for start in [0, 3, 5]:
            y = 12 + 8 * start + 7
            show(32 * group + (31 + y) // 2, y, 30, 32)
            page.screenshot(path=folder / f"{name}-rows-{group * 8 + start:02}.png",
                            clip=dict(x=0, y=65, width=960, height=480))

    # Three consecutive views of the facade reveal how far the rear layer
    # leads the foreground on different footprints. Move the marker away.
    for row in range(32):
        y = 12 + row % 8 * 8
        x = 32 * (row // 8) + 2 + y // 2 + 3 * 5
        show(x, y, 9, 10)
        page.mouse.click(40, 505)
        page.wait_for_timeout(120)
        if name == "chrome" and row in (8, 10, 30):
            # The outermost rafters lie beyond the finished roof's alpha.
            # Visible timber is pickable, adjacent ground remains empty.
            points = {
                8: [(674, 222, "Fisher"), (780, 243, "Fisher"), (695, 290, "")],
                10: [(674, 232, "Stonecutter"), (701, 206, "Stonecutter")],
                30: [(724, 97, "SteelSmelter"), (766, 110, "")],
            }
            for px, py, key in points[row]:
                hit = page.evaluate("""p => DotNet.invokeMethod('Wimpeltal.Web', 'TooltipKey', ...p)""",
                                    [px + 48, py + 65])
                assert hit == key, (row, px, py, hit)
        page.screenshot(path=folder / f"{name}-detail-{row:02}.png",
                        clip=dict(x=48, y=65, width=864, height=315))

    for i, stage in enumerate([15, 36, 52, 59, 64, 70, 78, 86, 94, 100]):
        # Keep the gold camera cursor three tiles to the left of the scene.
        show(4 + 3 * i, 10, 9, 10)
        page.screenshot(path=folder / f"{name}-fortress-{stage:03}.png",
                        clip=dict(x=628, y=170, width=280, height=345))

    for i in range(10):
        show(40 + 3 * i, 82, 9, 10)
        page.screenshot(path=folder / f"{name}-castle-{(i+1)*10:03}.png",
                        clip=dict(x=648, y=70, width=266, height=450))
    guard.check(name)
    assert page.evaluate('document.getElementById("game").getContext("webgl2").getError() === 0')
    plans = page.evaluate("Array.from(buildingPlans.values())")
    assert len(plans) >= 52, plans
    for footprint in ('84x84', '68x109', '39x84', '80x61', '48x60', '70x49'):
        assert footprint in plans, (footprint, plans)
    # Each landmark uses matching footprints for interior and exterior.
    # Their dimensions can change when a painting is revised.
    assert sum(1 for size in set(plans) if min(map(int, size.split("x"))) >= 60 and plans.count(size) >= 2) >= 4
    print(name, "32 construction rows and main castle,", len(plans), "distinct plans", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]), name)
