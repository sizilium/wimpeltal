"""Pass package, WIMPELTAL_MONUMENT_SITES directory from MonumentConstructionTests,
image directory and browsers. Each row shows the last complete construction
stroke at 28, 46, 58, 68, 78, 90 and 100 percent, in mission order.
"""
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright
import harness


def inspect(browser, url, saves, output, engine):
    output.mkdir(exist_ok=True, parents=True)
    page = browser.new_page(viewport=dict(width=1440, height=960), locale="de-CH")
    guard = harness.Guard(page)
    # Inspect the actual atlas coordinates and build times submitted to WebGL.
    # A missing plan falls back to a plain sprite and won't pass this check.
    page.add_init_script("""{
        const api=WebGL2RenderingContext.prototype, upload=api.bufferData;
        const times=window.siteTimes=new Map();
        api.bufferData=function(target, data, usage, offset, length) {
            if(target===this.ARRAY_BUFFER && data instanceof Uint8Array && length%64===0) {
                const words=new Float32Array(data.buffer,data.byteOffset+(offset||0),length/4);
                for(let i=0;i<words.length;i+=16) {
                    const style=words[i+11];
                    if(style<=18 || style>=20) continue;
                    const plan=words[i+6]+','+words[i+7];
                    if(!times.has(plan)) times.set(plan,new Set());
                    times.get(plan).add(style);
                }
            }
            return upload.apply(this,arguments);
        };
    }""")
    page.route("**/__site/*", lambda route: route.fulfill(
        body=(saves / route.request.url.split("/")[-1]).read_bytes()))
    page.goto(url + "game-config.json")
    scenes = [f"Monument{i}" for i in range(5, 31)]
    page.evaluate("""async ([quality, scenes]) => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const {withSaves} = await import("./storage.js");
        for(const scene of scenes) {
            const name=scene+".save";
            const bytes = new Uint8Array(await (await fetch("__site/"+name)).arrayBuffer());
            await withSaves("readwrite", store => store.put(bytes,name));
        }
    }""", ["low" if engine == "firefox" else "high", scenes])
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    plans = set()
    for i, scene in enumerate(scenes, 5):
        q("#front-menu [data-menu=load]").click(timeout=90000)
        q(f'[data-hub=load] button[data-slot="{scene}"]').click(timeout=90000)
        q("[data-hud=pause]").click()
        if q('[data-hud=sites][aria-pressed=true]').count():
            q("[data-hud=sites]").click()
        assert page.evaluate("""() => {
            siteTimes.clear();
            return DotNet.invokeMethod('Wimpeltal.Web', 'ShowCameraView', 28 + 64 * 22, 22, 20);
        }""")
        page.wait_for_timeout(240)
        page.mouse.click(40, 740)
        page.wait_for_timeout(120)
        page.screenshot(path=output / f"{engine}-{i:02}.png", clip=dict(x=0, y=362, width=1440, height=274))
        times = page.evaluate("Object.fromEntries([...siteTimes].map(([key,t])=>[key,[...t]]))")
        assert sorted(map(len, times.values())) == [2, 4], (scene, times)
        assert plans.isdisjoint(times), (scene, times)
        plans.update(times)
        guard.check(scene)
        assert page.evaluate('document.getElementById("game").getContext("webgl2").getError() === 0')
        print(engine, scene, "OK", flush=True)
        q("[data-hud=game]").click()
        q("[data-action=ShowQuit]:visible").click()
        q("[data-action=QuitConfirm]:visible").click()
    print(engine, len(scenes), "landmarks,", len(plans), "construction plans", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as address, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as current:
                inspect(current, address, Path(sys.argv[2]), Path(sys.argv[3]), name)
