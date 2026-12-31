"""Pass the package, WIMPELTAL_ARENA_SAVE from ArenaShowsOnlyTheFirstArrivalWhileTheSecondKnightTravels,
output directory and browser names. Check the first rendered duel frame, not just a later screenshot.
"""
from pathlib import Path
import sys
from playwright.sync_api import sync_playwright
import harness


def run(browser, url, scene, folder, name):
    folder.mkdir(parents=True, exist_ok=True)
    page = browser.new_page(viewport={"width": 960, "height": 640}, locale="de-CH")
    guard = harness.Guard(page)
    page.route("**/__fixture", lambda route: route.fulfill(body=scene.read_bytes()))
    page.goto(url + "game-config.json")
    page.evaluate("""async quality => {
        localStorage.setItem("wimpeltal.productionGuideSeen","1");
        localStorage.setItem("wimpeltal.graphics",quality);
        const save = new Uint8Array(await (await fetch("__fixture")).arrayBuffer());
        const {withSaves} = await import("./storage.js");
        await withSaves("readwrite", store => store.put(save,"Arena.save"));
    }""", "low" if name == "firefox" else "high")
    page.goto(url + "?lang=de", wait_until="domcontentloaded")
    q = page.locator
    q("#front-menu [data-menu=load]").click(timeout=90000)
    q('[data-slot="Arena"]').click(timeout=90000)
    q("[data-hud=pause]").click()
    q("[data-hud=map]").click()
    q("#minimap").wait_for()
    assert page.evaluate("DotNet.invokeMethod('Wimpeltal.Web','VisitMapTile',42,32)")
    q("[data-hud=map]").click()
    page.mouse.move(480, 320)
    for _ in range(10):
        page.mouse.wheel(0, -300)
        page.wait_for_timeout(90)
    page.wait_for_timeout(400)
    # Read the actual world depths uploaded by BrowserLayer. The entering
    # knight's former lane used to shift him in front of the arch for a few
    # frames, after which even close-up screenshots looked correct.
    page.evaluate("""() => {
        const gl = WebGL2RenderingContext.prototype, upload = gl.bufferData;
        window.duel = {gate:null, fighters:[]};
        gl.bufferData = function(target,data,usage,offset,size) {
            if (data?.buffer && target===this.ARRAY_BUFFER && usage===this.DYNAMIC_DRAW && size%64===0) {
                const f = new Float32Array(data.buffer,data.byteOffset+offset,size/4);
                for (let i=0; i<f.length; i+=16) {
                    const w=f[i+8], h=f[i+9], z=Math.round((f[i+10]-.05)*100000);
                    // The gate crop is a unit wider on compact atlases.
                    if ((w===21 || w===22) && h===20 && f[i+2]>60 && f[i+6]===0)
                        duel.gate = z;
                    if (f[i+6]<0 && h===16 && Math.abs(w)===15)
                        duel.fighters.push(z);
                }
            }
            return upload.apply(this,arguments);
        };
    }""")
    q("[data-hud=fast]").click()
    page.wait_for_function("duel.fighters.length >= 6", timeout=45000)
    page.screenshot(path=folder / f"{name}.png", clip=dict(x=330, y=180, width=350, height=230))
    data = page.evaluate("duel")
    assert data["gate"] is not None, data
    assert {data["gate"] - z for z in data["fighters"]} == {2, 3}, data
    guard.check(name)
    print(name, len(data["fighters"]), "sparring poses behind the gate", flush=True)


if __name__ == "__main__":
    with harness.package_url(sys.argv[1]) as url, sync_playwright() as pw:
        for name in harness.browsers(sys.argv[4:]):
            with harness.browser(pw, name) as browser:
                run(browser, url, Path(sys.argv[2]), Path(sys.argv[3]), name)
